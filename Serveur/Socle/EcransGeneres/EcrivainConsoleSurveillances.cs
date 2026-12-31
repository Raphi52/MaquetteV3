using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Console des surveillances » (PROC_SURV) : « Relances », « Injonctions » et « Radiations d'office » sur les surveillances cochees. La
/// liste : LecteurConsoleSurveillances.cs. Mode d'emploi : EcrivainEcran.cs. Lot 14 du plan-0b5d53ce (04/12/2026, conv-2360).
///
/// SOURCE (ancien RIG) : RIG\DLL\Processus\SURVEILLANCES\PROC_SURV. La console n'ecrit rien elle-meme : ses boutons ouvrent le moteur de la
/// surveillance cochee, avec son type et son groupe en parametre -- « Relances » RSURV, « Injonctions » ISURV, « Radiations d'office »
/// MOFSURV (SurveillancesDataGridView.cs:300-361, _ExecuteProcessus ; OPE_GROUPE_SURVEILLANCE.cs:75-103 pour les types coches d'un
/// groupe, PARAM_TYPE_SURVEILLANCES_CHECKED). Le moteur cherche les dossiers de la surveillance et les traite. La V3 JOUE ce traitement,
/// dans la transaction du geste, par l'ecrivain de l'ecran qui porte le moteur pour cette surveillance, sur les dossiers que sa recherche
/// propose -- les memes requetes, ecrites une fois dans leur lecteur :
///   - « Relances », SDCA : EcrivainRelancesComptesAnnuels (PROC_DCA_RELANCE) -- les dossiers de la relance 1
///     (LecteurRelancesComptesAnnuels.ExerciceRelance1Sql, criteres par defaut) et les diligences dont la relance suivante est due
///     (RelanceDueSql) ; SDBE : EcrivainRelancesBeneficiaires (PROC_DBE_RELANCE) -- les dossiers de la relance 1
///     (LecteurRelancesBeneficiaires.DossierARelancerSql) ;
///   - « Injonctions », SDCA : EcrivainInjonctionsComptesAnnuels (PROC_DCA_INJ) -- les dossiers dont un exercice est a enjoindre
///     (LecteurInjonctionsComptesAnnuels.ExerciceAEnjoindreSql) ; SDBE : EcrivainInjonctionsBeneficiaires (PROC_DBE_INJ) -- les
///     diligences dont la relance est restee sans effet (LecteurInjonctionsBeneficiaires.RelanceSansEffet). Les saisies de l'etape
///     « Cabinet et decision » (InjonctionsIsurv.cs) sont les Parametres de l'ecran, passees telles quelles ;
/// au plus NbRelancesMaxARechercher dossiers par surveillance (le parametre du groupe, NATURE_DILIGENCE_GROUPE_PARAM, 500 dans RIG_DEV ;
/// 500 sans lui), dans l'ordre de leur ecran. Ce que chaque ecrivain ecrit (diligences, relances, demandes, courriers, ordonnances,
/// factures...) et ses controles (1 500 relances au plus...) sont les siens ; son refus refuse le geste entier, rien n'est ecrit, sa
/// ligne passe en rouge avec son motif.
/// CONTROLES, sur chaque ligne cochee, avant toute ecriture (la ligne en rouge, IssueGeste.Ligne) :
///   1. une surveillance de la console (LecteurConsoleSurveillances.SurveillancesSql) ;
///   2. « Relances » : pas une surveillance sans relance (le bouton colButtonRelance est en lecture seule, SurveillancesDataGridView.cs
///      _AddSurveillance via OPE_SURVEILLANCES.cs:170-178) ; « Injonctions » : une gestion a injonction (seule INJ montre le bouton,
///      OPE_SURVEILLANCES.cs:44-52) ; « Radiations d'office » : une gestion relance et radiation (RELROF, :53-60), pas sans radiation ;
///   3. la surveillance a son ecran dans RIG v3 pour ce geste (ci-dessus), ou sa relance est celle du moteur generique (ci-dessous) -- sinon
///      la ligne le dit.
/// « RELANCES » DES AUTRES NATURES (lot 43 du plan-0b5d53ce, 10/12/2026, conv-750) : le moteur PROC_RSURV lui-meme
/// (SURVEILLANCES\PROC_RSURV\PROC_RSURV.cs), sur les dossiers de la recherche generique de RIG v2 (RechercheSurveillancesV2 : la requete
/// SqlSelect de la nature, lue dans la base du greffe, et le filtre de NatureDiligence.parametre.cs:870-1242, aux criteres par defaut).
///   CE QUI S'ECRIT : RelancesSurveillancesV2 (le moteur, partage depuis le lot 10 du plan-9ec7f16d avec l'ecran « Relances des surveillances », PROC_RSURV). La console
///   ne traite que les dossiers que RIG v2 coche d'office (ListeSurveillancesV2) ; les autres se choisissent a cet ecran. Au plus 1 500 relances (DoVerifier, :58-64).
/// « RADIATIONS D'OFFICE » (lot 43, 10/12/2026, conv-750) : le moteur PROC_ROFSURV (SURVEILLANCES\PROC_ROFSURV\PROC_ROFSURV\PROC_ROFSURV.cs,
/// code processus MOFSURV : CodeProcessusSurveillance.cs:16-19), sur les dossiers de la recherche generique de RIG v2 (RechercheSurveillancesV2,
/// processus MOFSURV, criteres par defaut).
///   CONTROLES, sur la ligne de la nature, avant toute ecriture : une gestion relance et radiation avec radiation ; ses dossiers ne viennent
///   pas d'Infogreffe ; son code mention et son code evenement d'office (CodeMentionOffice, CodeEvenementOffice) existent et la formalite
///   peut s'ecrire (FormaliteOfficeV2.ControlerAsync) ; pas d'envoi en recommande (TypeRelance « A » : l'imprime LR, _CreerEditionLrar, PROC_ROFSURV.cs:680-698)
///   ni au coffre-fort du procureur (EnvoiCoffreFort, :709), pas encore repris. ROSS (les avis URSSAF 90P) l'est depuis le lot 23 du plan-9ec7f16d.
///   Au plus 1 500 dossiers (DoVerifier, :75-81). Un dossier d'une mention d'office sans etablissement referent est ecarte, avec
///   l'avertissement de RIG v2 (« La radiation du dossier X a échoué (...) », :148-152), et les autres radies (point de sauvegarde par dossier).
///   CE QUI S'ECRIT (Sauvegarder, :82-250 ; GenererLesEditionsRadiation, :699-827), un lot par groupe de natures cochees :
///   - la demande du lot, MOFSURV, « Radiations d'office du groupe <libelle> - n occurence(s) » (:236-237) ; puis par dossier :
///   - rcs.Demande : « Mention d'Office <nature>- <designation> » (MOF, IsTypeInscriptionMof) ou « Radiation d'Office ... » (ROF), indicatif et
///     numeros le numero de gestion, fille du lot (:711-718), parametres « NumRelance=N;NatureDiligence=<nature> » (:172-175), validee ;
///   - LA FORMALITE D'OFFICE (FormaliteOfficeV2.CreerAsync ; ajoutRadiationOffice, :391-474) : la mention CodeMentionOffice ([DATE_EFFET] et
///     [DATE_DISSOLUTION] = aujourd'hui), l'action MOF ou ROF, l'inscription M ou R « AEnvoyer » a l'INPI, l'evenement CodeEvenementOffice
///     a la date du jour, le passage CFE avec emission EDI et l'info CFE (le greffe signataire, le dossier en correspondance) ;
///   - pour une mention d'office, l'etablissement referent ferme ; puis le dossier finalise (radie « 5 », ou dissolution de l'inscrit PM) et
///     son K-bis XML demande a RIG v2 (FormaliteOfficeV2.FinirRadiationAsync ; :455-467, :553-556) ;
///   - LA RELANCE DE RADIATION (DossierRCS.CreerRelanceRadiation, _Dossier\DossierRCS.cs:1887-1921 ; :190-215) : sur la diligence en cours de
///     la nature (SDIVBE47 / SDIVBE47-1 : celle relancee en recommande), creee si aucune (_CreerDiligenceRadiation, :365-375), la relance N+1
///     « ROF », auteur 4, intervenant 1, du jour ; DLGRC_ETAT_RELANCE = 2 x le nombre de relances ; plusieurs en cours : l'avertissement ;
///   - LES EDITIONS (CreerDemandeEdition, :595-679) : la lettre d'envoi (CodeParamEditionMof ou Rof), le bordereau (Bdx) et le K-bis
///     (« Kbis <numero> »), a leur nombre d'exemplaires (0 : pas imprime), dans la file FileImpression, au destinataire du dossier
///     (DestinataireDossierV2, DestinataireRelance « D » : le premier dirigeant) ; la lettre au procureur (LOT2_LETTRE_PROCUREU, NbEditionProcu,
///     « Monsieur le Procureur de la République. Tribunal Judiciaire de <NOM_TGI> », ADRESSE_TGI) si la case « Lettre au procureur » est
///     cochee (le bouton LETTRE_ENVOI de la barre, :742) ; la liste Word des dossiers de chaque nature (EditionListAspose, :828-866).
///   Mesure dans RIG_DEV (resultats.txt Q4, lu par le chef le 09/12/2026) : D2611900087 « Radiation d'Office SDIVBE47- SOCIETE CIVILE
///   IMMOBILIERE DE L ETOILE », ROF, V, fille du lot 7031051 ; action ROF etat 1/2 ; inscription F26/009913 « AEnvoyer » ; evenement ROBE
///   du jour, sans objet de depot ; mention ROBE diffusable, au texte de CODE_MENTION. ECART : cette inscription est de type « M » ; le code
///   actuel de RIG v2 (PR 865 du 11/08/2026, apres cette demande d'avril) ecrit « R » pour une radiation (:412) : la V3 suit le code.
///   PREUVE SUR UNE COPIE JETABLE DE LA COPIE DE DEV DE RIG_DEV (11/12/2026, conv-750 ; la copie du 04/12 ne garde que 200 lignes de
///   NATURE_DILIGENCE_PARAM : les reglages de S123-131 y sont remis de RIG_DEV, resultats.txt Q1 et resultats3.txt Q6) : « Radiations d'office »
///   de S123-131 sur 2023B02680 (VERTEQ, sa dissolution posee en 2021 dans la copie) -- D2634500007 « Radiation d'Office S123-131- VERTEQ »,
///   ROF, V, fille du lot MOFSURV « Radiations d'office du groupe Surveillances Greffe - 1 occurence(s) » ; action ROF 1/2 ; inscription R
///   « AEnvoyer » ; evenement RO43 du jour, sans objet de depot ; mention RO43 diffusable au texte de CODE_MENTION, numero = le chrono ;
///   passage CFE G / 0 / O, emission EDI ; info CFE : signataire le greffe, correspondance « VERTEQ » ; dossier radie « 5 », InpiIoEtat
///   « AEnvoyer » ; relance de radiation 1 « ROF », auteur 4, de la diligence S123-131 creee ; editions Bdx et K-bis -- la forme de
///   D2611900087 et D2608301212 de RIG_DEV (Q4), a l'ecart R/M pres (ci-dessus).
/// « INJONCTIONS » DES AUTRES NATURES (SAGREM, SPERT, SDUREE... : le juge commis) : EcrivainInjonctionsSurveillances (lot 10 du plan-9ec7f16d, 23/12/2026).
/// NON REPRIS, refuse en rouge sur sa ligne : la relance SDEADBE (elle cree une divergence sur le beneficiaire decede ; aucune depuis 2025).
/// Restent aussi NON REPRIS : le parametrage (SURV_PARAM), le suivi (SUIVI_SURV, un export Excel) et la documentation (PDF) de la barre de la
/// console ; les « Notifications » (ORDOSIGN), « Citations » (GCONV), retours de citation (RSIG) et de cabinet (RETCAB), qui sont des ecrans a
/// eux ; le retour de notification (RNSURVDEMAT, a cote dans le menu : EcrivainRetourNotificationDemat.cs, NPAI) ; les lignes decochees de RIG v2
/// (diligence close « 8 ») : la console ne joue que les criteres par defaut, sans tableau de resultats a decocher.
/// Injonctions : la console ne les ouvre que pour une gestion INJ (OPE_SURVEILLANCES.cs:44-52, SDCA et SDBE) ; une autre nature est refusee
/// « sans injonction ». L'injonction de payer n'est pas dans cette console (OPE_GROUPE_SURVEILLANCE.cs:89-112) : c'est l'ecran PROC_SURVIP.
/// </summary>
internal sealed class EcrivainConsoleSurveillances : IEcrivainEcran
{
    public string Procedure => "PROC_SURV";

    public string Ecran => "Console des surveillances";

    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur (Pont/EcransGeneres/Surveillances.cs), au mot pres.</summary>
    internal const string Relances = "Relances", Injonctions = "Injonctions", Radiations = "Radiations d'office";

    /// <summary>Les types de gestion (NATURE_DILIGENCE_GESTION.NDILGEST_TYPE_GESTION, eTypeGestionSurveillance).</summary>
    internal const string GestionInjonction = "INJ", GestionRelanceRadiation = "RELROF";

    internal const string AucuneLigne = "Cochez au moins une surveillance.";
    internal const int NbMaxParDefaut = 500;

    internal static string Inconnue(string nature) => $"« {nature} » n'est pas une surveillance de la console du greffe.";
    internal static string NonConcerne(string nature) => $"Non concerné : la surveillance {nature} n'a pas de relance.";
    internal static string SansInjonction(string nature) => $"La surveillance {nature} est une surveillance du greffe (relance et radiation d'office) : elle n'a pas d'injonction.";
    internal static string SansRadiation(string nature) => $"La surveillance {nature} n'a pas de radiation d'office.";
    internal static string RadiationRecommandee(string nature)
        => $"La radiation d'office de la surveillance {nature} part en recommandé (TypeRelance « A ») : l'imprimé LR de La Poste n'est pas encore repris dans RIG v3. Rien n'est écrit pour elle : décochez la ligne.";
    internal static string RadiationCoffre(string nature)
        => $"La lettre au procureur de la surveillance {nature} va au coffre-fort du procureur (EnvoiCoffreFort) : le dépôt au coffre n'est pas encore repris dans RIG v3. Rien n'est écrit pour elle : décochez la ligne.";
    internal static string SansCodeMention(string nature)
        => $"La surveillance {nature} n'a pas de code mention d'office (réglage CodeMentionOffice de la nature) : RIG v2 n'écrirait aucune mention (« {FormaliteOfficeV2.MentionIntrouvable("")} »). Rien n'est écrit pour elle : décochez la ligne.";

    /// <summary>La case de la console : la lettre au procureur (le bouton LETTRE_ENVOI de la barre de RIG v2, PROC_ROFSURV.cs:742).</summary>
    internal const string LettreProcureur = "Lettre au procureur";

    /// <summary>« Radiations d'office » prend aussi les dossiers que RIG v2 decoche d'office mais laisse cocher (« Tout cocher ») ; jamais un dossier bloque.</summary>
    internal const string AVerifier = "Radier aussi les dossiers à vérifier";

    internal static string RienATraiter(string geste) => $"Aucun dossier à traiter pour « {geste} » sur les surveillances cochées : rien n'est enregistré.";

    /// <summary>Une surveillance de la console ; <paramref name="Groupe"/> : le libelle de son groupe (NDILGRP_LIBELLE), un lot de relances par groupe.</summary>
    private sealed record Surveillance(string Nature, string Gestion, bool SansRelance, bool SansRadiation, int NbMax, string Groupe);

    // Les dossiers que la recherche de l'ecran propose, par geste et nature (en tete) ; @nbMax, @aujourdhui, et les criteres de relance
    // par defaut (CriteresRelance.ParDefaut) pour les requetes SDCA.
    private const string RelancesSdca = $"""
        SELECT TOP (@nbMax) c.Id FROM (
            SELECT 0 AS Rang, s.Id AS Tri, '{LecteurRelancesComptesAnnuels.PrefixeDossier}' + CONVERT(varchar(12), s.Id) AS Id
            FROM rcs.Dossier AS s
            WHERE EXISTS (SELECT 1 FROM rcs.Exercice AS xd WHERE {LecteurRelancesComptesAnnuels.ExerciceRelance1Sql})
            UNION ALL
            SELECT 1, g.Id, CONVERT(varchar(12), g.Id)
            FROM rcs.Diligence AS g
            JOIN rcs.Action AS a ON a.Id = g.IdActionRcs
            JOIN rcs.Dossier AS s ON s.Id = a.IdDossier
            WHERE g.NatureDiligence = 'SDCA'
              AND NOT EXISTS (SELECT 1 FROM rcs.Relance AS i WHERE i.IdDiligence = g.Id
                              AND i.TypeRelance = 'IDCA' AND i.IdInstance IS NOT NULL)
              AND ({LecteurRelancesComptesAnnuels.RelanceDueSql}) IS NOT NULL
        ) AS c
        ORDER BY c.Rang, c.Tri
        """;

    private const string RelancesSdbe = $"""
        SELECT TOP (@nbMax) '{LecteurRelancesBeneficiaires.PrefixeDossier}' + CONVERT(varchar(12), s.Id) AS Id
        FROM rcs.Dossier AS s
        WHERE {LecteurRelancesBeneficiaires.DossierARelancerSql}
        ORDER BY s.Id
        """;

    private const string InjonctionsSdca = $"""
        SELECT TOP (@nbMax) '{LecteurInjonctionsComptesAnnuels.PrefixeDossier}' + CONVERT(varchar(12), s.Id) AS Id
        FROM rcs.Dossier AS s
        WHERE EXISTS (SELECT 1 FROM rcs.Exercice AS xd WHERE {LecteurInjonctionsComptesAnnuels.ExerciceAEnjoindreSql})
        ORDER BY s.Id
        """;

    private const string InjonctionsSdbe = $"""
        SELECT TOP (@nbMax) CONVERT(varchar(12), g.Id) AS Id
        FROM rcs.Diligence AS g
        JOIN rcs.Action AS a ON a.Id = g.IdActionRcs
        JOIN rcs.Dossier AS s ON s.Id = a.IdDossier
        WHERE g.NatureDiligence = 'SDBE' AND ({LecteurInjonctionsBeneficiaires.RelanceSansEffet})
        ORDER BY g.Id DESC
        """;

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom is { Length: > 0 } n ? n : Relances;
        if (nom is not (Relances or Injonctions or Radiations)) return IssueGeste.Refuser($"Geste « {nom} » inconnu de la console des surveillances.");
        var natures = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (natures.Length == 0) return IssueGeste.Refuser(AucuneLigne);

        // 1 a 3. Les controles de chaque ligne cochee.
        var surveillances = await SurveillancesAsync(geste, ct);
        var erreurs = new List<ChampEnErreur>();
        var aTraiter = new List<(Surveillance S, IEcrivainEcran Ecrivain, string Requete)>();
        var generiques = new List<ListeSurveillancesV2.Surveillance>();
        var listees = (await ListeSurveillancesV2.SurveillancesAsync(geste.LireAsync, ct)).ToDictionary(x => x.Nature, StringComparer.Ordinal);
        var radiations = new List<RadiationNature>();
        foreach (var nature in natures)
        {
            if (!surveillances.TryGetValue(nature, out var s)) { erreurs.Add(IssueGeste.Ligne(nature, Inconnue(nature))); continue; }
            var refus = nom switch
            {
                Relances when s.SansRelance => NonConcerne(nature),
                Injonctions when s.Gestion != GestionInjonction => SansInjonction(nature),
                Radiations when s.Gestion != GestionRelanceRadiation || s.SansRadiation || s.SansRelance => SansRadiation(nature),
                _ => null,
            };
            if (refus is not null) { erreurs.Add(IssueGeste.Ligne(nature, refus)); continue; }
            (IEcrivainEcran, string)? cible = (nom, nature) switch
            {
                (Relances, "SDCA") => (new EcrivainRelancesComptesAnnuels(), RelancesSdca),
                (Relances, "SDBE") => (new EcrivainRelancesBeneficiaires(), RelancesSdbe),
                (Injonctions, "SDCA") => (new EcrivainInjonctionsComptesAnnuels(), InjonctionsSdca),
                (Injonctions, "SDBE") => (new EcrivainInjonctionsBeneficiaires(), InjonctionsSdbe),
                _ => null,
            };
            if (cible is { } c) { aTraiter.Add((s, c.Item1, c.Item2)); continue; }
            if (nom == Radiations)
            {
                var (preparee, refusRadiation) = await PreparerRadiationAsync(geste, s, ct);
                if (preparee is null) erreurs.Add(IssueGeste.Ligne(nature, refusRadiation!));
                else radiations.Add(preparee);
                continue;
            }
            // Les autres natures : le moteur generique (RelancesSurveillancesV2, EcrivainInjonctionsSurveillances) sur les dossiers que la recherche coche d'office.
            if (nom == Relances && RelancesSurveillancesV2.NonReprise(nature) is { } nonReprise) { erreurs.Add(IssueGeste.Ligne(nature, nonReprise)); continue; }
            generiques.Add(listees[nature]);
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var messages = new List<string>();
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        var avertissement = false;

        // Les relances et injonctions des autres natures : la liste de chacune (lecture seule) avant toute ecriture ; ses dossiers coches d'office se traitent, les autres
        // -- bloques, ou decoches d'office par RIG v2 -- se comptent dans le message et se choisissent a l'ecran « Relances » ou « Injonctions des surveillances ».
        if (generiques.Count > 0)
        {
            var processus = nom == Injonctions ? RechercheSurveillancesV2.Injonction : RechercheSurveillancesV2.Relance;
            var trouves = new List<(ListeSurveillancesV2.Surveillance S, ListeSurveillancesV2.Liste Liste, List<ListeSurveillancesV2.Ligne> Cochees)>();
            foreach (var s in generiques)
            {
                var liste = await ListeSurveillancesV2.LireAsync(geste.Base, geste.Transaction, geste.Maintenant, s, processus, s.NbMax, ct);
                var cochees = liste.Lignes.Where(l => l.CocheeDOffice).ToList();
                if (liste.Lignes.Count > cochees.Count)
                    messages.Add($"{s.Nature} : {liste.Lignes.Count - cochees.Count} dossier(s) à vérifier ou bloqué(s), non traité(s) (écran « {(nom == Injonctions ? "Injonctions" : "Relances")} des surveillances »).");
                if (cochees.Count > 0) trouves.Add((s, liste, cochees));
                else messages.Add(liste.Refus is { } sansRequete ? $"{s.Nature} : aucun dossier à traiter. {sansRequete}" : $"{s.Nature} : aucun dossier à traiter.");
            }
            // 1 500 relances au plus (DoVerifier, PROC_RSURV.cs:58-64).
            if (trouves.Sum(t => t.Cochees.Count) > EcrivainRelancesComptesAnnuels.RelancesMax)
                return IssueGeste.Refuser(EcrivainRelancesComptesAnnuels.MessageVolume,
                    [.. trouves.Select(t => IssueGeste.Ligne(t.S.Nature, $"{t.S.Nature} : {t.Cochees.Count} dossiers à traiter. {EcrivainRelancesComptesAnnuels.MessageVolume}"))]);
            foreach (var groupe in trouves.GroupBy(t => t.S.Groupe))
            {
                var ecrit = nom == Injonctions
                    ? await EcrivainInjonctionsSurveillances.EnjoindreAsync(geste, [.. groupe.Select(t => (t.Liste, t.Cochees))], ct)
                    : await RelancesSurveillancesV2.RelancerAsync(geste, groupe.Key, [.. groupe.Select(t => new RelancesSurveillancesV2.ParNature(t.Liste.Nature, t.Liste.Relance, [.. t.Cochees.Select(l => l.Trouve)]))], ct);
                if (ecrit is IssueGeste.Refus r)
                    return IssueGeste.Refuser(r.Motif, [.. groupe.Select(t => IssueGeste.Ligne(t.S.Nature, $"{t.S.Nature} : {r.Motif}")), .. r.Erreurs.Where(e => e.Id is null && e.Champ.Length > 0)]);
                var fait = (IssueGeste.Fait)ecrit;
                messages.Add(fait.Message);
                traces.AddRange(fait.Traces);
                avertissement |= fait.Avertissement;
            }
        }

        // Les radiations d'office : la recherche de chaque nature (lecture seule) avant toute ecriture, puis un lot par groupe.
        if (radiations.Count > 0)
        {
            var trouves = new List<(RadiationNature R, IReadOnlyList<RechercheSurveillancesV2.Trouve> Dossiers)>();
            foreach (var r in radiations)
            {
                // Les dossiers que RIG v2 coche d'office : un dossier bloque ou decoche (procedure en cours, siege hors ressort, demande en cours...) ne se radie pas sans l'agent.
                var liste = await ListeSurveillancesV2.LireAsync(geste.Base, geste.Transaction, geste.Maintenant, listees[r.S.Nature], RechercheSurveillancesV2.Radiation, r.S.NbMax, ct);
                // « Dossiers a verifier » = Oui : le « Tout cocher » de RIG v2. Une radiation sur dissolution (S123-131) ou cessation (S123-130) en a besoin : ces dates decochent d'office.
                var tout = EditionsRcsV2.Coche(geste.Demande.Valeurs.GetValueOrDefault(AVerifier));
                var cochees = liste.Lignes.Where(l => tout ? l.ToutCocher : l.CocheeDOffice).ToList();
                if (liste.Lignes.Count > cochees.Count)
                    messages.Add($"{r.S.Nature} : {liste.Lignes.Count - cochees.Count} dossier(s) à vérifier ou bloqué(s), non radié(s) : {string.Join(" ; ", liste.Lignes.Except(cochees).Take(EcartesDits).Select(l => $"{l.Trouve.NumeroGestion} ({(l.Blocage.Length > 0 ? l.Blocage : l.Avertissement)})"))}{(liste.Lignes.Count - cochees.Count > EcartesDits ? "…" : "")} (écran « Radiation d'office »).");
                if (cochees.Count == 0)
                {
                    messages.Add(liste.Refus is { } sansRequete ? $"{r.S.Nature} : aucun dossier à radier. {sansRequete}" : $"{r.S.Nature} : aucun dossier à radier.");
                    continue;
                }
                trouves.Add((r, [.. cochees.Select(l => l.Trouve)]));
            }
            // 1 500 dossiers au plus (DoVerifier, PROC_ROFSURV.cs:75-81).
            if (trouves.Sum(t => t.Dossiers.Count) > EcrivainRelancesComptesAnnuels.RelancesMax)
                return IssueGeste.Refuser(EcrivainRelancesComptesAnnuels.MessageVolume,
                    [.. trouves.Select(t => IssueGeste.Ligne(t.R.S.Nature, $"{t.R.S.Nature} : {t.Dossiers.Count} dossiers à radier. {EcrivainRelancesComptesAnnuels.MessageVolume}"))]);
            foreach (var groupe in trouves.GroupBy(t => t.R.S.Groupe))
            {
                // Sans choix de l'agent, le reglage du groupe (LettreProcureurParDefaut, FORM_ROFSURV.cs ; sans lui, pas de lettre).
                var procureur = geste.Demande.Valeurs.GetValueOrDefault(LettreProcureur) is { Length: > 0 } choix ? EditionsRcsV2.Coche(choix) : await LettreProcureurParDefautAsync(geste, groupe.First().R.S.Nature, ct);
                var ecrit = await RadierGroupeAsync(geste, [.. groupe], procureur, ct);
                if (ecrit is IssueGeste.Refus r)
                    return IssueGeste.Refuser(r.Motif, [.. groupe.Select(t => IssueGeste.Ligne(t.R.S.Nature, $"{t.R.S.Nature} : {r.Motif}"))]);
                var fait = (IssueGeste.Fait)ecrit;
                messages.Add(fait.Message);
                traces.AddRange(fait.Traces);
                avertissement |= fait.Avertissement;
            }
        }

        // Le traitement de chaque surveillance a ecran, par l'ecrivain de son ecran, sur les dossiers que sa recherche propose.
        foreach (var (s, ecrivain, requete) in aTraiter)
        {
            var ids = await CandidatsAsync(geste, requete, s.NbMax, ct);
            if (ids.Count == 0) { messages.Add($"{s.Nature} : aucun dossier à traiter."); continue; }
            var valeurs = nom == Injonctions ? geste.Demande.Valeurs : new Dictionary<string, string>(StringComparer.Ordinal);
            var issue = await ecrivain.JouerAsync(geste.Pour(new GesteEcran(TypeGeste.Agir, [.. ids], valeurs)), ct);
            switch (issue)
            {
                case IssueGeste.Refus r:
                    // Le refus de l'ecran de la surveillance : sa ligne en rouge avec son motif, et les saisies qu'il nomme (les Parametres).
                    var rouges = r.Erreurs.Where(e => e.Id is null && e.Champ.Length > 0 && !e.Champ.Contains('›')).ToList();
                    return IssueGeste.Refuser($"{s.Nature} : {r.Motif}", [IssueGeste.Ligne(s.Nature, $"{s.Nature} : {r.Motif}"), .. rouges]);
                case IssueGeste.Fait f:
                    messages.Add($"{s.Nature} ({ids.Count} dossier{(ids.Count > 1 ? "s" : "")} de sa recherche) : {f.Message}");
                    traces.AddRange(f.Traces);
                    editions.AddRange(f.Editions);
                    avertissement |= f.Avertissement;
                    break;
            }
        }
        if (traces.Count == 0) return IssueGeste.Refuser(RienATraiter(nom));
        return (IssueGeste.Fait)IssueGeste.Ecrit(string.Join(" ", messages), natures, [.. traces]) with
        { Editions = [.. editions], Avertissement = avertissement };
    }

    // ------------------------------------------------------------ « RADIATIONS D'OFFICE » (PROC_ROFSURV, en tete)

    /// <summary>Une nature a radier : ses codes d'office, son numero de relance (criteres par defaut) et si c'est une mention d'office.</summary>
    private sealed record RadiationNature(Surveillance S, RechercheSurveillancesV2.Nature Nature, int Relance, string CodeMention, string CodeEvenement,
        bool MentionOffice);

    /// <summary>Les dossiers ecartes que le message nomme ; au-dela, seul leur nombre.</summary>
    private const int EcartesDits = 5;

    private static async Task<bool> LettreProcureurParDefautAsync(GesteEnCours geste, string nature, CancellationToken ct)
        => EstVrai((await RelancesRsurv.Scalaire(geste, """
            SELECT TOP (1) q.Valeur FROM rcs.ReglageDiligence AS q JOIN rcs.NatureDiligence AS n ON n.GroupeDiligence = q.GroupeDiligence
            WHERE n.Code = @n AND q.Niveau = 'Groupe' AND q.Nom = 'LettreProcureurParDefaut'
            """, ct, new SqlParameter("@n", nature))) as string);

    private static bool EstVrai(string? valeur) => valeur?.Trim() is "1" or "true" or "True";

    /// <summary>Les controles d'une nature a radier (en tete), avant toute ecriture ; la nature preparee, ou le refus de sa ligne.</summary>
    private static async Task<(RadiationNature? Nature, string? Refus)> PreparerRadiationAsync(GesteEnCours geste, Surveillance s, CancellationToken ct)
    {
        var n = await RechercheSurveillancesV2.NatureAsync(geste, s.Nature, ct);
        if (n.IndicateursInfogreffe) return (null, RechercheSurveillancesV2.Infogreffe(s.Nature));
        var mention = n.ParType("CodeMentionOffice", "CritereMetier")?.Trim() ?? "";
        var evenement = n.ParType("CodeEvenementOffice", "CritereMetier")?.Trim() ?? "";
        if (mention.Length == 0) return (null, SansCodeMention(s.Nature));
        if (await FormaliteOfficeV2.ControlerAsync(geste, mention, evenement, ct) is { } refus) return (null, refus);
        var mof = EstVrai(n.ParType("IsTypeInscriptionMof", "CritereMetier"));
        var lettre = n.ParProcessus(mof ? "CodeParamEditionMof" : "CodeParamEditionRof", RechercheSurveillancesV2.Radiation);
        if (n.ParProcessus("TypeRelance", RechercheSurveillancesV2.Radiation)?.Trim() == "A" && !string.IsNullOrWhiteSpace(lettre))
            return (null, RadiationRecommandee(s.Nature));
        if (EstVrai(n.ParType("EnvoiCoffreFort", "Maquette"))) return (null, RadiationCoffre(s.Nature));
        var relance = RechercheSurveillancesV2.CriteresParDefaut(n, RechercheSurveillancesV2.Radiation, geste.Maintenant.Date, s.NbMax).NumRelance;
        return (new RadiationNature(s, n, relance, mention, evenement, mof), null);
    }

    /// <summary>La radiation de l'organisme de securite sociale (L. 613-4 : le micro-entrepreneur sans chiffre d'affaires), 80 % des radiations d'office de 2025-2026.</summary>
    internal const string Ross = "ROSS";

    /// <summary>
    /// Les radiations d'office d'un groupe de natures cochees (PROC_ROFSURV, en tete) : la demande du lot du groupe, puis par dossier la demande,
    /// la formalite d'office, la fin de la radiation, la relance de radiation et les editions ; enfin la liste des dossiers de chaque nature.
    /// </summary>
    private static async Task<IssueGeste> RadierGroupeAsync(GesteEnCours geste,
        IReadOnlyList<(RadiationNature R, IReadOnlyList<RechercheSurveillancesV2.Trouve> Dossiers)> natures, bool lettreProcureur, CancellationToken ct)
    {
        // Avant toute ecriture : les dossiers, et l'etablissement referent d'une mention d'office (FermerEtablissementReferentRadiation).
        var aRadier = new List<(RadiationNature R, List<FormaliteOfficeV2.Dossier> Dossiers)>();
        var echecs = new List<string>();
        foreach (var (r, trouves) in natures)
        {
            var dossiers = new List<FormaliteOfficeV2.Dossier>();
            foreach (var t in trouves)
            {
                if (await FormaliteOfficeV2.DossierAsync(geste, t.IdDossier, ct) is not { } d) continue;
                if (r.MentionOffice && await FormaliteOfficeV2.ReferentAsync(geste, d.Id, ct) is null)
                    echecs.Add($"La radiation du dossier {d.Numero} a échoué ({FormaliteOfficeV2.SansEtablissementReferent}).");
                else dossiers.Add(d);
            }
            aRadier.Add((r, dossiers));
        }
        var occurences = aRadier.Sum(a => a.Dossiers.Count);
        if (occurences == 0) return IssueGeste.Refuser($"Aucun dossier ne peut être radié : {string.Join(" ", echecs)} Rien n'est enregistré.");

        var jour = geste.Maintenant.Date;
        var jourTexte = jour.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var lot = await RelancesRsurv.DemandeAsync(geste, null, $"Radiations d'office du groupe {natures[0].R.S.Groupe} - {occurences} occurence(s)",
            null, null, null, null, ct, RechercheSurveillancesV2.Radiation);
        if (lot.Refus is not null) return IssueGeste.Refuser(lot.Refus);

        var traces = new List<TraceGeste>();
        var parNature = new List<string>();
        var avertissements = new List<string>(echecs);
        foreach (var (r, dossiers) in aRadier)
        {
            var nature = r.S.Nature;
            var lignesListe = new List<RelancesRsurv.LigneListe>();
            var faites = new List<string>();
            foreach (var d in dossiers)
            {
                var processus = r.MentionOffice ? FormaliteOfficeV2.Mof : FormaliteOfficeV2.Rof;
                var (idDemande, numeroDemande, refusDemande) = await RelancesRsurv.DemandeAsync(geste, d.Id,
                    $"{(r.MentionOffice ? "Mention" : "Radiation")} d'Office {nature}- {d.SansCivilite}", d.Numero, lot.Id,
                    $"NumRelance={r.Relance};NatureDiligence={nature}", null, ct, processus);
                if (idDemande is null) return IssueGeste.Refuser(refusDemande ?? "Numérotation DMD : aucun numéro donné. Rien n'est enregistré.");
                var ross = nature == Ross;
                var avis = ross ? await FormaliteOfficeV2.AvisUrssafAsync(geste, d.Id, ct) : null;
                var effetTexte = avis?.Effet ?? jourTexte;
                var effet = DateTime.TryParse(effetTexte, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var lu) ? lu : jour;
                var (f, refusFormalite) = await FormaliteOfficeV2.CreerAsync(geste, new FormaliteOfficeV2.Parametres(idDemande.Value, r.CodeMention,
                    new Dictionary<string, string> { ["[DATE_EFFET]"] = effetTexte, ["[DATE_DISSOLUTION]"] = jourTexte }, processus,
                    r.MentionOffice ? "M" : "R", true, r.CodeEvenement, effet, !ross, FormaliteOfficeV2.Correspondance.Dossier) { SecondeMention = avis?.Motif }, d, ct);
                if (f is null) return IssueGeste.Refuser(refusFormalite!);
                if (ross) await FormaliteOfficeV2.EcarterAvisUrssafAsync(geste, d.Id, ct);
                var (fin, refusFin) = await FormaliteOfficeV2.FinirRadiationAsync(geste, d, f, r.MentionOffice, numeroDemande!, ct);
                if (fin is null) return IssueGeste.Refuser(refusFin!);
                var (relance, avertissementRelance) = await RelanceRadiationAsync(geste, d, nature, r.Nature.DivergenceBe, ct);
                if (avertissementRelance is not null) avertissements.Add(avertissementRelance);
                var editions = await EditionsRadiationAsync(geste, r, d, idDemande.Value, lettreProcureur, ct);
                lignesListe.Add(new RelancesRsurv.LigneListe(d.Numero, d.AvecCivilite, null, null, await RelancesSurveillancesV2.ImmatriculationAsync(geste, d.Id, ct)));
                faites.Add($"{d.Numero} (demande {numeroDemande}, {r.CodeMention} {f.Chrono}, {fin}{(relance is null ? "" : ", " + relance)}"
                           + (editions.Count > 0 ? $", éditions : {string.Join(", ", editions)}" : "") + ")");
                traces.Add(new TraceGeste("dossier", $"la {(r.MentionOffice ? "mention" : "radiation")} d'office {nature} du dossier {d.Numero}",
                    d.Id.ToString(CultureInfo.InvariantCulture), "a cree", null, new Dictionary<string, string>
                    {
                        ["Demande"] = numeroDemande!, ["Mention"] = $"{r.CodeMention} {f.Chrono}", ["Arrivee"] = f.Arrivee, ["Liaison"] = f.Liaison,
                        ["Evenement"] = r.CodeEvenement, ["Dossier"] = fin, ["Relance"] = relance ?? "aucune",
                    }));
            }
            if (dossiers.Count == 0) { parNature.Add($"{nature} : aucun dossier radié."); continue; }
            // La liste Word des dossiers radies de la nature, sur la demande du lot (EditionListAspose, :797-857).
            var (liste, refusListe) = await RelancesRsurv.ListeDossiersAsync(geste, lot.Id!.Value, lot.Numero!, nature, r.Relance, lignesListe, ct, RechercheSurveillancesV2.Radiation);
            if (refusListe is not null) return IssueGeste.Refuser(refusListe);
            parNature.Add($"{nature} : {dossiers.Count} {(r.MentionOffice ? "mention" : "radiation")}{(dossiers.Count > 1 ? "s" : "")} d'office -- "
                          + string.Join(" ; ", faites) + "." + (liste is not null ? $" Liste des dossiers dans la file des éditions ({liste})." : ""));
        }
        var issue = (IssueGeste.Fait)IssueGeste.Ecrit($"Lot {lot.Numero} « Radiations d'office du groupe {natures[0].R.S.Groupe} » : {string.Join(" ", parNature)}"
            + (avertissements.Count > 0 ? " Attention : " + string.Join(" ", avertissements) : ""), [.. natures.Select(t => t.R.S.Nature)], [.. traces]);
        return issue with { Avertissement = avertissements.Count > 0 };
    }

    /// <summary>
    /// La relance de radiation (DossierRCS.CreerRelanceRadiation, en tete) : la diligence de la nature -- SDIVBE47 / SDIVBE47-1, celle en cours
    /// relancee en recommande (PROC_ROFSURV.cs:182-189) ; sinon l'unique en cours, creee s'il n'y en a aucune --, sa relance N+1 « ROF » du jour.
    /// Rend son compte rendu, ou l'avertissement de RIG v2 quand la diligence ne se designe pas sans ambiguite (rien n'est ecrit pour elle).
    /// </summary>
    private static async Task<(string? Relance, string? Avertissement)> RelanceRadiationAsync(GesteEnCours geste, FormaliteOfficeV2.Dossier d, string nature,
        bool divergenceBe, CancellationToken ct)
    {
        async Task<List<int>> EnCoursAsync(bool recommandee)
        {
            var ids = new List<int>();
            await using var r = await geste.LireAsync($"""
                SELECT g.Id FROM rcs.Diligence AS g JOIN rcs.Action AS a ON a.Id = g.IdActionRcs
                WHERE a.IdDossier = @d AND g.NatureDiligence = @n AND g.EtatDiligence = '1'
                {(recommandee ? "AND EXISTS (SELECT 1 FROM rcs.Relance AS x WHERE x.IdDiligence = g.Id AND x.TypeRelance = 'A')" : "")}
                ORDER BY g.Id
                """, ct, new SqlParameter("@d", d.Id), new SqlParameter("@n", nature));
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
            return ids;
        }
        int? idDiligence = null;
        if (divergenceBe && await EnCoursAsync(true) is [var seule]) idDiligence = seule;
        var creee = false;
        if (idDiligence is null)
        {
            var enCours = await EnCoursAsync(false);
            if (enCours.Count > 1)
                return (null, $"Le dossier {d.Numero} est radié mais sa relance de radiation n'a pas été créée : aucune diligence {nature} en cours ne peut être désignée sans ambiguïté ({enCours.Count} trouvée(s)).");
            if (enCours.Count == 1) idDiligence = enCours[0];
            else
            {
                // _CreerDiligenceRadiation (:365-375) : l'action de la nature (non rattachee a la demande) et la diligence G / NP / 1 / 2.
                var (arrivee, refus) = await CreationV2.NumeroAsync(geste, "RA1", geste.Maintenant.Year, ct);
                if (arrivee is null) return (null, $"Le dossier {d.Numero} est radié mais sa relance de radiation n'a pas été créée ({refus}).");
                var action = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = d.Id, ["NumeroArrivee"] = arrivee, ["DateArrivee"] = geste.Maintenant.Date, ["CodeProcessus"] = nature,
                    ["EtatAction"] = "2",
                }, ct);
                idDiligence = await geste.InsererAsync("rcs.Diligence", "Id", new Dictionary<string, object?>
                {
                    ["IdActionRcs"] = action, ["OrigineInformation"] = "G", ["NatureDiligence"] = nature, ["MotifDiligence"] = "NP",
                    ["EtatDiligence"] = "1", ["EtatRelance"] = "2",
                }, ct);
                creee = true;
            }
        }
        var relances = Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM rcs.Relance WHERE IdDiligence = @g", ct,
            new SqlParameter("@g", idDiligence.Value)), CultureInfo.InvariantCulture);
        await geste.InsererAsync("rcs.Relance", "Id", new Dictionary<string, object?>
        {
            ["IdDiligence"] = idDiligence.Value, ["NumeroOrdre"] = (short)(relances + 1), ["Auteur"] = "4", ["Intervenant"] = "1",
            ["DateRelance"] = geste.Maintenant.Date, ["TypeRelance"] = "ROF", ["EstFacturee"] = false,
        }, ct);
        await geste.EcrireAsync("UPDATE rcs.Diligence SET EtatRelance = @etat WHERE Id = @g", ct,
            new SqlParameter("@etat", ((relances + 1) * 2).ToString(CultureInfo.InvariantCulture)), new SqlParameter("@g", idDiligence.Value));
        return ($"relance de radiation {relances + 1} de la diligence {nature} {idDiligence}{(creee ? " (créée)" : "")}", null);
    }

    /// <summary>
    /// Les editions d'une radiation (CreerDemandeEdition, PROC_ROFSURV.cs:595-679 ; GenererLesEditionsRadiation, :699-827) : la lettre d'envoi, le
    /// bordereau et le K-bis a leur nombre d'exemplaires (0 : non imprime, un exemplaire), et la lettre au procureur si la case est cochee. Un
    /// parametre d'edition absent n'en cree aucune. Rend les libelles ecrits.
    /// </summary>
    private static async Task<List<string>> EditionsRadiationAsync(GesteEnCours geste, RadiationNature r, FormaliteOfficeV2.Dossier d, int idDemande,
        bool lettreProcureur, CancellationToken ct)
    {
        var n = r.Nature;
        var mofsurv = RechercheSurveillancesV2.Radiation;
        var file = n.ParProcessus("FileImpression", mofsurv, r.Relance)?.Trim() is { Length: > 0 } f ? f : null;
        var dossier = await DestinataireDossierV2.DestinataireAsync(geste, d.Id, d.AvecCivilite, n.ParProcessus("DestinataireRelance", mofsurv, r.Relance)?.Trim() == "D", ct);
        var ecrites = new List<string>();
        async Task EditionAsync(string? code, int? nombre, DestinataireDossierV2.Destinataire destinataire, string? libelle)
        {
            if (string.IsNullOrWhiteSpace(code) || nombre is not { } nb || nb < 0) return;
            var ecrit = await RelancesRsurv.EditionAsync(geste, idDemande, code.Trim(), $" {r.S.Nature}", "DOSSIER_RCS", d.Id.ToString(CultureInfo.InvariantCulture),
                file, destinataire.Designation, ct, destinataire.Bloc);
            if (ecrit is null) return;
            var id = Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT MAX(DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @dem", ct,
                new SqlParameter("@dem", idDemande)), CultureInfo.InvariantCulture);
            await geste.EcrireAsync("""
                UPDATE v2.DEMANDE_EDITION SET DMNED_LIBELLE_SOURCE = @source, DMNED_IMPRESSION = @impression, DMNED_NOMBRE_EXEMPLAIRE = @nombre,
                       DMNED_LIBELLE_DOCUMENT = ISNULL(@libelle, DMNED_LIBELLE_DOCUMENT)
                WHERE DMNED_ID_DMNED = @id
                """, ct, new SqlParameter("@source", d.Numero), new SqlParameter("@impression", nb > 0), new SqlParameter("@nombre", (short)(nb == 0 ? 1 : nb)),
                new SqlParameter("@libelle", (object?)libelle ?? DBNull.Value), new SqlParameter("@id", id));
            ecrites.Add(libelle ?? ecrit);
        }
        int? Nombre(string code) => int.TryParse(n.ParProcessus(code, mofsurv), NumberStyles.Integer, CultureInfo.InvariantCulture, out var nb) ? nb : null;
        await EditionAsync(n.ParProcessus(r.MentionOffice ? "CodeParamEditionMof" : "CodeParamEditionRof", mofsurv), Nombre(r.MentionOffice ? "NbEditionMof" : "NbEditionRof"), dossier, null);
        await EditionAsync(n.ParProcessus("CodeParamEditionBdx", mofsurv), Nombre("NbEditionBdx"), dossier, null);
        await EditionAsync(n.ParProcessus("CodeParamEditionKbis", mofsurv), Nombre("NbEditionKbis"), dossier, $"Kbis {d.Numero}");
        if (lettreProcureur)
            await EditionAsync("LOT2_LETTRE_PROCUREU", Nombre("NbEditionProcu") ?? 1, await ProcureurAsync(geste, ct), null);
        return ecrites;
    }

    /// <summary>Le procureur destinataire de la lettre (PROC_ROFSURV.cs:617-629) : « Monsieur le Procureur » (MR) ou « Madame la Procureure » (MME)
    /// « de la République. Tribunal Judiciaire de <NOM_TGI> », a l'adresse ADRESSE_TGI du greffe (INFO_GREFFE).</summary>
    private static async Task<DestinataireDossierV2.Destinataire> ProcureurAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) CiviliteTgi, NomTgi, AdresseTgi FROM ref.InformationGreffe", ct);
        if (!await r.ReadAsync(ct)) return new DestinataireDossierV2.Destinataire(" de la République. Tribunal Judiciaire de ", "");
        var civilite = FormeLigne.Texte(r, "CiviliteTgi") switch { "MR" => "Monsieur le Procureur", "MME" => "Madame la Procureure", var c => c };
        return new DestinataireDossierV2.Destinataire($"{civilite} de la République. Tribunal Judiciaire de {FormeLigne.Texte(r, "NomTgi")}",
            FormeLigne.Texte(r, "AdresseTgi"));
    }

    /// <summary>Les surveillances de la console du greffe (LecteurConsoleSurveillances.SurveillancesSql), par type.</summary>
    private static async Task<Dictionary<string, Surveillance>> SurveillancesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var parNature = new Dictionary<string, Surveillance>(StringComparer.Ordinal);
        await using var r = await geste.LireAsync(LecteurConsoleSurveillances.SurveillancesSql, ct);
        while (await r.ReadAsync(ct))
            parNature[FormeLigne.Texte(r, "Nature")] = new Surveillance(FormeLigne.Texte(r, "Nature"), FormeLigne.Texte(r, "Gestion"),
                Convert.ToInt32(r["SansRelance"], CultureInfo.InvariantCulture) == 1, Convert.ToInt32(r["SansRadiation"], CultureInfo.InvariantCulture) == 1,
                r["NbMax"] is int max && max > 0 ? max : NbMaxParDefaut, FormeLigne.Texte(r, "Groupe"));
        return parNature;
    }

    private static async Task<List<string>> CandidatsAsync(GesteEnCours geste, string requete, int nbMax, CancellationToken ct)
    {
        var ids = new List<string>();
        await using var r = await geste.LireAsync(requete, ct,
            [new SqlParameter("@nbMax", nbMax), new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = geste.Maintenant.Date },
             .. CriteresRelance.ParDefaut.Parametres()]);
        while (await r.ReadAsync(ct)) ids.Add(r.GetString(0));
        return ids;
    }
}
