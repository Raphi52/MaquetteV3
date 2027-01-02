using System.Globalization;
using RigV3.Bancs;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PdfSharp.Pdf;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « DEPOTS DEMATERIALISES » du banc des echanges (lot 8 du plan-e9308773, 19/12/2026) : les COMPTES ANNUELS DEPOSES A L'INPI
// (EDI INPI_DCA) et le CONTROLE DES PIECES (EDI DEMAT_PJ_CONTROLE), recus et integres par la V3 (Serveur/Socle/Echanges/Demat*.cs), compares
// a ce que RIG v2 a fait des MEMES depots reels.
//
//   1. LES DEPOTS : ceux du greffe 3801 de la copie de dev (copie de RIG_DEV, %LOCALAPPDATA%\RigV3\donnees-dev.json ou RIGV3_DONNEES_DEV) dont
//      la base EDI de la V2 garde le flux (Demat/recus-3801.json : etat, reference finale et pieces recues de chaque flux, lus dans
//      EDI_GREFFE_2025 et EDI_GREFFE_2024). Le zip que la V2 avait recu est REFABRIQUE depuis ces donnees (dit tel) : dca_inpi.xml est le XML
//      technique que RIG v2 a garde (DMTDCA_XMLT), les PDF ont les noms et types recus mais un contenu fabrique (les vrais sont archives) ;
//   2. la V3 les recoit et les integre PAR SON PLANIFICATEUR (charges « recevoir » puis « integrer »), sur des bases jetables ;
//   3. comparaison a ce que RIG v2 a ecrit : le flux (etat, reference, numero de demande ramene a sa forme), l'affaire, la demande, la ligne
//      DEMAT_DCA colonne a colonne (noms des pieces, XML fonctionnel et de paiement compris), 0 ecart attendu ; ce qui a change APRES
//      l'integration (demande validee par un agent, etat de la ligne) est compare au code de la V2, cite ;
//   4. le controle des pieces : 16 controles reels (les reponses JSON gardees par RIG v2), etat, erreur et reference du flux compares ;
//   5. refus et jumeaux : depot deja recu, doublon du numero national, mise a jour sur une demande validee / qualifiee, activation par greffe.
// Aucun envoi : la V3 ne va pas chercher les depots chez l'INPI et ne lui acquitte rien.
internal static partial class BancDemat
{
    private const string Greffe = "3801";

    /// <summary>Joue la section ; chaque controle passe par <paramref name="exiger"/> (OK / ECHEC du banc).</summary>
    public static async Task JouerAsync(string racine, Action<bool, string> exiger)
    {
        Console.WriteLine();
        Console.WriteLine("--- Dépôts dématérialisés (lot 8 du plan-e9308773) : comptes annuels de l'INPI et contrôle des pièces");

        // --- 0. La copie de dev et le jeu.
        var fichierDonnees = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } f ? f
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        exiger(File.Exists(fichierDonnees), $"la copie de dev est decrite ({fichierDonnees} ; RIGV3_DONNEES_DEV pour un autre fichier, .\\donnees-dev.ps1 pour la faire)");
        if (!File.Exists(fichierDonnees)) return;
        var donnees = JsonNode.Parse(await File.ReadAllTextAsync(fichierDonnees))!.AsObject();
        var serveurCopie = (string)donnees["serveur"]!;
        string Connexion(string baseCopie)
        {
            var b = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
            if (!string.Equals(b.DataSource, serveurCopie, StringComparison.OrdinalIgnoreCase)) b = new SqlConnectionStringBuilder(BaseJetable.ServeurDeveloppement) { DataSource = serveurCopie };
            b.InitialCatalog = baseCopie;
            return b.ConnectionString;
        }
        var copieV2 = Connexion((string)donnees["copie"]!);
        var copieV3 = Connexion((string)donnees["baseV3"]!);
        var jeu = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(racine, "tests", "EchangesCheck", "Demat", "recus-3801.json")))!.AsObject();
        var depots = jeu["depots"]!.AsArray().Select(d => d!.AsObject()).ToList();
        var controles = jeu["controles"]!.AsArray().Select(c => c!.AsObject()).ToList();

        // Ce que RIG v2 a ecrit pour ces depots, dans la copie.
        var idsRequest = depots.Select(d => ((int)d["idRequest"]!).ToString(CultureInfo.InvariantCulture)).ToList();
        var dematsV2 = await Lignes(copieV2, $"""
            SELECT d.*, m.DMND_NUM_DEMANDE, m.DMND_NOM, m.DMND_CODE_PROSS, m.DMND_NUM_INDICATIF, m.DMND_NUM_LIAISON, m.DMND_ARRIVEE_SAISIE,
                   m.DMND_ID_DSRCS, m.DMND_ETAT_DEMANDE, a.AFFRE_LIBELLE, a.AFFRE_INPI_MONTANT_TTC
            FROM DEMAT_DCA AS d JOIN DEMANDE AS m ON m.DMND_ID_DMND = d.DMTDCA_ID_DMND JOIN AFFAIRE AS a ON a.AFFRE_ID_AFFRE = m.DMND_ID_AFFRE
            WHERE d.DMTDCA_ORIGINE = 'INPI_DCA' AND d.DMTDCA_IDREQUEST IN ({string.Join(",", idsRequest.Select(i => "'" + i + "'"))})
            """);
        exiger(dematsV2.Count == depots.Count,
            $"les {depots.Count} dépôts du jeu sont dans la copie de dev, avec leur demande et leur affaire (trouvés : {dematsV2.Count})");
        // Un dépôt absent de la copie de dev ne se compare pas : la section s'arrête sur l'échec ci-dessus. Avant (lot 26 du plan-78e3a1ea), seul
        // « aucun dépôt » l'arrêtait ; à 12 sur 14, elle plantait plus bas (KeyNotFoundException) et cachait les sections LRAR, BODACC et INPI.
        if (dematsV2.Count != depots.Count) return;
        var v2ParId = dematsV2.ToDictionary(d => (string)d["DMTDCA_IDREQUEST"]!);
        var sirens = dematsV2.Select(d => (string?)d["DMTDCA_CODE_IDENTIFIANT"]).Where(s => s is not null).Distinct().ToList();

        // --- 1. Les bases jetables : la commune et le greffe 3801, migrations du depot, puis les tables V2 que l'echange lit et ecrit,
        // creees comme dans la base V3 de la copie (memes colonnes, memes types), et les lignes dont il a besoin.
        await using var commune = await BaseJetable.CreerAsync("EchangesDematCommune");
        await using var greffe = await BaseJetable.CreerAsync("EchangesDemat" + Greffe);
        var migrations = Path.Combine(racine, "Base", "migrations");
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, migrations);
        foreach (var t in new[] { "AFFAIRE", "DEMANDE", "ARRIVEE", "LIGNE_RAPP_GENE", "DEMAT_DCA", "TYPE_PJ_CREFO", "DEMAT_PJ_CONTROLE",
                                  "DEMAT_LIASSE_CFE", "DEMAT_CREFO_PJ", "DEMAT_MAJFO_DCA" })
            await CopierStructure(copieV3, greffe.Connexion, "v2." + t);
        var listeSirens = string.Join(",", sirens.Select(s => "'" + s + "'"));
        await CopierLignes(copieV3, greffe.Connexion, "rcs.Dossier", $"Siren IN ({listeSirens})");
        var societes = $"IdDossier IN (SELECT Id FROM rcs.Dossier WHERE Siren IN ({listeSirens}))";
        await CopierLignes(copieV3, greffe.Connexion, "rcs.Identite", $"Id IN (SELECT IdIdentite FROM rcs.Dossier WHERE Siren IN ({listeSirens}) UNION SELECT IdIdentite FROM rcs.DossierMorale WHERE {societes})");
        await CopierLignes(copieV3, greffe.Connexion, "rcs.DossierMorale", societes);
        await CopierLignes(copieV2, greffe.Connexion, "TYPE_PJ_CREFO", "1 = 1", "v2.TYPE_PJ_CREFO");
        await CopierLignes(copieV3, greffe.Connexion, "soc.Compte", $"CompteWindows = '{DematComptesAnnuels.AgentEdi}'");
        await Sql(greffe.Connexion, """
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut)
            VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'Numéro des arrivées, type Demande', 'LAQC', 2, 'A', '', 5, 1);
            """);
        // Les controles : la ligne DEMAT_PJ_CONTROLE remise « en cours » (avant la reponse), la liasse, sa demande et la piece controlee.
        var idsControles = string.Join(",", controles.Select(c => (int)c["id"]!));
        var termines = await Lignes(copieV2, $"""
            SELECT TOP (10) c.DMCTLPJ_ID_DMCTLPJ FROM DEMAT_PJ_CONTROLE AS c JOIN DEMAT_LIASSE_CFE AS l ON l.DMTLCF_ID_DMTLCF = c.DMCTLPJ_ID_DEMAT
            JOIN DEMANDE AS m ON m.DMND_ID_DMND = l.DMTLCF_ID_DMND WHERE c.DMCTLPJ_ETAT_TRAITEMENT = '{DematControlePieces.Termine}' ORDER BY 1
            """);
        var idsTous = idsControles + (termines.Count > 0 ? "," + string.Join(",", termines.Select(t => (int)t["DMCTLPJ_ID_DMCTLPJ"]!)) : "");
        var liasses = string.Join(",", (await Lignes(copieV2, $"SELECT DMTLCF_ID_DMND FROM DEMAT_LIASSE_CFE WHERE DMTLCF_ID_DMTLCF IN (SELECT DMCTLPJ_ID_DEMAT FROM DEMAT_PJ_CONTROLE WHERE DMCTLPJ_ID_DMCTLPJ IN ({idsTous}))"))
            .Select(l => $"{l["DMTLCF_ID_DMND"] ?? 0}").Append("0"));
        await CopierLignes(copieV3, greffe.Connexion, "rcs.DemandeLiee", $"Id IN ({liasses})", "jeu.Demande");
        await CopierLignes(copieV2, greffe.Connexion, "DEMAT_LIASSE_CFE", $"DMTLCF_ID_DMTLCF IN (SELECT DMCTLPJ_ID_DEMAT FROM DEMAT_PJ_CONTROLE WHERE DMCTLPJ_ID_DMCTLPJ IN ({idsTous}))", "v2.DEMAT_LIASSE_CFE");
        await CopierLignes(copieV2, greffe.Connexion, "DEMAT_CREFO_PJ", $"DMCOPJ_ID_DMCOPJ IN (SELECT DMCTLPJ_ID_DMCOPJ FROM DEMAT_PJ_CONTROLE WHERE DMCTLPJ_ID_DMCTLPJ IN ({idsTous}))", "v2.DEMAT_CREFO_PJ");
        await CopierLignes(copieV2, greffe.Connexion, "DEMAT_PJ_CONTROLE", $"DMCTLPJ_ID_DMCTLPJ IN ({idsTous})", "v2.DEMAT_PJ_CONTROLE");
        var reponsesV2 = (await Lignes(copieV2, $"""
            SELECT DMCTLPJ_ID_DMCTLPJ, DMCTLPJ_ETAT_TRAITEMENT, DMCTLPJ_CODE_ERREUR, DMCTLPJ_MESSAGE_ERREUR, DMCTLPJ_RESULTAT FROM DEMAT_PJ_CONTROLE
            WHERE DMCTLPJ_ID_DMCTLPJ IN ({idsTous}) ORDER BY 1
            """)).ToDictionary(r => (int)r["DMCTLPJ_ID_DMCTLPJ"]!);
        await Sql(greffe.Connexion, $"""
            UPDATE jeu.ControlePieceV2 SET DMCTLPJ_ETAT_TRAITEMENT = '1', DMCTLPJ_CODE_ERREUR = NULL, DMCTLPJ_MESSAGE_ERREUR = NULL, DMCTLPJ_RESULTAT = NULL,
                   DMCTLPJ_DATE_TRAITEMENT = NULL WHERE DMCTLPJ_ID_DMCTLPJ IN ({idsTous});
            """);
        var instance = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource;
        var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        authentification.Remove("Data Source");
        await Sql(commune.Connexion, """
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES (@c, 'Greffe 3801 du banc', @s, 'RIG_BANC_3801', @v3, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
            """, ("@c", Greffe), ("@s", instance), ("@v3", greffe.Nom));
        Console.WriteLine($"Bases : {commune.Nom}, {greffe.Nom} ; copie de dev lue : {donnees["copie"]}, {donnees["baseV3"]} ({serveurCopie})");

        // --- 2. Les fichiers recus, refabriques, dans le dossier de reception ; la V3 les prend par son planificateur.
        var travail = Path.Combine(Path.GetTempPath(), "EchangesCheckDemat_" + Guid.NewGuid().ToString("N")[..8]);
        var reception = Path.Combine(travail, "reception");
        var pieces = Path.Combine(travail, "pieces");
        Directory.CreateDirectory(Path.Combine(reception, DematReception.SousDossierDca));
        Directory.CreateDirectory(Path.Combine(reception, DematReception.SousDossierControle));
        foreach (var d in depots)
        {
            var id = ((int)d["idRequest"]!).ToString(CultureInfo.InvariantCulture);
            await File.WriteAllBytesAsync(Path.Combine(reception, DematReception.SousDossierDca, $"{Greffe}_DCA_{id}.zip"),
                ZipRecu((string)v2ParId[id]["DMTDCA_XMLT"]!, d["pieces"]!.AsArray().Select(p => p!.AsObject()).ToList()));
        }
        foreach (var (idControle, reponse) in reponsesV2)
            await File.WriteAllTextAsync(Path.Combine(reception, DematReception.SousDossierControle, $"{Greffe}_DEMAT_PJ_CONTROLE_{idControle}.json"),
                (string)reponse["DMCTLPJ_RESULTAT"]!, new UTF8Encoding(false));
        // Un fichier du greffe dont le nom n'a pas « <greffe>_ » : refuse, range dans « Rejetés » (CheckCreateFicent, DematPjControle.cs:622-627).
        await File.WriteAllTextAsync(Path.Combine(reception, DematReception.SousDossierControle, $"{Greffe}sans_tiret.json"), "{}");

        IConfiguration Config(params (string Cle, string? Valeur)[] cles)
        {
            var valeurs = new Dictionary<string, string?> { [CatalogueGreffes.CleAuthentification] = authentification.ConnectionString };
            foreach (var (cle, valeur) in cles) valeurs[cle] = valeur;
            return new ConfigurationBuilder().AddInMemoryCollection(valeurs).Build();
        }
        var baseCommune = new BaseRig(commune.Connexion);
        var actif = Config((DematReception.CleGreffes, Greffe), (DematReception.CleDossierReception, reception), (DematReception.CleDossierPieces, pieces));
        var catalogue = new CatalogueGreffes(baseCommune, actif);
        var journal = new JournalErreurs(baseCommune, NullLogger<JournalErreurs>.Instance);
        var numeros = new DistributeurNumeros();
        DematReception Reception(IConfiguration c) => new(catalogue, baseCommune, numeros, journal, new ReglagesSupervision(), c, NullLogger<DematReception>.Instance);
        var demat = Reception(actif);
        var fiche = (await catalogue.ListerAsync()).Single(x => x.Code == Greffe);
        var element = 0L;
        async Task<string> Passage()
        {
            var charges = await demat.ChargesDuesAsync(fiche, DateTime.UtcNow, CancellationToken.None);
            foreach (var charge in charges) await demat.TraiterAsync(new ElementFile(++element, DematReception.NomTraitement, Greffe, charge, 0), CancellationToken.None);
            return string.Join(",", charges);
        }
        var chargesPremier = await Passage();
        exiger(chargesPremier == $"{DematReception.ChargeRecevoir},{DematReception.ChargeIntegrer}",
            $"planification : des fichiers du greffe en attente rendent « recevoir » puis « intégrer » dus ({chargesPremier})");
        var journalTechnique = await Lignes(commune.Connexion, $"SELECT Message FROM soc.ErreurTechnique WHERE Programme = 'traitement {DematReception.NomTraitement}'");
        // Le seul message attendu : le fichier mal nomme, rejete comme la V2 le range dans « Rejetés ».
        exiger(journalTechnique.Count == 1 && ((string)journalTechnique[0]["Message"]!).Contains("sans_tiret"),
            $"journal technique : seul le fichier mal nommé est signalé ({string.Join(" | ", journalTechnique.Select(j => j["Message"]))})");
        exiger(Directory.GetFiles(Path.Combine(reception, DematReception.SousDossierDca)).Length == 0
               && Directory.GetFiles(Path.Combine(reception, DematReception.SousDossierDca, DematControlePieces.DossierTraites)).Length == depots.Count
               && File.Exists(Path.Combine(reception, DematReception.SousDossierControle, DematControlePieces.DossierRejetes, $"{Greffe}sans_tiret.json")),
            $"les {depots.Count} zips sont rangés dans « Traités », le fichier mal nommé dans « Rejetés »");

        // --- 3. Les comptes annuels : V3 contre RIG v2, depot par depot.
        var dematsV3 = (await Lignes(greffe.Connexion, $"""
            SELECT d.*, m.DMND_NUM_DEMANDE, m.DMND_NOM, m.DMND_CODE_PROSS, m.DMND_NUM_INDICATIF, m.DMND_NUM_LIAISON, m.DMND_ARRIVEE_SAISIE,
                   m.DMND_ID_DSRCS, m.DMND_ETAT_DEMANDE, m.DMND_EN_COURS, m.DMND_ID_UTLST, m.DMND_NOM_UTILISATEUR, a.AFFRE_LIBELLE, a.AFFRE_INPI_MONTANT_TTC,
                   r.ARRV_MODE_ARRIVEE
            FROM jeu.ComptesRecusV2 AS d JOIN jeu.DemandeV2 AS m ON m.DMND_ID_DMND = d.DMTDCA_ID_DMND JOIN jeu.AffaireV2 AS a ON a.AFFRE_ID_AFFRE = m.DMND_ID_AFFRE
            LEFT JOIN jeu.ArriveeV2 AS r ON r.ARRV_ID_ARRV = m.DMND_ID_ARRV
            """)).ToDictionary(d => (string)d["DMTDCA_IDREQUEST"]!);
        var fluxV3 = (await Lignes(commune.Connexion, $"SELECT Id, Etat, RigId, Reference, Erreur FROM edi.FluxEntrant WHERE CodeEdi = '{DematComptesAnnuels.CodeEdi}'"))
            .ToDictionary(x => new ParametresV2((string?)x["Reference"]).Lire("IdRequest") ?? "?");
        string[] colonnesDemat =
        [
            "DMTDCA_CODE_IDENTIFIANT", "DMTDCA_NUM_GESTION", "DMTDCA_RAISON_SOCIALE", "DMTDCA_DEPOT_EMETTEUR", "DMTDCA_NUMERO_NATIONAL_INPI", "DMTDCA_IDREQUEST",
            "DMTDCA_CONFIDENTIALITE", "DMTDCA_RESULTAT_CONFI", "DMTDCA_PRESENTATION_SIMPLIFIEE", "DMTDCA_ORIGINE", "DMTDCA_DISPENSE_ANNEXE",
            "DMTDCA_NOM_FICHIER", "DMTDCA_NOM_FICHIER_DECLA_CONFI", "DMTDCA_NOM_FICHIER_RESULTAT_CONFI", "DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE",
            "DMTDCA_NOM_FICHIER_RAPPORT_CAC", "DMTDCA_NOM_FICHIER_BORDEREAU_MANDATAIRE", "DMTDCA_XML", "DMTDCA_XML_PAIEMENT", "DMTDCA_XMLT",
            "DMND_CODE_PROSS", "DMND_NUM_INDICATIF", "DMND_NUM_LIAISON", "DMND_ARRIVEE_SAISIE", "DMND_ID_DSRCS", "AFFRE_LIBELLE", "AFFRE_INPI_MONTANT_TTC",
        ];
        var compares = 0;
        var complets = 0;
        var montantsChanges = new List<string>();
        var niveaux = new SortedSet<string>();
        foreach (var d in depots)
        {
            var id = ((int)d["idRequest"]!).ToString(CultureInfo.InvariantCulture);
            var v2 = v2ParId[id];
            var referenceV2 = new ParametresV2((string)d["referenceV2"]!);
            // La V2 d'avant la fiche 17488 (sept. 2025) ne mettait pas la cloture dans le nom ; la copie reduite peut manquer l'inscrit PM du
            // dossier : le nom de la demande n'est alors pas comparable, tout le reste l'est.
            var nomComparable = Regex.IsMatch(referenceV2.Lire("NomDemande") ?? "", @"\(\d{2}/\d{2}/\d{4}\)$")
                                && (int)(await Scalaire(greffe.Connexion, $"SELECT COUNT(*) FROM rcs.InscritMoral AS p JOIN rcs.Dossier AS s ON s.Id = p.IdDossier WHERE s.Siren = '{v2["DMTDCA_CODE_IDENTIFIANT"]}'"))! > 0;
            if (!dematsV3.TryGetValue(id, out var v3) || !fluxV3.TryGetValue(id, out var flux))
            {
                exiger(false, $"dépôt {id} : intégré par la V3 (flux : {(fluxV3.TryGetValue(id, out var fx) ? $"état {fx["Etat"]}, {fx["Erreur"]}" : "absent")})");
                continue;
            }
            var ecarts = new List<string>();
            foreach (var c in colonnesDemat)
            {
                if (Texte(v2[c]) == Texte(v3[c])) continue;
                // Le montant INPI de l'affaire : dans la copie, quelques affaires l'ont vu change APRES l'integration (aucun des montants du depot
                // recu ne le donne). L'integration de la V2 ecrit greffesCarts.total / 100 (FluxGeneriqueDca.cs:429-434) : compare au depot recu.
                if (c == "AFFRE_INPI_MONTANT_TTC"
                    && Regex.Match((string)v2["DMTDCA_XMLT"]!, @"<greffesCarts>\s*<numNat>[^<]*</numNat>\s*<total>(\d+)</total>") is { Success: true } panier
                    && Texte(decimal.Parse(panier.Groups[1].Value, CultureInfo.InvariantCulture) / 100) == Texte(v3[c]))
                {
                    montantsChanges.Add($"{id} : {Texte(v2[c])} dans la copie, {Texte(v3[c])} au dépôt reçu");
                    continue;
                }
                ecarts.Add($"{c} : {Difference(Texte(v2[c]), Texte(v3[c]))}");
            }
            // Le flux : son etat, sa reference (le numero de demande ramene a sa forme D + annee + quantieme + chrono).
            static string Reference(ParametresV2 p, bool avecNom)
            {
                var copie = new ParametresV2(p.ToString());
                if (copie.Lire("NumDemande") is { } n) copie.Fixer("NumDemande", Regex.IsMatch(n, @"^D\d{10}$") ? "D<aaqqqnnnnn>" : n);
                if (!avecNom) copie.Fixer("NomDemande", "<non comparé>");
                return copie.ToString();
            }
            var refV3 = new ParametresV2((string?)flux["Reference"]);
            if ((int)d["etatFluxV2"]! != (int)flux["Etat"]!) ecarts.Add($"état du flux : V2 {d["etatFluxV2"]} / V3 {flux["Etat"]} ({flux["Erreur"]})");
            if (Reference(referenceV2, nomComparable) != Reference(refV3, nomComparable))
                ecarts.Add($"référence du flux : V2 « {Reference(referenceV2, nomComparable)} » / V3 « {Reference(refV3, nomComparable)} »");
            if ((int)flux["RigId"]! != (int)v3["DMTDCA_ID_DMND"]!) ecarts.Add("le flux ne porte pas la demande créée (RigId)");
            if (nomComparable && referenceV2.Lire("NomDemande") != (string?)v3["DMND_NOM"]) ecarts.Add($"DMND_NOM : V2 « {referenceV2.Lire("NomDemande")} » / V3 « {v3["DMND_NOM"]} »");
            // Ce qui a change apres l'integration dans la copie (la demande validee par un agent, la ligne traitee) : compare au code V2.
            if ((string?)v3["DMND_ETAT_DEMANDE"] != "Q" || (bool)v3["DMND_EN_COURS"]! || (string?)v3["DMTDCA_ETAT_TRAITEMENT"] != "1"
                || (string?)v3["ARRV_MODE_ARRIVEE"] != "EDI" || (string?)v3["DMND_NOM_UTILISATEUR"] != DematComptesAnnuels.AgentEdi)
                ecarts.Add($"à l'intégration, RIG v2 laisse la demande qualifiée close (Q, EN_COURS 0), arrivée EDI, agent AMISERVICE, ligne DEMAT_DCA à 1 : V3 {v3["DMND_ETAT_DEMANDE"]}/{v3["DMND_EN_COURS"]}/{v3["ARRV_MODE_ARRIVEE"]}/{v3["DMND_NOM_UTILISATEUR"]}/{v3["DMTDCA_ETAT_TRAITEMENT"]}");
            // Les pieces deposees : un dossier par ligne, les fichiers que la ligne nomme, puis chaque PDF recu sous « <type>-<nom> ».
            var dossierDepot = Path.Combine(pieces, Greffe, ((int)v3["DMTDCA_ID_DMTDCA"]!).ToString("D10", CultureInfo.InvariantCulture));
            var attendus = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in colonnesDemat.Where(c => c.StartsWith("DMTDCA_NOM_FICHIER", StringComparison.Ordinal)))
                if (v3[c] is string { Length: > 0 } n) attendus.Add(n);
            foreach (var p in d["pieces"]!.AsArray().Select(p => p!.AsObject()).Where(p => (string)p["type"]! == "PDF"))
                attendus.Add((string)p["reference"]! + "-" + (string)p["nom"]!);
            var deposes = Directory.Exists(dossierDepot) ? new SortedSet<string>(Directory.GetFiles(dossierDepot).Select(Path.GetFileName)!, StringComparer.OrdinalIgnoreCase) : [];
            if (!deposes.SetEquals(attendus)) ecarts.Add($"pièces déposées : {string.Join(", ", deposes)} / attendues {string.Join(", ", attendus)}");
            compares++;
            if (nomComparable) complets++;
            niveaux.Add(Regex.Match((string)v2["DMTDCA_XMLT"]!, "<niveauConfidentialite>(.*?)</niveauConfidentialite>").Groups[1].Value);
            exiger(ecarts.Count == 0,
                $"dépôt INPI {id} ({v2["DMTDCA_RAISON_SOCIALE"]}) : V3 = RIG v2, {colonnesDemat.Length} colonnes, flux et {attendus.Count} pièces" +
                (nomComparable ? "" : " (nom de la demande non comparable : V2 d'avant la fiche 17488 ou inscrit PM absent de la copie)") +
                (ecarts.Count == 0 ? "" : " -- " + string.Join(" || ", ecarts.Take(4))));
        }
        exiger(compares == depots.Count && complets >= 5,
            $"{compares} dépôts réels comparés, dont {complets} entièrement (nom de la demande compris) ; niveaux de confidentialité rejoués : {string.Join(", ", niveaux)}" +
            (montantsChanges.Count == 0 ? "" : $" ; montant INPI de l'affaire changé dans la copie après l'intégration, comparé au dépôt reçu : {string.Join(" ; ", montantsChanges)}"));

        // --- 4. Le controle des pieces : chaque reponse reelle, integree, comparee a ce que RIG v2 a ecrit.
        var controlesV3 = (await Lignes(greffe.Connexion, $"""
            SELECT DMCTLPJ_ID_DMCTLPJ, DMCTLPJ_ETAT_TRAITEMENT, DMCTLPJ_CODE_ERREUR, DMCTLPJ_MESSAGE_ERREUR, DMCTLPJ_RESULTAT FROM jeu.ControlePieceV2
            WHERE DMCTLPJ_ID_DMCTLPJ IN ({idsTous})
            """)).ToDictionary(r => (int)r["DMCTLPJ_ID_DMCTLPJ"]!);
        var fluxControles = (await Lignes(commune.Connexion, $"SELECT RigId, Etat, Reference, Erreur FROM edi.FluxEntrant WHERE CodeEdi = '{DematControlePieces.CodeEdi}'"))
            .ToDictionary(x => (int)x["RigId"]!);
        var ecartsControles = new List<string>();
        foreach (var (idControle, v2) in reponsesV2)
        {
            var v3 = controlesV3[idControle];
            foreach (var c in new[] { "DMCTLPJ_ETAT_TRAITEMENT", "DMCTLPJ_CODE_ERREUR", "DMCTLPJ_MESSAGE_ERREUR" })
                if (Texte(v2[c]) != Texte(v3[c])) ecartsControles.Add($"contrôle {idControle} {c} : V2 « {Texte(v2[c])} » / V3 « {Texte(v3[c])} »");
            if (!JsonNode.DeepEquals(JsonNode.Parse((string)v2["DMCTLPJ_RESULTAT"]!), JsonNode.Parse((string?)v3["DMCTLPJ_RESULTAT"] ?? "null")))
                ecartsControles.Add($"contrôle {idControle} : la réponse gardée diffère");
            if (controles.FirstOrDefault(c => (int)c["id"]! == idControle) is { } attendu)
            {
                var fl = fluxControles.GetValueOrDefault(idControle);
                if (fl is null || (int)fl["Etat"]! != (int)attendu["etatFluxV2"]! || (string?)fl["Reference"] != (string)attendu["referenceV2"]!)
                    ecartsControles.Add($"contrôle {idControle}, flux : V2 « {attendu["etatFluxV2"]} {attendu["referenceV2"]} » / V3 « {fl?["Etat"]} {fl?["Reference"]} {fl?["Erreur"]} »");
            }
        }
        exiger(ecartsControles.Count == 0 && controles.Count >= 5,
            $"contrôle des pièces : {reponsesV2.Count} réponses réelles intégrées ({controles.Count} en erreur, référence du flux comprise ; {reponsesV2.Count - controles.Count} terminées), V3 = RIG v2" +
            (ecartsControles.Count == 0 ? "" : " -- " + string.Join(" || ", ecartsControles.Take(4))));
        var texteForme = (string?)controlesV3.Values.First()["DMCTLPJ_RESULTAT"] ?? "";
        exiger(texteForme.Contains('\n') && !texteForme.Contains('\r') && !texteForme.Split('\n').Any(string.IsNullOrWhiteSpace),
            "la réponse gardée est remise en forme comme la V2 actuelle (AmiJson.FormatJson puis RemoveEmptyLines : lignes jointes par « \\n », aucune ligne vide)");

        // --- 5. Un second passage ne refait rien ; refus et jumeaux.
        var avant = await Scalaire(greffe.Connexion, "SELECT CONCAT((SELECT COUNT(*) FROM jeu.DemandeV2), '|', (SELECT COUNT(*) FROM jeu.ComptesRecusV2))");
        var chargesSecond = await Passage();
        exiger(chargesSecond == "" && (string?)await Scalaire(greffe.Connexion, "SELECT CONCAT((SELECT COUNT(*) FROM jeu.DemandeV2), '|', (SELECT COUNT(*) FROM jeu.ComptesRecusV2))") == (string?)avant,
            $"second passage : rien n'est dû, rien n'est réécrit ({avant})");

        // Le meme zip redepose : refuse (deja recu) et range dans « Rejetés » ; jumeau, le premier depot l'a ete.
        var premier = depots[0];
        var idPremier = ((int)premier["idRequest"]!).ToString(CultureInfo.InvariantCulture);
        var zipPremier = Path.Combine(reception, DematReception.SousDossierDca, DematControlePieces.DossierTraites, $"{Greffe}_DCA_{idPremier}.zip");
        File.Copy(zipPremier, Path.Combine(reception, DematReception.SousDossierDca, $"{Greffe}_DCA_{idPremier}.zip"));
        await Passage();
        exiger(File.Exists(Path.Combine(reception, DematReception.SousDossierDca, DematControlePieces.DossierRejetes, $"{Greffe}_DCA_{idPremier}.zip"))
               && (int)(await Scalaire(commune.Connexion, $"SELECT COUNT(*) FROM edi.FichierEntrant WHERE Nom = '{Greffe}_DCA_{idPremier}.zip'"))! == 1,
            "un zip déjà reçu n'est pas repris (rangé dans « Rejetés ») ; jumeau : sa première réception a été intégrée");

        // Un autre depot (autre id INPI) au meme numero national : refus « doublon » (#395) ; jumeau, un numero national neuf est integre.
        var xmltPremier = (string)v2ParId[idPremier]["DMTDCA_XMLT"]!;
        var numNat = Regex.Match(xmltPremier, "<numNat>(.*?)</numNat>").Groups[1].Value;
        string Autre(string xml, int nouvelId, string? nouveauNumNat)
        {
            var doc = XDocument.Parse(xml);
            doc.Root!.Element("id")!.Value = nouvelId.ToString(CultureInfo.InvariantCulture);
            if (nouveauNumNat is not null) doc.Root!.Element("annualAccount")!.Element("numNat")!.Value = nouveauNumNat;
            return doc.Declaration + Environment.NewLine + doc.Root;
        }
        var piecesPremier = premier["pieces"]!.AsArray().Select(p => p!.AsObject()).ToList();
        await File.WriteAllBytesAsync(Path.Combine(reception, DematReception.SousDossierDca, $"{Greffe}_DCA_9000001.zip"), ZipRecu(Autre(xmltPremier, 9000001, null), piecesPremier));
        await File.WriteAllBytesAsync(Path.Combine(reception, DematReception.SousDossierDca, $"{Greffe}_DCA_9000002.zip"), ZipRecu(Autre(xmltPremier, 9000002, "K99999999999"), piecesPremier));
        await Passage();
        var doublon = await Lignes(commune.Connexion, "SELECT Etat, Erreur, Reference FROM edi.FluxEntrant WHERE Reference LIKE 'IdRequest=9000001;%'");
        var neuf = await Lignes(commune.Connexion, "SELECT Etat, Erreur, Reference FROM edi.FluxEntrant WHERE Reference LIKE 'IdRequest=9000002;%'");
        exiger(doublon.Count == 1 && (int)doublon[0]["Etat"]! == EtatsFluxEntrant.ErreurIntegration
               && ((string)doublon[0]["Erreur"]!).StartsWith($"Le numéro national INPI {numNat} est déjà associée au DCA d'id request {idPremier}", StringComparison.Ordinal)
               && neuf.Count == 1 && (int)neuf[0]["Etat"]! == EtatsFluxEntrant.Integre,
            $"doublon du numéro national : refusé avec le message de la V2 ({(doublon.Count == 1 ? doublon[0]["Erreur"] : "aucun flux")}) ; jumeau, un numéro neuf est intégré");

        // Une mise a jour (INPI_DCA_MAJ, meme id INPI) : sur une demande validee, le flux est annule (motif de la V2) ; jumeau, sur une demande
        // encore qualifiee, elle est integree : une ligne DEMAT_MAJFO_DCA de plus, le dossier des pieces refait, aucune demande neuve.
        var idSecond = ((int)depots[1]["idRequest"]!).ToString(CultureInfo.InvariantCulture);
        await Sql(greffe.Connexion, $"UPDATE jeu.DemandeV2 SET DMND_ETAT_DEMANDE = 'V' WHERE DMND_ID_DMND = (SELECT DMTDCA_ID_DMND FROM jeu.ComptesRecusV2 WHERE DMTDCA_IDREQUEST = '{idPremier}')");
        var demandesAvant = await Scalaire(greffe.Connexion, "SELECT COUNT(*) FROM jeu.DemandeV2");
        var boiteMaj = Directory.CreateDirectory(Path.Combine(reception, DematComptesAnnuels.CodeMaj)).FullName;
        var secondes = depots[1]["pieces"]!.AsArray().Select(p => p!.AsObject()).ToList();
        var zipSecond = ZipRecu((string)v2ParId[idSecond]["DMTDCA_XMLT"]!, secondes);
        async Task<Dictionary<string, object?>> Maj(string id, byte[] zip)
        {
            await File.WriteAllBytesAsync(Path.Combine(boiteMaj, $"{Greffe}_DCA_MAJ_{id}.zip"), zip);
            await Passage();
            return (await Lignes(commune.Connexion, $"SELECT TOP (1) f.Id, f.Etat, f.Erreur, f.Reference FROM edi.FluxEntrant AS f JOIN edi.FichierEntrant AS e ON e.Id = f.IdFichier WHERE e.Nom = '{Greffe}_DCA_MAJ_{id}.zip' ORDER BY f.Id DESC"))[0];
        }
        async Task<int> Regularisations() => (int)(await Scalaire(greffe.Connexion, "SELECT COUNT(*) FROM jeu.MessageComptesV2"))!;
        var majValidee = await Maj(idPremier, ZipRecu(xmltPremier, piecesPremier));
        exiger((int)majValidee["Etat"]! == EtatsFluxEntrant.Annule
               && (string?)majValidee["Erreur"] == "Motif d'annulation : Réception d'une mise à jour de DCA sur une demande Validee"
               && new ParametresV2((string?)majValidee["Reference"]).Lire("CreateDemat") == "Non" && await Regularisations() == 0,
            "INPI_DCA_MAJ : sur une demande validée, flux annulé avec le motif de la V2, rien d'écrit");
        var idDcaSecond = (int)(await Scalaire(greffe.Connexion, $"SELECT DMTDCA_ID_DMTDCA FROM jeu.ComptesRecusV2 WHERE DMTDCA_IDREQUEST = '{idSecond}'"))!;
        var dossierSecond = Path.Combine(pieces, Greffe, idDcaSecond.ToString("D10", CultureInfo.InvariantCulture));
        var temoin = Path.Combine(dossierSecond, "temoin-d-avant.txt");
        await File.WriteAllTextAsync(temoin, "avant");
        // Une piece illisible : tout est annule, le dossier d'avant est remis.
        var abime = await Maj(idSecond, Remplacer(zipSecond, (string)secondes.First(p => (string)p["type"]! == "PDF")["nom"]!, [1, 2, 3]));
        exiger((int)abime["Etat"]! == EtatsFluxEntrant.ErreurIntegration && await Regularisations() == 0 && File.Exists(temoin)
               && Directory.GetDirectories(Path.Combine(pieces, Greffe), "*.avant-*").Length == 0, "INPI_DCA_MAJ : pièce illisible, rien d'écrit et le dossier d'avant est remis en place");
        var majQualifiee = await Maj(idSecond, zipSecond);
        var ligneMaj = (await Lignes(greffe.Connexion, $"SELECT * FROM jeu.MessageComptesV2 WHERE MAJFO_ID_DMTDCA = {idDcaSecond}")).SingleOrDefault();
        exiger((int)majQualifiee["Etat"]! == EtatsFluxEntrant.Integre && ligneMaj is not null && Convert.ToInt32(ligneMaj["MAJFO_NUM_ORDRE"]) == 2 && (string?)ligneMaj["MAJFO_EMETTEUR"] == "INPI"
               && !File.Exists(temoin) && Directory.GetFiles(dossierSecond).Length > 0 && Directory.GetDirectories(Path.Combine(pieces, Greffe), "*.avant-*").Length == 0
               && Equals(await Scalaire(greffe.Connexion, "SELECT COUNT(*) FROM jeu.DemandeV2"), demandesAvant),
            $"INPI_DCA_MAJ : jumeau sur une demande qualifiée, une régularisation de rang 2, le dossier des pièces refait, aucune demande neuve ({majQualifiee["Erreur"]})");
        await Sql(commune.Connexion, $"UPDATE edi.FluxEntrant SET Etat = 1 WHERE Id = {majQualifiee["Id"]} OR (CodeEdi = 'INPI_DCA' AND Etat = 2)");
        await Passage();
        exiger(await Regularisations() == 1 && Equals(await Scalaire(greffe.Connexion, "SELECT COUNT(*) FROM jeu.DemandeV2"), demandesAvant)
               && (int)(await Scalaire(commune.Connexion, "SELECT COUNT(*) FROM edi.FluxEntrant WHERE Etat = 1"))! == 0, "coupure entre les deux bases : dépôts et régularisation finis sans rien refaire");
        await RegularisationsReellesAsync(greffe.Connexion, exiger);

        // L'activation : sans reglage, aucun greffe n'est actif (rien n'est pris) ; actif sans dossier = refus au demarrage ; « * » les active tous.
        var parDefaut = Reception(Config());
        Exception? sansDossier = null;
        try { Reception(Config((DematReception.CleGreffes, "*"))); } catch (InvalidOperationException e) { sansDossier = e; }
        File.Copy(zipPremier, Path.Combine(reception, DematReception.SousDossierDca, $"{Greffe}_DCA_ATTENTE.zip"));
        exiger(!parDefaut.EstActif(Greffe) && (await parDefaut.ChargesDuesAsync(fiche, DateTime.UtcNow, CancellationToken.None)).Count == 0
               && (await demat.ChargesDuesAsync(fiche, DateTime.UtcNow, CancellationToken.None)).Contains(DematReception.ChargeRecevoir)
               && sansDossier?.Message.Contains(DematReception.CleDossierReception) == true
               && Reception(Config((DematReception.CleGreffes, "*"), (DematReception.CleDossierReception, reception), (DematReception.CleDossierPieces, pieces))).EstActif("6901"),
            $"réglages : sans {DematReception.CleGreffes}, rien n'est pris (jumeau : le greffe actif a « recevoir » dû) ; actif sans dossier = refus au démarrage ; « * » les active tous");

        try { Directory.Delete(travail, true); }
        catch (IOException e) { Console.WriteLine("Nettoyage incomplet : " + e.Message); }
    }

    // ------------------------------------------------------------------------------------------------ le zip recu, refabrique

    /// <summary>
    /// Le zip que la V2 avait recu (EdiInpiDca.CreateZipFile, :16-217), refabrique : dca_inpi.xml = le XML technique garde par RIG v2, le JSON
    /// complet qu'il porte, annual_account.xml (son annualAccount), le catalogue des pieces (ArrayOfAttachment) et un PDF par piece recue.
    /// </summary>
    private static byte[] ZipRecu(string xmlt, IReadOnlyList<JsonObject> pieces)
    {
        var dca = XDocument.Parse(xmlt);
        var pdfs = pieces.Where(p => (string)p["type"]! == "PDF").ToList();
        var catalogue = new XElement("ArrayOfAttachment", pdfs.Select(p =>
        {
            var nom = (string)p["nom"]!;
            var tiret = nom.IndexOf('-');
            return new XElement("Attachment", new XElement("id", nom[..tiret]), new XElement("size", (int)p["octets"]!), new XElement("nomDocument", nom[(tiret + 1)..]),
                new XElement("typeDocument", (string)p["reference"]!), new XElement("documentExtension", "pdf"));
        }));
        using var m = new MemoryStream();
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Ajouter(string nom, byte[] octets)
            {
                using var s = zip.CreateEntry(nom).Open();
                s.Write(octets);
            }
            Ajouter(DematComptesAnnuels.FichierDca, new UTF8Encoding(false).GetBytes(xmlt));
            Ajouter(DematComptesAnnuels.FichierJsonComplet, new UTF8Encoding(false).GetBytes(dca.Root!.Element("JsonComplet")?.Value ?? "{}"));
            Ajouter(DematComptesAnnuels.FichierAnnualAccount, new UTF8Encoding(false).GetBytes(new XDocument(dca.Root!.Element("annualAccount")).ToString()));
            Ajouter(DematComptesAnnuels.FichierPieces, new UTF8Encoding(false).GetBytes(new XDocument(catalogue).ToString()));
            foreach (var p in pdfs) Ajouter((string)p["nom"]!, Pdf((string)p["reference"]! + " " + (string)p["nom"]!));
        }
        return m.ToArray();
    }

    /// <summary>Le meme zip, une entree remplacee.</summary>
    private static byte[] Remplacer(byte[] zip, string nom, byte[] octets)
    {
        using var m = new MemoryStream();
        m.Write(zip);
        using (var archive = new ZipArchive(m, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(nom)!.Delete();
            using var s = archive.CreateEntry(nom).Open();
            s.Write(octets);
        }
        return m.ToArray();
    }

    // Les regularisations que RIG v2 a recues en 2025-2026, tirees au sort (lot 15) : les deux XML qu'il en a tires, refaits du meme XML technique.
    private static async Task RegularisationsReellesAsync(string cn, Action<bool, string> exiger)
    {
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("INPI_DCA_MAJ réels : non joués, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }
        var cas = await Lignes(RigDev, $"""
            SELECT TOP (40) m.MAJFO_ID_MAJFO id, m.MAJFO_XML_TECHNIQUE t, m.MAJFO_XML_FONCTIONNEL f, m.MAJFO_XML_PAIEMENT p, m.MAJFO_INDICE_TRANS i, RTRIM(d.DMTDCA_NUM_GESTION) g
            FROM dbo.DEMAT_MAJFO_DCA m JOIN dbo.DEMAT_DCA d ON d.DMTDCA_ID_DMTDCA = m.MAJFO_ID_DMTDCA
            WHERE m.MAJFO_SENS = 'E' AND m.MAJFO_EMETTEUR = 'INPI' AND m.MAJFO_DATE_CREATION >= '20250301' ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', m.MAJFO_ID_MAJFO))
            """);
        static string Net(object? v) => (v?.ToString() ?? "").Replace("\r\n", "\n").TrimEnd();
        var ecarts = new List<string>();
        foreach (var c in cas)
        {
            var dca = DcaInpiRecu.Lire(Encoding.UTF8.GetBytes((string)c["t"]!))!;
            var champs = new[] { (Net(c["f"]) == Net(DematComptesAnnuels.XmlFonctionnel(dca, Greffe, (string?)c["g"] ?? "")), "fonctionnel"),
                (Net(c["p"]) == Net(DematComptesAnnuels.XmlPaiement(dca)), "paiement"), (Net(c["i"]) == dca.T("annualAccount/id"), "indice") }.Where(x => !x.Item1).Select(x => x.Item2).ToList();
            if (champs.Count > 0) ecarts.Add($"{c["id"]} ({string.Join(", ", champs)})");
        }
        exiger(cas.Count > 0 && ecarts.Count <= cas.Count / 10, $"INPI_DCA_MAJ, cas tirés au sort : {cas.Count - ecarts.Count}/{cas.Count} régularisations identiques à RIG v2 {string.Join(" ; ", ecarts)}");
    }

    private static byte[] Pdf(string titre)
    {
        using var doc = new PdfDocument();
        doc.Info.Title = titre;
        doc.AddPage();
        using var m = new MemoryStream();
        doc.Save(m);
        return m.ToArray();
    }

    // ------------------------------------------------------------------------------------------------ SQL

    private static Task Sql(string connexion, string sql, params (string Nom, object? Valeur)[] p) => LiensDuJeu.PoserAsync(connexion, BancBodacc.Ici(connexion, sql), () => Jouer(connexion, sql, p));
    private static async Task Jouer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(BancBodacc.Ici(connexion, sql), cn) { CommandTimeout = 300 };
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object?> Scalaire(string connexion, string sql)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(BancBodacc.Ici(connexion, sql), cn);
        var v = await cmd.ExecuteScalarAsync();
        return v is DBNull ? null : v;
    }

    private static async Task<List<Dictionary<string, object?>>> Lignes(string connexion, string sql)
    {
        var lues = new List<Dictionary<string, object?>>();
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(BancBodacc.Ici(connexion, sql), cn) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var l = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++) l[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            lues.Add(l);
        }
        return lues;
    }

    /// <summary>Une valeur en texte pour comparer : null = « NULL », un bit = 0/1, un montant a 2 decimales, une date a la seconde.</summary>
    private static string Texte(object? v) => v switch
    {
        null => "NULL",
        bool b => b ? "1" : "0",
        decimal d => d.ToString("0.00", CultureInfo.InvariantCulture),
        DateTime t => t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
    };

    private static string Court(string t) => t.Length > 120 ? t[..120] + "…" : t;

    /// <summary>Deux textes differents : la premiere ligne qui differe (un XML sur plusieurs lignes), sinon les deux valeurs.</summary>
    private static string Difference(string v2, string v3)
    {
        var l2 = v2.Split('\n');
        var l3 = v3.Split('\n');
        for (var i = 0; i < Math.Max(l2.Length, l3.Length); i++)
        {
            var a = i < l2.Length ? l2[i].TrimEnd('\r') : "(fin)";
            var b = i < l3.Length ? l3[i].TrimEnd('\r') : "(fin)";
            if (a != b) return $"ligne {i + 1} : V2 « {Court(a.Trim())} » / V3 « {Court(b.Trim())} »";
        }
        // Mêmes lignes : le premier caractère qui diffère et ce qui l'entoure, les fins de ligne en clair.
        var ici = Enumerable.Range(0, Math.Min(v2.Length, v3.Length)).FirstOrDefault(i => v2[i] != v3[i], Math.Min(v2.Length, v3.Length));
        string Autour(string t) => t[Math.Max(0, ici - 20)..Math.Min(t.Length, ici + 20)].Replace("\r", "\\r").Replace("\n", "\\n");
        return $"fins de ligne, V2 « {Autour(v2)} » / V3 « {Autour(v3)} »";
    }

    /// <summary>Cree dans <paramref name="cible"/> la table <paramref name="table"/> telle qu'elle est dans <paramref name="source"/> (colonnes, types,
    /// nullite, identite ; ni cles etrangeres ni index), si elle n'y est pas.</summary>
    private static async Task CopierStructure(string source, string cible, string table)
    {
        if (LiensDuJeu.CibleDe(table) != table) { await LiensDuJeu.DemandesDUnExtraitAsync(cible); return; }
        var colonnes = await Lignes(source, $"""
            SELECT c.name, t.name AS type, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity
            FROM sys.columns AS c JOIN sys.types AS t ON t.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID('{table}') ORDER BY c.column_id
            """);
        if (colonnes.Count == 0) throw new InvalidOperationException($"{table} absente de la base V3 de la copie de dev");
        static string Type(Dictionary<string, object?> c)
        {
            var t = (string)c["type"]!;
            var l = Convert.ToInt32(c["max_length"], CultureInfo.InvariantCulture);
            return t switch
            {
                "varchar" or "char" or "varbinary" or "binary" => $"{t}({(l == -1 ? "max" : l.ToString(CultureInfo.InvariantCulture))})",
                "nvarchar" or "nchar" => $"{t}({(l == -1 ? "max" : (l / 2).ToString(CultureInfo.InvariantCulture))})",
                "decimal" or "numeric" => $"{t}({c["precision"]}, {c["scale"]})",
                "datetime2" or "time" or "datetimeoffset" => $"{t}({c["scale"]})",
                _ => t,
            };
        }
        var definition = string.Join(", ", colonnes.Select(c =>
            $"[{c["name"]}] {Type(c)}{((bool)c["is_identity"]! ? " IDENTITY(1, 1)" : "")}{((bool)c["is_nullable"]! ? " NULL" : " NOT NULL")}"));
        await Sql(cible, $"IF OBJECT_ID('{table}', 'U') IS NULL CREATE TABLE {table} ({definition});");
    }

    /// <summary>Recopie les lignes de <paramref name="table"/> qui repondent a <paramref name="filtre"/>, colonnes communes, identites gardees.</summary>
    private static async Task CopierLignes(string source, string cible, string table, string filtre, string? tableCible = null)
    {
        tableCible = LiensDuJeu.CibleDe(tableCible ?? table);
        static async Task<HashSet<string>> Colonnes(string cn, string table)
            => [.. (await Lignes(cn, $"SELECT name FROM sys.columns WHERE is_computed = 0 AND object_id = OBJECT_ID('{table}')")).Select(l => (string)l["name"]!)];
        var (lues, recues) = (await Colonnes(source, table), await Colonnes(cible, tableCible));
        var communes = lues.Intersect(recues, StringComparer.OrdinalIgnoreCase).ToList();
        if (communes.Count == 0) throw new InvalidOperationException($"{table} ({source.Split(';').FirstOrDefault(s => s.StartsWith("Initial", StringComparison.Ordinal))}) n'a aucune colonne commune avec {tableCible} ({lues.Count} et {recues.Count} colonnes)");
        await using var cnSource = new SqlConnection(source);
        await cnSource.OpenAsync();
        // SqlBulkCopy ne range pas un « money » de RIG_DEV dans la colonne decimal du modele neuf : converti a la lecture, sans perte (4 decimales).
        var monnaies = (await Lignes(source, $"SELECT name FROM sys.columns WHERE TYPE_NAME(system_type_id) IN ('money', 'smallmoney') AND object_id = OBJECT_ID('{table}')")).Select(l => (string)l["name"]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Ni un identifiant unique dans une colonne de texte : ecrit comme l'import l'ecrit, en minuscules.
        async Task<HashSet<string>> Uniques(string cn, string t) => (await Lignes(cn, $"SELECT name FROM sys.columns WHERE TYPE_NAME(system_type_id) = 'uniqueidentifier' AND object_id = OBJECT_ID('{t}')")).Select(l => (string)l["name"]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var uniques = (await Uniques(source, table)).Except(await Uniques(cible, tableCible), StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand($"SELECT {string.Join(", ", communes.Select(c => uniques.Contains(c) ? $"LOWER(CONVERT(nvarchar(36), [{c}])) AS [{c}]" : monnaies.Contains(c) ? $"CONVERT(decimal(19, 4), [{c}]) AS [{c}]" : $"[{c}]"))} FROM {table} WHERE {filtre}", cnSource) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        await using var cnCible = new SqlConnection(cible);
        await cnCible.OpenAsync();
        using var copie = new SqlBulkCopy(cnCible, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls | (tableCible.StartsWith("jeu.", StringComparison.Ordinal) ? SqlBulkCopyOptions.FireTriggers : 0), null) { DestinationTableName = tableCible, BulkCopyTimeout = 300 };
        foreach (var c in communes) copie.ColumnMappings.Add(c, c);
        await copie.WriteToServerAsync(r);
    }
}
