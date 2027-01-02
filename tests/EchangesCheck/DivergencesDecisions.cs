using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;

// LES DÉCISIONS DU GREFFE SUR LES SIGNALEMENTS DU PORTAIL (PROC_SIGNALEMENT, lot 32 du plan-9ec7f16d, DecisionsSignalementV2.cs) : « EchangesCheck --decisions », avec RIGV3_FORMALITES_REFERENCE=RIG_DEV.
// Chaque signalement que RIG v2 a accepté ou refusé est remis dans l'état où l'agent l'a trouvé (son dossier ce jour-là, sa divergence reçue, sa demande qualifiée), puis décidé par le geste de l'écran avec ce que
// l'agent a saisi : motif, commentaire, erreur matérielle, bénéficiaire rattaché. Sont comparés la divergence, le point contesté, la demande, la session au rapport et la lettre à la société.
// Les refus de l'écran et leurs jumeaux : tests/EcransGeneresBaseCheck/Jeux/PROC_DBEN_ALERT.gestes.
internal static partial class BancDemat
{
    private static readonly string[] ColonnesLettre = ["CODE_MAQUETTE", "CODE_PROCESSUS", "LIBELLE_DOCUMENT", "TYPE_GENERATION", "PARAMETRE_GENERATION", "MODE_ENVOI", "LOT", "CODE_ENTITE_SOURCE", "VALEUR_ID_SOURCE", "LIBELLE_SOURCE",
        "TYPE_DESTINATAIRE", "DESIGNATION_DESTINATAIRE", "BLOC_ADRESSE_DESTINATAIRE", "MEDIA", "TYPE_PAPIER", "IMPRESSION", "RECTO_VERSO", "AGRAFAGE", "NOMBRE_EXEMPLAIRE", "GROUPAGE_AUTOMATIQUE"];

    public static async Task DecisionsAsync(string racine, Action<bool, string> exiger)
    {
        if (!await ChoisirSourceAsync()) { Console.WriteLine("Décisions réelles : non jouées, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }
        await using var greffe = await BaseJetable.CreerAsync("Decisions");
        var cn = greffe.Connexion;
        await Migrateur.AppliquerAsync(cn, Path.Combine(racine, "Base", "migrations"));
        await StructureV2Async(cn, [.. TablesInscriptions, "DIVERGENCE_DEMAT", "DEMANDE_EDITION", "PARAMETRE_EDITION", "GED_RIG", "AFFAIRE", "ARRIVEE", "LIGNE_RAPP_GENE"]);
        await Jouer(cn, string.Concat(new[] { "rcs.Action", "rcs.Dossier", "rcs.Adresse", "rcs.Identite", "rcs.DossierMorale", "rcs.DossierPhysique", "rcs.EvenementRegistre", "rcs.InscriptionRegistre", "rcs.Depot", "rcs.ActeDepose", "rcs.BeneficiaireEffectif",
            "rcs.Divergence", "rcs.DivergenceDetail", "rcs.Etablissement", "rcs.Activite", "ref.InformationGreffe" }.Select(t => $"ALTER TABLE {t} NOCHECK CONSTRAINT ALL;")));
        await Jouer(cn, $"INSERT INTO ref.InformationGreffe (CodeGreffe, CodeGreffePourAdresse) VALUES ('{Greffe}', '{Greffe}'); DELETE FROM rcs.TypeDivergence; DELETE FROM rcs.MotifDivergence; DELETE FROM soc.Reglage WHERE Code = 'DBEN_ENVOI_LETTRE_REGUL_LRAR';");
        await VerserAsync(cn, "rcs.TypeDivergence", "SELECT DIVREF_CODE_REFERENCE Code, DIVREF_LIBELLE Libelle, DIVREF_SYNONYME LibelleAbrege, DIVREF_NUM_ORDRE Ordre, DIVREF_ID_INFOGREFFE CodeInfogreffe FROM dbo.DIVERGENCE_REFERENCE");
        await VerserAsync(cn, "rcs.MotifDivergence", "SELECT RTRIM(DIVTM_VALEUR) Code, DIVTM_LIBELLE_ECRAN Libelle, DIVTM_CODE_INFOGREFFE CodeInfogreffe, CASE WHEN DIVTM_TYPE_MOTIF = 'Accepte' THEN 1 ELSE 0 END EstAccepte FROM dbo.DIVERGENCE_TYPE_MOTIF");
        await VerserAsync(cn, "soc.Reglage", "SELECT PARAM_CODE Code, PARAM_LIBELLE Libelle, PARAM_VALEUR Valeur FROM dbo.PARAMETRAGE WHERE PARAM_CODE = 'DBEN_ENVOI_LETTRE_REGUL_LRAR'");
        await CopierLignes(RigDev, cn, "dbo.PARAMETRE_EDITION", "PRMED_CODE IN ('LOT2_REGUL_BE_47_1', 'LOT2_REL_DIVBE_47', 'JLRAR')", "v2.PARAMETRE_EDITION");
        await Jouer(cn, "DELETE FROM ref.TypeVoie");
        await VerserAsync(cn, "ref.TypeVoie", "SELECT RTRIM(R_TYPEVOIE_VALEUR) Code, R_TYPEVOIE_LIBELLE_ECRAN Libelle FROM dbo.TYPE_VOIE");
        await using var baseGreffe = new SqlConnection(cn);
        await baseGreffe.OpenAsync();

        var decisions = await Lignes(RigDev, """
            SELECT v.*, m.DIVDMT_NUM_DIV numero, t.DIVDET_ID_DIVDET detail, t.DIVDET_ID_BENEF benef, t.DIVDET_IDENTIFICATION_BENEF signale, r.DIVREF_CODE_REFERENCE nature, q.DMND_NOM nom, q.DMND_ETAT_DEMANDE etat, q.DMND_DATE_VALIDATION validee, q.DMND_NUM_DEMANDE demande,
                x.DIVTM_LIBELLE_ECRAN motif
            FROM dbo.DIVERGENCE v JOIN dbo.DIVERGENCE_DEMAT m ON m.DIVDMT_ID_DIVER = v.DIVER_ID_DIVER JOIN dbo.DIVERGENCE_DETAIL t ON t.DIVDET_ID_DIVER = v.DIVER_ID_DIVER JOIN dbo.DIVERGENCE_REFERENCE r ON r.DIVREF_ID_DIVREF = t.DIVDET_ID_DIVREF
            JOIN dbo.DEMANDE q ON q.DMND_ID_DMND = v.DIVER_ID_DMND LEFT JOIN dbo.DIVERGENCE_TYPE_MOTIF x ON x.DIVTM_VALEUR = v.DIVER_CODE_MOTIF
            WHERE v.DIVER_ETAT_AVANCEMENT IN ('Accepte', 'Refuse') AND NOT EXISTS (SELECT 1 FROM dbo.DIVERGENCE_LIGNE_RAPPORT l WHERE l.DIVLRA_ID_DIVER = v.DIVER_ID_DIVER AND l.DIVLRA_CODE = 6) ORDER BY v.DIVER_ID_DIVER
            """);
        var bilan = new Dictionary<string, (int Egales, int Total)> { ["Accepte"] = default, ["Refuse"] = default };
        var (lettres, rattaches) = (0, 0);
        foreach (var d in decisions)
        {
            var (id, dossier, demande, le, issue) = ((int)d["DIVER_ID_DIVER"]!, (int)d["DIVER_ID_DSRCS"]!, (int)d["DIVER_ID_DMND"]!, (DateTime)d["validee"]!, (string)d["DIVER_ETAT_AVANCEMENT"]!);
            await ChargerDivergenceAsync(cn, dossier, id, le, "");
            await Jouer(cn, "DELETE FROM v2.DEMANDE_EDITION; DELETE FROM jeu.DemandePassageV2; DELETE FROM rec.FileMessageBatch;");
            await CopierLignes(RigDev, cn, "dbo.DEMANDE", $"DMND_ID_DMND = {demande}", "jeu.DemandeV2");
            await CopierLignes(RigDev, cn, "dbo.DIVERGENCE_DEMAT", $"DIVDMT_ID_DIVER = {id}", "jeu.DivergenceRecueV2");
            await Jouer(cn, "UPDATE jeu.DemandeV2 SET DMND_ETAT_DEMANDE = 'Q', DMND_DATE_VALIDATION = NULL, DMND_EN_COURS = 0");
            await VerserAsync(cn, "rcs.Divergence", $"SELECT DIVER_ID_DIVER Id, DIVER_ID_DSRCS IdDossier, DIVER_ID_ACTRC IdAction, DIVER_ID_DMND IdDemande, DIVER_DEMANDEUR Demandeur, DIVER_DEMANDEUR_SIREN SirenDemandeur, -1 Statut, 'Enregistre' EtatAvancement, 'Signalement' Origine, DIVER_DATE_CREATION CreeLe FROM dbo.DIVERGENCE WHERE DIVER_ID_DIVER = {id}");
            var trouve = ((string)d["signale"]!).Contains("IsTrouve=1");
            await VerserAsync(cn, "rcs.DivergenceDetail", $"SELECT DIVDET_ID_DIVDET Id, DIVDET_ID_DIVER IdDivergence, {(trouve ? "DIVDET_ID_BENEF" : "CONVERT(int, NULL)")} IdBeneficiaireEffectif, '{d["nature"]}' TypeDivergence, DIVDET_IDENTIFICATION_BENEF NomSignale FROM dbo.DIVERGENCE_DETAIL WHERE DIVDET_ID_DIVDET = {d["detail"]}");
            await VerserAsync(cn, "rcs.DivergenceRapport", $"SELECT DIVLRA_ID_DIVLRA Id, DIVLRA_ID_DIVDET IdDivergenceDetail, RTRIM(DIVLRA_TYPE) TypeRapport, DIVLRA_CODE CodeRapport, DIVLRA_DESCRIPTION Description FROM dbo.DIVERGENCE_LIGNE_RAPPORT WHERE DIVLRA_ID_DIVER = {id}");

            var valeurs = new Dictionary<string, string> { [EcrivainDivergencesBen.ChampCommentaire] = (d["DIVER_COMMENTAIRES_MOTIF"] as string ?? "").Trim() };
            var ecarts = new List<string>();
            if (!trouve && d["benef"] is int benef)
            {
                rattaches++;
                // Un bénéficiaire n'a pas de date de création : celui que l'agent a rattaché ce jour-là y était.
                if (Convert.ToInt32(await Scalaire(cn, $"SELECT COUNT(*) FROM rcs.BeneficiaireEffectif WHERE Id = {benef}")) == 0)
                {
                    await VerserAsync(cn, "rcs.Identite", $"SELECT -BENEF_ID_BENEF Id, -BENEF_ID_BENEF IdPersonne, BENEF_PATRONYME Patronyme, BENEF_NOM_USAGE NomUsage, BENEF_PRENOM_ETAT_CIVIL Prenoms FROM dbo.BENEFICIAIRE_EFFECTIF WHERE BENEF_ID_BENEF = {benef}");
                    await VerserAsync(cn, "rcs.BeneficiaireEffectif", $"SELECT BENEF_ID_BENEF Id, BENEF_ID_DSRCS IdDossier, -BENEF_ID_BENEF IdIdentite, 0 EstSupprime FROM dbo.BENEFICIAIRE_EFFECTIF WHERE BENEF_ID_BENEF = {benef}");
                }
                await Jouer(cn, $"UPDATE rcs.BeneficiaireEffectif SET EstSupprime = 0 WHERE Id = {benef}");
                await using var lire = new SqlConnection(cn);
                await lire.OpenAsync();
                var choix = (await RigV3.Serveur.Socle.Echanges.DivergencesBeneficiaires.PresentsAsync(lire, null, [dossier], default)).FirstOrDefault(b => b.Id == benef);
                if (choix.Libelle is null) ecarts.Add("le bénéficiaire rattaché n'est plus au dossier"); else valeurs[GesteEcran.Cle(DecisionsSignalementV2.ChampBeneficiaire, id.ToString(CultureInfo.InvariantCulture))] = choix.Libelle;
            }
            if (issue == "Refuse") valeurs[DecisionsSignalementV2.ChampMotifRefus] = (string)d["motif"]!;
            else
            {
                if (d["DIVER_ERREUR_MATERIEL"] is true) valeurs[DecisionsSignalementV2.ChampErreurMaterielle] = "oui";
                if (Convert.ToInt32(d["DIVER_STATUS"]) == 2)
                    valeurs[EcrivainDivergencesBen.ChampMotif] = EcrivainDivergencesBen.Motifs.First(m => m.Value == (d["DIVER_CODE_MOTIF"] as string ?? "").Trim()).Key;
            }
            await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync())
            {
                var g = new GesteEnCours(baseGreffe, tx, new GesteEcran(TypeGeste.Agir, [id.ToString(CultureInfo.InvariantCulture)], valeurs) { Nom = issue == "Accepte" ? DecisionsSignalementV2.Accepter : DecisionsSignalementV2.Refuser },
                    new Appelant(1, "banc", "banc", false, false, false), le, new DistributeurNumeros());
                var rendu = await new EcrivainDivergencesBen().JouerAsync(g, default);
                if (rendu is IssueGeste.Fait) await tx.CommitAsync();
                else { ecarts.Add("refusé : " + string.Join(" ", ((IssueGeste.Refus)rendu).Erreurs.Select(e => e.Message).DefaultIfEmpty(((IssueGeste.Refus)rendu).Motif))); await tx.RollbackAsync(); }
            }
            if (ecarts.Count == 0)
            {
                void Comparer(string quoi, object? v2, object? v3)
                {
                    static string S(object? x) => (x is bool b ? b ? "1" : "0" : Convert.ToString(x, CultureInfo.InvariantCulture) ?? "").Trim();
                    if (S(v2) != Ansi(S(v3))) ecarts.Add($"{quoi} : {PremierEcart(S(v2), S(v3))}");
                }
                var v3 = (await Lignes(cn, $"SELECT v.*, t.IdBeneficiaireEffectif b, q.DMND_NOM, q.DMND_ETAT_DEMANDE, q.DMND_DATE_VALIDATION FROM rcs.Divergence v JOIN rcs.DivergenceDetail t ON t.IdDivergence = v.Id JOIN jeu.DemandeV2 q ON q.DMND_ID_DMND = v.IdDemande WHERE v.Id = {id}")).Single();
                // « Traité » (1) : la société a répondu ensuite. L'envoi au portail (EtatTraitement, DateTraitement) est un autre passage (--portail).
                Comparer("statut", Convert.ToInt32(d["DIVER_STATUS"]) == 1 ? 0 : d["DIVER_STATUS"], v3["Statut"]);
                foreach (var (quoi, colonne, attendu) in new[] { ("avancement", "EtatAvancement", d["DIVER_ETAT_AVANCEMENT"]), ("motif", "MotifDivergence", d["DIVER_CODE_MOTIF"]), ("commentaire", "CommentaireMotif", d["DIVER_COMMENTAIRES_MOTIF"]), ("erreur matérielle", "EstErreurMaterielle", d["DIVER_ERREUR_MATERIEL"]),
                    ("sans courrier", "EstSansCourrier", d["DIVER_SANS_COURRIER_REGUL"]), ("bénéficiaire", "b", d["benef"]), ("état de la demande", "DMND_ETAT_DEMANDE", d["etat"]), ("nom de la demande", "DMND_NOM", d["nom"]) }) Comparer(quoi, attendu, v3[colonne]);
                if (v3["EtatTraitement"] as string != "AEnvoyer" || v3["DateTraitement"] is not null || (v3["DMND_DATE_VALIDATION"] as DateTime?)?.Date != le.Date) ecarts.Add("la décision n'est pas prête à partir, ou la demande n'est pas datée");
                var session = await Scalaire(RigDev, $"SELECT TOP (1) RTRIM(LRPGN_ETAT_DEMANDE_SORTIE) FROM dbo.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = {demande} ORDER BY LRPGN_ID_LRPGN DESC");
                // Jusqu'au 28/11/2025, RIG v2 fermait à « V » la session d'un refus (31 sur 31) ; depuis (FT 18257, ETP_REFUSER.cs), à « O » (40 sur 40).
                if (issue == "Refuse" && le < new DateTime(2025, 12, 1) && session as string == "V") session = "O";
                Comparer("session au rapport", session, await Scalaire(cn, "SELECT TOP (1) LRPGN_ETAT_DEMANDE_SORTIE FROM jeu.DemandePassageV2 ORDER BY LRPGN_ID_LRPGN DESC"));
                // Une lettre éditée un autre jour est une réédition, faite d'un autre écran.
                var colonnes = string.Join(", ", ColonnesLettre.Select(c => "DMNED_" + c));
                var (avant, apres) = (await Lignes(RigDev, $"SELECT {colonnes} FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = {demande} AND DMNED_DATE_CREATION < '{le.Date.AddDays(1):yyyyMMdd}' ORDER BY DMNED_ID_DMNED"), await Lignes(cn, $"SELECT {colonnes} FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = {demande} ORDER BY DMNED_ID_DMNED"));
                if (avant.Count != apres.Count) ecarts.Add($"lettres : {avant.Count} → {apres.Count}");
                else foreach (var (a, b) in avant.Zip(apres)) foreach (var c in ColonnesLettre) Comparer("lettre " + c, a["DMNED_" + c], b["DMNED_" + c]);
                lettres += avant.Count;
                if (issue == "Accepte" && Convert.ToInt32(await Scalaire(cn, "SELECT COUNT(*) FROM rec.FileMessageBatch WHERE Parametres LIKE '%travail=KBIS%'")) != 1) ecarts.Add("le Kbis XML n'est pas redemandé");
            }
            var (e, t) = bilan[issue];
            bilan[issue] = (e + (ecarts.Count == 0 ? 1 : 0), t + 1);
            if (ecarts.Count > 0) Console.WriteLine($"  écart {issue} {id} du {le:dd/MM/yyyy} : {string.Join(" ; ", ecarts)}");
        }
        foreach (var (issue, (egales, total)) in bilan)
            exiger(total > 0 && egales >= 0.9 * total, $"signalements {(issue == "Accepte" ? "acceptés" : "refusés")} par un agent dans RIG v2, décidés par la V3 : {egales}/{total} identiques (divergence, demande, session, lettre)");
        Console.WriteLine($"  dont {rattaches} rattachés à un bénéficiaire par l'agent, et {lettres} lettres comparées");
    }
}
