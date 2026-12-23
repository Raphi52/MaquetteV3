using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Demandes;

/// <summary>Ce qu'un geste sur une demande a donne : refuse (rien d'ecrit, la transaction est annulee) ou ecrit, avec sa ligne au journal.</summary>
internal sealed record IssueDemande(bool Fait, string Message, DemandeLue? Demande = null, object? Avant = null, object? Apres = null)
{
    public string? Avertissement { get; init; }
    public RepriseDemande? Reprise { get; init; }

    public static IssueDemande Refus(string motif) => new(false, motif);
}

/// <summary>
/// LES GESTES DU TRAITEMENT D'UNE DEMANDE (TRA-001 corriger, TRA-021 interrompre et reprendre), joues dans la transaction que la route
/// ouvre (ModuleDemandes.JouerAsync) : un refus annule tout, un geste ecrit va au journal des gestes (famille « demande ») dans la meme
/// transaction. Chaque controle cite sa source V2 et garde son message ; ce que la V3 ne reprend pas est dit dans
/// docs/reconstruction/transverse-demandes.md.
///
/// CE QUE RIG v2 ECRIT AVEC LA DEMANDE, ecrit aussi ici :
///   - DMND_DATE_MODIFICATION, que son declencheur T_DEMANDE_VALIDATION (DEMANDE.sql) pose a chaque enregistrement qui ecrit l'etat, et
///     DMND_DATE_VALIDATION a la premiere validation (etat V) : la base V3 n'a pas ce declencheur (sys.triggers vide sur v2.DEMANDE de la
///     copie de dev, 18/12/2026) ;
///   - la LIGNE DU RAPPORT GENERAL (LIGNE_RAPP_GENE) : ouverte a la reprise (LigneRappGene.CreateLigneRappGene), close a l'interruption
///     (LigneRappGene.Cloturer : heure de fin, etat de sortie « I ») ; une correction en ajoute une, close, a l'etat de la demande (M_DMD,
///     ULT 4AJT a 5ID_UTLST) ; numero = le plus grand de la demande + 1 (RIG_DEV, demande 7063746 : lignes 1 a 6, une par session) ;
///   - le VERROU DE L'AFFAIRE (AFFRE_ID_UTLST_EN_COURS : Affaire.VerrouillageAffaire / DeverrouillageAffaire, Facture\Affaire.cs:230-282).
/// Le poste de la ligne du rapport (« machine/session » de RIG v2) : « poste/compte Windows » de l'agent (Appelant.AuteurV2).
/// </summary>
internal static class GestesDemande
{
    /// <summary>Le nom de l'ecran au journal des gestes.</summary>
    internal const string Ecran = "Demandes";

    // ------------------------------------------------------------------ TRA-001 : corriger les informations d'une demande

    /// <summary>
    /// « Modifier une demande » (MDEMANDE, operation M_DMD) : le nom, le libelle, le libelle ecran, le dossier affecte, le numero de liaison,
    /// le traitement et l'etat. Controles, dans l'ordre :
    ///   1. la demande existe ;
    ///   2. elle n'a pas change depuis que l'agent l'a ouverte (ULT_CTRMDMODIF.cs : « a ete ouverte ou modifiee ... apres le lancement ») ;
    ///   3. les longueurs des colonnes de RIG v2 (ADPUL_TAILLE_MAXI de M_DMD : 255, 70, 35, 14, 14) ;
    ///   4. l'etat choisi est permis depuis l'etat actuel (ULT_CTRETADMD.cls, cas « M ») ;
    ///   5. le traitement ne change que pour une demande arrivee ou qualifiee, et vers un traitement connu (soc.Fonction).
    /// Une demande « en cours » se corrige, avec un avertissement (ULT_CTRMDMODIF : « on ne bloque pas dessus »).
    /// « Modifier » enregistre aussi l'agent de la demande, la date d'arrivee au registre et les evenements attendus (EvenementsAttendusV2) ; ce que le traitement et
    /// le dossier choisis changent avec eux -- libelles, etat d'une demande arrivee, nom -- suit comme dans RIG v2 (CorrectionDemandeV2).
    ///
    /// « CORRIGER » (XDEMANDE, operation X_DMND : <see cref="CorrectionDemande.Correction"/>) joue les memes controles, avec ses propres etats
    /// (CorrectionDemandeV2.EtatsPermis) et ses champs en plus ; une demande qui en a d'autres liees ne se supprime pas ; quand la demande quitte
    /// « en attente », « interrompue » ou « réclamation », ou qu'elle est inhibee, sa saisie gardee est effacee (ULT_9VAL_DMND.cls : ses etapes).
    /// Les deux laissent leur propre demande, validee, nommee du numero de la demande corrigee (CorrectionDemandeV2, LA TRACE).
    /// </summary>
    internal static async Task<IssueDemande> CorrigerAsync(GesteEnCours geste, CorrectionDemande c, CancellationToken ct)
    {
        var (cn, tx, agent, maintenant, x) = (geste.Base, geste.Transaction, geste.Agent, geste.Maintenant, c.Correction);
        var numero = c.Numero?.Trim() ?? "";
        if (numero.Length == 0) return IssueDemande.Refus("Aucune demande choisie : rien n'est modifié.");
        if (await LectureDemande.LireAsync(cn, tx, numero, verrou: true, ct) is not { } d)
            return IssueDemande.Refus($"Demande introuvable dans la base du greffe ({numero}).");
        if (!string.Equals(c.Empreinte, d.Empreinte, StringComparison.Ordinal))
            return IssueDemande.Refus($"La demande {d.Numero} a été ouverte ou modifiée" +
                (d.Modification is { } m ? $" le {m:dd/MM/yyyy à HH:mm:ss}" : "") +
                " depuis que vous l'avez ouverte. Rouvrez-la pour repartir de son état actuel : rien n'est modifié.");

        var nom = Valeur(c.Nom, d.Nom);
        var libelle = Valeur(c.Libelle, d.Libelle);
        var libelleEcran = Valeur(c.LibelleEcran, d.LibelleEcran);
        var dossier = Valeur(c.Dossier, d.Dossier);
        var liaison = c.Liaison is null ? d.Liaison : await CorrectionDemandeV2.LiaisonAsync(geste, c.Liaison.Trim(), ct);
        foreach (var (texte, libelleChamp, max) in new[]
                 {
                     (nom, "Nom de la demande", 255), (libelle, "Libellé complet", 70), (libelleEcran, "Libellé écran", 35),
                     (dossier, "Numéro du dossier affecté", 14), (liaison, "Numéro de liaison", 14),
                     (x?.LesNumeros ?? "", "Les numéros", 128), (x?.Poste ?? "", "Utilisateur", 255), (x?.RaisonInhibition ?? "", "Raison de l'inhibition", 255),
                 })
            if (texte.Length > max)
                return IssueDemande.Refus($"« {libelleChamp} » : {max} caractères au plus ({texte.Length} saisis). Rien n'est modifié.");

        var etat = Valeur(c.Etat, d.Etat);
        var processus = Valeur(c.Processus, d.Processus);
        if (x is null && processus != d.Processus && LectureDemande.ProcessusModifiable(d.Etat))
            (libelle, libelleEcran, etat) = await CorrectionDemandeV2.SuivreTraitementAsync(geste, d, processus, libelle, libelleEcran, etat, ct);
        var etats = await LectureDemande.EtatsAsync(cn, tx, ct);
        if (etat != d.Etat)
        {
            var permis = await LectureDemande.EtatsPermisAsync(cn, tx, d, x is not null, etats.Keys, ct);
            if (!permis.Contains(etat) || !etats.ContainsKey(etat))
                return IssueDemande.Refus($"Une demande « {d.EtatLibelle} » ne passe pas à l'état « {etats.GetValueOrDefault(etat, etat)} ». " +
                    $"États possibles : {string.Join(", ", permis.Select(v => etats.GetValueOrDefault(v, v)))}. Rien n'est modifié.");
        }
        if (x is not null && etat == "X" && d.Etat != "X" && await CorrectionDemandeV2.MereAsync(cn, tx, d.Id, ct))
            return IssueDemande.Refus("On ne peut mettre en supprimé une demande avec d'autres demandes liées. Utilisez l'état Terminé. Rien n'est modifié.");
        if (processus != d.Processus)
        {
            if (!LectureDemande.ProcessusModifiable(d.Etat))
                return IssueDemande.Refus($"Le traitement d'une demande « {d.EtatLibelle} » ne se change pas : seulement quand elle est arrivée ou " +
                                          "qualifiée. Rien n'est modifié.");
            if (!await FonctionConnueAsync(cn, tx, processus, ct))
                return IssueDemande.Refus($"Traitement inconnu dans ce greffe : « {processus} ». Rien n'est modifié.");
        }

        var idAgent = x is null ? c.Agent ?? d.IdAgent : d.IdAgent;
        if (idAgent != d.IdAgent && !await AgentConnuAsync(cn, tx, idAgent!.Value, ct)) return IssueDemande.Refus("L'agent choisi n'existe plus dans ce greffe. Rien n'est modifié.");
        var arrivee = x is null && c.ArriveeRegistre is { } saisie && saisie.Date != d.ArriveeRegistre?.Date ? saisie.Date : (DateTime?)null;
        if (arrivee > maintenant.Date) return IssueDemande.Refus("La date d'arrivée au registre ne peut pas être dans le futur. Rien n'est modifié.");
        var evenements = d.Evenements;
        if (x is null && c.Evenements is { } attendus)
        {
            var (prets, refusEvenements) = await EvenementsAttendusV2.PreparerAsync(cn, tx, d.Evenements, attendus, ct);
            if (prets is null) return IssueDemande.Refus(refusEvenements!);
            evenements = prets;
        }

        // La saisie gardee ne se reprend que d'une demande en attente, interrompue ou en reclamation (« WIN ») ; ailleurs elle n'est plus inhibee.
        var gardable = etat is "W" or "I" or "N";
        var champs = x is null ? d.Correction with { EnCours = c.EnCours ?? d.Correction.EnCours } : new ChampsCorrection(Valeur(x.LesNumeros, d.Correction.LesNumeros!), Valeur(x.Poste, d.Correction.Poste!),
            x.ArriveeSaisie ?? d.Correction.ArriveeSaisie, x.Edition ?? d.Correction.Edition, x.EnCours ?? d.Correction.EnCours,
            gardable && (x.Inhibee ?? d.Inhibee), Valeur(x.RaisonInhibition, d.Correction.RaisonInhibition!));
        var avant = new { d.Nom, d.Libelle, d.LibelleEcran, d.Dossier, d.Liaison, d.Processus, d.Etat, Champs = d.Correction,
            Agent = d.IdAgent, ArriveeRegistre = d.ArriveeRegistre, Evenements = EvenementsAttendusV2.Texte(d.Evenements) };
        var apres = new { Nom = nom, Libelle = libelle, LibelleEcran = libelleEcran, Dossier = dossier, Liaison = liaison, Processus = processus, Etat = etat, Champs = champs,
            Agent = idAgent, ArriveeRegistre = arrivee ?? d.ArriveeRegistre, Evenements = EvenementsAttendusV2.Texte(evenements) };
        // Sans changement, RIG v2 valide quand meme : sa trace, sa ligne du rapport, sa signature (14 des 24 passages MDEMANDE tires au hasard dans RIG_DEV).
        var inchangee = avant.Equals(apres);

        await using (var cmd = new SqlCommand("""
            UPDATE v2.DEMANDE
            SET DMND_NOM = NULLIF(@nom, ''), DMND_LIBELLE = NULLIF(@libelle, ''), DMND_LIBELLE_ECRAN = NULLIF(@libelleEcran, ''),
                DMND_NUM_INDICATIF = NULLIF(@dossier, ''), DMND_NUM_LIAISON = NULLIF(@liaison, ''), DMND_CODE_PROSS = NULLIF(@processus, ''),
                DMND_ETAT_DEMANDE = @etat, DMND_ID_UTLST = @agent,
                -- T_DEMANDE_VALIDATION ne date que si l'etat change, ou « en cours » d'une demande qualifiee (RIG_DEV : 7030872 modifiee le 28/10 garde son 28/04).
                DMND_DATE_MODIFICATION = CASE WHEN DMND_ETAT_DEMANDE <> @etat OR (DMND_ETAT_DEMANDE = 'Q' AND DMND_EN_COURS <> @enCours) THEN @maintenant
                                              ELSE DMND_DATE_MODIFICATION END,
                DMND_DATE_VALIDATION = CASE WHEN @etat = 'V' AND DMND_DATE_VALIDATION IS NULL THEN @maintenant ELSE DMND_DATE_VALIDATION END,
                DMND_LES_NUMEROS = NULLIF(@lesNumeros, ''), DMND_NOM_UTILISATEUR = @poste, DMND_ARRIVEE_SAISIE = @arrivee, DMND_EDITION = @edition,
                DMND_EN_COURS = @enCours, DMND_INHIBEE = @inhibee, DMND_TEXTE_INHIBITEUR = NULLIF(@raison, '')
            WHERE DMND_ID_DMND = @id
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@lesNumeros", champs.LesNumeros);
            // « Modifier » signe la demande du poste de l'agent (M_DMD, 5NOM_UTIL) ; « Corriger » garde le poste, que l'agent peut changer.
            cmd.Parameters.AddWithValue("@poste", x is null ? CorrectionDemandeV2.Poste(geste, RoutesSocleDemandes.FonctionModifier) : champs.Poste is { Length: > 0 } poste ? poste : DBNull.Value);
            cmd.Parameters.Add(new SqlParameter("@agent", SqlDbType.Int) { Value = (object?)idAgent ?? DBNull.Value });
            cmd.Parameters.AddWithValue("@arrivee", champs.ArriveeSaisie);
            cmd.Parameters.AddWithValue("@edition", champs.Edition);
            cmd.Parameters.AddWithValue("@enCours", champs.EnCours);
            cmd.Parameters.AddWithValue("@inhibee", champs.Inhibee);
            cmd.Parameters.AddWithValue("@raison", champs.RaisonInhibition);
            cmd.Parameters.AddWithValue("@nom", nom);
            cmd.Parameters.AddWithValue("@libelle", libelle);
            cmd.Parameters.AddWithValue("@libelleEcran", libelleEcran);
            cmd.Parameters.AddWithValue("@dossier", dossier);
            cmd.Parameters.AddWithValue("@liaison", liaison);
            cmd.Parameters.AddWithValue("@processus", processus);
            cmd.Parameters.AddWithValue("@etat", etat);
            cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime) { Value = maintenant });
            cmd.Parameters.AddWithValue("@id", d.Id);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        if (processus != d.Processus) await CategorieAsync(cn, tx, d.Id, processus, ct);
        if (dossier != d.Dossier && await CorrectionDemandeV2.RattacherDossierAsync(geste, d, processus, dossier, nomSaisi: x is not null || nom != d.Nom, ct) is { } refusDossier)
            return IssueDemande.Refus(refusDossier);
        if (x is null)
        {
            if (await CorrectionDemandeV2.SuivreActionAsync(geste, d, processus, liaison, arrivee, ct) is { } refusAction) return IssueDemande.Refus(refusAction);
            await EvenementsAttendusV2.EcrireAsync(geste, d.Id, d.Evenements, evenements, ct);
        }
        else
        {
            if (processus != d.Processus) await CorrectionDemandeV2.ProcessusActionAsync(geste, d.Id, d.Processus, processus, ct);
            if (champs.Inhibee is true || (d.Etat is "W" or "I" or "N" && !gardable))
            {
                await using var oubli = new SqlCommand("DELETE FROM tra.Interruption WHERE IdDemande = @id", cn, tx);
                oubli.Parameters.AddWithValue("@id", d.Id);
                await oubli.ExecuteNonQueryAsync(ct);
            }
        }
        // La ligne du rapport de la correction (M_DMD et X_DMND : 4AJT LIGNE_RAPP_GENE, close, a l'etat de la demande en sortie), au numero 1 comme
        // RIG v2 (1NU61, valeur par defaut 1 ; RIG_DEV : 111 demandes sur 111 passees a « Terminée » par MDEMANDE depuis 2025 portent la leur au numero 1).
        var passage = x is null ? RoutesSocleDemandes.FonctionModifier : RoutesSocleDemandes.FonctionCorriger;
        await CorrectionDemandeV2.RapportAsync(geste, d.Id, await IdV2Async(cn, tx, agent, ct), passage, etat, ct);
        var (_, trace, refusTrace) = await CorrectionDemandeV2.TracerAsync(geste, passage, d.Numero, d.Id, ct);
        if (trace is null) return IssueDemande.Refus(refusTrace!);
        return new IssueDemande(true, inchangee ? $"La demande {d.Numero} est enregistrée, sans changement." : $"La demande {d.Numero} est corrigée.", d, avant, apres)
        {
            // ULT_CTRMDMODIF : « La demande X est indiquee en cours par l'utilisateur Y. Verifiez que personne ne la modifie... »
            Avertissement = d.EnCours ? $"La demande {d.Numero} est indiquée en cours{d.EnCoursPar}. Vérifiez que personne ne la modifie." : null,
        };
    }

    /// <summary>Le champ corrige : null = inchange, sinon la saisie sans blancs autour.</summary>
    private static string Valeur(string? saisi, string actuel) => saisi is null ? actuel : saisi.Trim();

    private static async Task<bool> AgentConnuAsync(SqlConnection cn, SqlTransaction tx, int idV2, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM soc.Compte WHERE IdV2 = @u", cn, tx);
        cmd.Parameters.AddWithValue("@u", idV2);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) > 0;
    }

    private static async Task<bool> FonctionConnueAsync(SqlConnection cn, SqlTransaction tx, string code, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM soc.Fonction WHERE Code = @c", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@c", SqlDbType.VarChar, 40) { Value = code });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>
    /// LA CATEGORIE du traitement choisi (M_DMD : la combo « Categorie » et 0CP_CTGR qui en copie le code processus) : le type de demande
    /// rec.TypeDemande de meme Reference, ecrit sous son numero RIG v2 (rec.Correspondance vers CATEGORIE) ; sans correspondance de
    /// CATEGORIE dans la base, son numero V3. Meme regle que CreationV2.NumeroCategorieV2Async (Serveur/Socle/EcransGeneres/CreationV2.cs,
    /// privee la-bas) -- a reunir quand ce fichier, tenu par d'autres lots, sera libre (transverse-demandes.md, « Reste »). Sans type :
    /// DMND_ID_CTGR ne change pas.
    /// </summary>
    private static async Task CategorieAsync(SqlConnection cn, SqlTransaction tx, int idDemande, string processus, CancellationToken ct)
    {
        if (!(await LectureDemande.ColonnesAsync(cn, tx, "rec.TypeDemande", ct)).IsSupersetOf(["Id", "Reference"])) return;
        var correspondance = (await LectureDemande.ColonnesAsync(cn, tx, "rec.Correspondance", ct)).IsSupersetOf(["TableV3", "IdV3", "TableV2", "IdV2", "Le"]);
        await using var cmd = new SqlCommand($"""
            DECLARE @type int = (SELECT TOP (1) Id FROM rec.TypeDemande WHERE Reference = @p ORDER BY Id);
            DECLARE @numero int = @type;
            {(correspondance ? """
                IF EXISTS (SELECT 1 FROM rec.Correspondance WHERE TableV3 = N'rec.TypeDemande' AND TableV2 = N'CATEGORIE')
                    SET @numero = TRY_CONVERT(int, (SELECT TOP (1) IdV2 FROM rec.Correspondance
                                                    WHERE TableV3 = N'rec.TypeDemande' AND IdV3 = CONVERT(nvarchar(40), @type) AND TableV2 = N'CATEGORIE'
                                                    ORDER BY Le DESC));
                """ : "")}
            IF @numero IS NOT NULL UPDATE v2.DEMANDE SET DMND_ID_CTGR = @numero WHERE DMND_ID_DMND = @id;
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@p", SqlDbType.VarChar, 40) { Value = processus });
        cmd.Parameters.AddWithValue("@id", idDemande);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ------------------------------------------------------------------ TRA-021 : interrompre, reprendre

    /// <summary>
    /// INTERROMPRE (le bouton « Interrompre » du moteur : Processus.Interrompre, Processus.moteur.cs:1484-1492) : la saisie est gardee
    /// (InterrompreGenerer -> DMND_INTERROMPU ; ici tra.Interruption, voir TRA-021_interruptions.sql), puis Demande.Cloturer(Interrompue)
    /// (Demande.cs:749-789) : etat I, plus en cours, affaire deverrouillee, ligne du rapport close a « I » ; une demande inhibee ne l'est
    /// plus (VerificationSortieProcessus INTERROMPRE -> deInihibition, :793-821). Refus : une demande qui n'est pas en cours (RIG v2
    /// n'interrompt que la demande ouverte dans le processus), en cours chez un autre agent, ou une saisie illisible.
    /// </summary>
    internal static async Task<IssueDemande> InterrompreAsync(SqlConnection cn, SqlTransaction tx, Appelant agent, DateTime maintenant,
                                                              InterruptionDemande i, CancellationToken ct)
    {
        var numero = i.Numero?.Trim() ?? "";
        if (numero.Length == 0) return IssueDemande.Refus("Aucune demande choisie : rien n'est interrompu.");
        if (await LectureDemande.LireAsync(cn, tx, numero, verrou: true, ct) is not { } d)
            return IssueDemande.Refus($"Demande introuvable dans la base du greffe ({numero}).");
        if (!d.EnCours) return IssueDemande.Refus($"La demande {d.Numero} n'est pas en cours : il n'y a rien à interrompre.");
        var moi = await IdV2Async(cn, tx, agent, ct);
        if (d.IdAgent is { } chez && moi is { } idMoi && chez != idMoi)
            return IssueDemande.Refus($"La demande {d.Numero} est en cours{d.EnCoursPar} : seul cet agent peut l'interrompre.");
        if (i.Etape < 0) return IssueDemande.Refus("L'étape de la saisie est illisible : rien n'est interrompu.");
        var saisie = i.Saisie ?? "";
        if (saisie.Length > 1_048_576) return IssueDemande.Refus("La saisie dépasse 1 Mo : rien n'est interrompu.");
        try { using var _ = JsonDocument.Parse(saisie.Length == 0 ? "{}" : saisie); }
        catch (JsonException) { return IssueDemande.Refus("La saisie à garder n'est pas lisible (JSON) : rien n'est interrompu."); }

        await using (var cmd = new SqlCommand("""
            MERGE tra.Interruption AS t
            USING (SELECT @id AS IdDemande) AS s ON t.IdDemande = s.IdDemande
            WHEN MATCHED THEN UPDATE SET NumeroDemande = @numero, Etape = @etape, Saisie = @saisie, Agent = @agent, InterrompueLe = @maintenant
            WHEN NOT MATCHED THEN INSERT (IdDemande, NumeroDemande, Etape, Saisie, Agent, InterrompueLe)
                                  VALUES (@id, @numero, @etape, @saisie, @agent, @maintenant);
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'I', DMND_EN_COURS = 0, DMND_DATE_MODIFICATION = @maintenant,
                                  DMND_ID_DMND_INHIBITRICE = CASE WHEN DMND_INHIBEE = 1 THEN NULL ELSE DMND_ID_DMND_INHIBITRICE END,
                                  DMND_INHIBEE = 0
            WHERE DMND_ID_DMND = @id;
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@id", d.Id);
            cmd.Parameters.Add(new SqlParameter("@numero", SqlDbType.NVarChar, 11) { Value = d.Numero });
            cmd.Parameters.AddWithValue("@etape", i.Etape);
            cmd.Parameters.Add(new SqlParameter("@saisie", SqlDbType.NVarChar, -1) { Value = saisie.Length == 0 ? "{}" : saisie });
            cmd.Parameters.Add(new SqlParameter("@agent", SqlDbType.NVarChar, 35) { Value = agent.CompteWindows });
            cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime) { Value = maintenant });
            await cmd.ExecuteNonQueryAsync(ct);
        }
        // LigneRappGene.Cloturer : la session ouverte se ferme a « I » ; sans session ouverte (demande mise en cours par RIG v2 avant la
        // recopie, ou sans rapport), une ligne close la dit, comme « Supprimer l'etat en cours » (EcritureDemandes.cs).
        if (await CloreSessionAsync(cn, tx, maintenant, d.Id, "I", ct) == 0)
            await LigneRapportAsync(cn, tx, agent, maintenant, d.Id, ouverte: false, "I", ct);
        await DeverrouillerAffaireAsync(cn, tx, d.IdAffaire, ct);
        return new IssueDemande(true, $"La demande {d.Numero} est interrompue : elle reprendra à l'étape {i.Etape + 1}.", d,
            new { d.Etat, EnCours = true }, new { Etat = "I", EnCours = false, Etape = i.Etape });
    }

    /// <summary>
    /// REPRENDRE (« Traiter », OPE_RESULTATS.cs:380-385 -> FormRigClientAccueil.Accueil.cs:216-249, _ReprendreProcessus), sous le verrou de la
    /// ligne (le SqlLock « DMND{greffe}_{id} » de RIG v2) : une demande arrivee se qualifie d'abord (MDEMANDE) ; une demande deja en cours
    /// est refusee avec le nom de l'agent ; une demande qui n'est pas executable (Demande.IsExecutable : V, T, X, O) aussi ; l'affaire
    /// verrouillee par un autre agent aussi (Affaire.VerrouillageAffaire, son message). Sinon la demande passe en cours au nom de l'agent
    /// (MajUtilisateur, Demande.cs:605-619), une session s'ouvre au rapport general, l'affaire est verrouillee, et la saisie gardee a
    /// l'interruption est rendue -- sauf pour une demande inhibee, reprise sans elle (modeReprise = !DMND_INHIBEE, :238-242). L'etat ne
    /// change pas (une demande interrompue reste « I » jusqu'a sa prochaine sortie).
    /// </summary>
    internal static async Task<IssueDemande> ReprendreAsync(SqlConnection cn, SqlTransaction tx, Appelant agent, DateTime maintenant, string numero,
                                                            CancellationToken ct)
    {
        numero = numero?.Trim() ?? "";
        if (numero.Length == 0) return IssueDemande.Refus("Aucune demande choisie : rien n'est repris.");
        if (await LectureDemande.LireAsync(cn, tx, numero, verrou: true, ct) is not { } d)
            return IssueDemande.Refus($"Demande introuvable dans la base du greffe ({numero}).");
        if (d.Etat == "A")
            return IssueDemande.Refus($"La demande {d.Numero} est arrivée : qualifiez-la d'abord (Modifier la demande).") with
            {
                Reprise = new RepriseDemande(false, $"La demande {d.Numero} est arrivée : qualifiez-la d'abord (Modifier la demande).")
                { AQualifier = true, Dossier = d.Dossier, Processus = d.Processus },
            };
        if (d.EnCours)
            return IssueDemande.Refus($"Vous ne pouvez pas traiter une demande qui est déjà en cours d'exécution{d.EnCoursPar}.");
        if (!LectureDemande.EtatsExecutables.Contains(d.Etat))
            return IssueDemande.Refus("Cette demande ne peut pas être traitée.");
        var moi = await IdV2Async(cn, tx, agent, ct);
        if (d.IdAffaire is { } affaire && await VerrouAutreAsync(cn, tx, affaire, moi, ct) is { } par)
            return IssueDemande.Refus($"Vous ne pouvez pas ouvrir le processus car l'affaire {affaire} est verrouillée par {par}.");

        await using (var cmd = new SqlCommand("""
            UPDATE v2.DEMANDE
            SET DMND_EN_COURS = 1, DMND_ID_UTLST = ISNULL(@moi, DMND_ID_UTLST), DMND_NOM_UTILISATEUR = @poste,
                DMND_DATE_MODIFICATION = CASE WHEN DMND_ETAT_DEMANDE = 'Q' THEN @maintenant ELSE DMND_DATE_MODIFICATION END
            WHERE DMND_ID_DMND = @id;
            """, cn, tx))
        {
            cmd.Parameters.Add(new SqlParameter("@moi", SqlDbType.Int) { Value = (object?)moi ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@poste", SqlDbType.VarChar, 255) { Value = agent.AuteurV2 });
            cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime) { Value = maintenant });
            cmd.Parameters.AddWithValue("@id", d.Id);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await LigneRapportAsync(cn, tx, agent, maintenant, d.Id, ouverte: true, "", ct);
        if (d.IdAffaire is { } aVerrouiller && moi is { } idMoi) await VerrouillerAffaireAsync(cn, tx, aVerrouiller, idMoi, ct);

        int? etape = null;
        string? saisie = null;
        DateTime? interrompueLe = null;
        if (!d.Inhibee)
        {
            await using var cmd = new SqlCommand("SELECT Etape, Saisie, InterrompueLe FROM tra.Interruption WHERE IdDemande = @id", cn, tx);
            cmd.Parameters.AddWithValue("@id", d.Id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                etape = r.GetInt32(0);
                saisie = r.GetString(1);
                interrompueLe = r.GetDateTime(2);
            }
        }
        var message = etape is { } e
            ? $"La demande {d.Numero} est reprise là où elle a été laissée : étape {e + 1}, saisie du {interrompueLe:dd/MM/yyyy à HH:mm}."
            : $"La demande {d.Numero} est en cours à votre nom" + (d.Inhibee ? " (demande inhibée : reprise sans sa saisie)." : ".");
        return new IssueDemande(true, message, d, new { EnCours = false, d.Etat }, new { EnCours = true, d.Etat, Etape = etape })
        {
            Reprise = new RepriseDemande(true, message)
            { Dossier = d.Dossier, Processus = d.Processus, Etape = etape, Saisie = saisie, InterrompueLe = interrompueLe },
        };
    }

    // ------------------------------------------------------------------ rapport general, verrou de l'affaire, agent

    /// <summary>L'identifiant RIG v2 de l'agent (soc.Compte.IdV2 = UTLST_ID_UTLST), null s'il n'en a pas.</summary>
    internal static async Task<int?> IdV2Async(SqlConnection cn, SqlTransaction? tx, Appelant agent, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@c", SqlDbType.VarChar, 35) { Value = agent.CompteWindows });
        return await cmd.ExecuteScalarAsync(ct) is int v ? v : null;
    }

    /// <summary>Une ligne du rapport general : numero suivant, l'agent, le jour, l'heure ; ouverte (ni fin ni etat de sortie) ou close
    /// a <paramref name="etatSortie"/>.</summary>
    internal static async Task LigneRapportAsync(SqlConnection cn, SqlTransaction tx, Appelant agent, DateTime maintenant, int idDemande,
                                                 bool ouverte, string etatSortie, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            DECLARE @num int = (SELECT ISNULL(MAX(LRPGN_NUM_LIGNE), 0) + 1 FROM v2.LIGNE_RAPP_GENE WITH (UPDLOCK, HOLDLOCK) WHERE LRPGN_ID_DMND = @d);
            INSERT INTO v2.LIGNE_RAPP_GENE (LRPGN_ID_DMND, LRPGN_ID_UTLST, LRPGN_DATE_EFFECTIVE, LRPGN_NUM_LIGNE, LRPGN_HEURE_DEBUT_SAISIE,
                                            LRPGN_HEURE_FIN, LRPGN_ETAT_DEMANDE_SORTIE, LRPGN_SERVEUR_APPLI)
            VALUES (@d, (SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @compte), @jour, @num, @maintenant, @fin, @sortie, @poste);
            """, cn, tx);
        cmd.Parameters.AddWithValue("@d", idDemande);
        cmd.Parameters.Add(new SqlParameter("@compte", SqlDbType.VarChar, 35) { Value = agent.CompteWindows });
        cmd.Parameters.Add(new SqlParameter("@jour", SqlDbType.DateTime) { Value = maintenant.Date });
        cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime) { Value = maintenant });
        cmd.Parameters.Add(new SqlParameter("@fin", SqlDbType.DateTime) { Value = ouverte ? DBNull.Value : maintenant });
        cmd.Parameters.Add(new SqlParameter("@sortie", SqlDbType.VarChar, 1) { Value = ouverte ? "" : etatSortie });
        cmd.Parameters.Add(new SqlParameter("@poste", SqlDbType.VarChar, 255) { Value = agent.AuteurV2 });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Close les sessions ouvertes de la demande a <paramref name="etatSortie"/> (LigneRappGene.Cloturer) ; rend leur nombre.</summary>
    private static async Task<int> CloreSessionAsync(SqlConnection cn, SqlTransaction tx, DateTime maintenant, int idDemande, string etatSortie,
                                                     CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            UPDATE v2.LIGNE_RAPP_GENE SET LRPGN_HEURE_FIN = @maintenant, LRPGN_ETAT_DEMANDE_SORTIE = @sortie
            WHERE LRPGN_ID_DMND = @d AND LRPGN_HEURE_FIN IS NULL
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@maintenant", SqlDbType.DateTime) { Value = maintenant });
        cmd.Parameters.Add(new SqlParameter("@sortie", SqlDbType.VarChar, 1) { Value = etatSortie });
        cmd.Parameters.AddWithValue("@d", idDemande);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Le compte de l'agent qui verrouille l'affaire, s'il n'est pas <paramref name="moi"/> ; null si elle est libre ou a moi.</summary>
    internal static async Task<string?> VerrouAutreAsync(SqlConnection cn, SqlTransaction tx, int idAffaire, int? moi, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT a.AFFRE_ID_UTLST_EN_COURS, (SELECT TOP (1) c.CompteWindows FROM soc.Compte AS c WHERE c.IdV2 = a.AFFRE_ID_UTLST_EN_COURS ORDER BY c.Id)
            FROM v2.AFFAIRE AS a WITH (UPDLOCK, ROWLOCK) WHERE a.AFFRE_ID_AFFRE = @a
            """, cn, tx);
        cmd.Parameters.AddWithValue("@a", idAffaire);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return null;
        var par = r.GetInt32(0);
        if (moi == par) return null;
        return r.IsDBNull(1) ? $"l'utilisateur {par}" : r.GetString(1);
    }

    internal static async Task VerrouillerAffaireAsync(SqlConnection cn, SqlTransaction tx, int idAffaire, int idAgent, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("UPDATE v2.AFFAIRE SET AFFRE_ID_UTLST_EN_COURS = @u WHERE AFFRE_ID_AFFRE = @a", cn, tx);
        cmd.Parameters.AddWithValue("@u", idAgent);
        cmd.Parameters.AddWithValue("@a", idAffaire);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    internal static async Task DeverrouillerAffaireAsync(SqlConnection cn, SqlTransaction tx, int? idAffaire, CancellationToken ct)
    {
        if (idAffaire is not { } a) return;
        await using var cmd = new SqlCommand(
            "UPDATE v2.AFFAIRE SET AFFRE_ID_UTLST_EN_COURS = NULL WHERE AFFRE_ID_AFFRE = @a AND AFFRE_ID_UTLST_EN_COURS IS NOT NULL", cn, tx);
        cmd.Parameters.AddWithValue("@a", a);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
