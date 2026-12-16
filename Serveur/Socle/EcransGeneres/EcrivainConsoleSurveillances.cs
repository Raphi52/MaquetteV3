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
///   CONTROLES, sur la ligne de la nature, avant toute ecriture : ses dossiers ne viennent pas d'Infogreffe (parametre DataSet, :14-18) ;
///   sa relance n'est pas en recommande (TypeRelance « A ») ; SRCAP compte un seul exercice (NombreDCA). Au plus 1 500 relances (DoVerifier, :58-64).
///   CE QUI S'ECRIT (Sauvegarder, branche des natures sans exercice ni divergence, :174-181 et :214-235 ; GenererLesEditionsRelance, :648-800) :
///   - UNE demande du lot par groupe de natures cochees, « Relances du groupe <libelle> - n occurence(s) » (:244-246), n = les couples
///     (dossier, nature) relances ; puis, par couple :
///   - rec.ActionRegistre : l'action de la nature (trt.Dmnd.AddActionRcs(nature, aujourd'hui, processusRIG, ActionValidee, "RA1"), :177) ;
///   - v2.DILIGENCE_RCS : origine « G », motif « NP », en cours « 1 », etat relance « 2 » (:179) ; etat EDI « 1 » si le reglage EnvoiEdi de
///     la nature vaut « 1 » (:220-222) ; DLGRC_VALEUR_ATTENDUE = InfosCourrier (SPERT : capital et capitaux propres des deux derniers
///     exercices deposes, NatureDiligence.cs:358-370 ; :214-216) ;
///   - v2.RELANCE_RCS : la relance N (auteur « 3 », intervenant « 1 », type du reglage, « S » sans lui, :180 et :665-666), date limite DelaiRelance ;
///   - v2.DEMANDE : la demande RSURV validee du dossier, « Relance N <nature> : <designation> » (:677), fille du lot, portant l'action, parametres
///     « NumRelance=N;NatureDiligence=<nature>;IdDiligenceRcs=<id> » (:223-226) ; arrivee et ligne de rapport (RelancesRsurv.DemandeAsync) ;
///   - v2.DEMANDE_EDITION : le courrier du reglage CodeParamEdition (:701-745 : libelle source = numero de gestion, destinataire et adresse
///     de l'etablissement referent, premier dirigeant au reglage DestinataireRelance « D ») ; et la liste Word des dossiers relances de chaque
///     nature (EditionListAspose, :601 et :812-870 ; RelancesRsurv.ListeDossiersAsync).
/// « RADIATIONS D'OFFICE » (lot 43, 10/12/2026, conv-750) : le moteur PROC_ROFSURV (SURVEILLANCES\PROC_ROFSURV\PROC_ROFSURV\PROC_ROFSURV.cs,
/// code processus MOFSURV : CodeProcessusSurveillance.cs:16-19), sur les dossiers de la recherche generique de RIG v2 (RechercheSurveillancesV2,
/// processus MOFSURV, criteres par defaut).
///   CONTROLES, sur la ligne de la nature, avant toute ecriture : une gestion relance et radiation avec radiation ; ses dossiers ne viennent
///   pas d'Infogreffe ; son code mention et son code evenement d'office (CodeMentionOffice, CodeEvenementOffice) existent et la formalite
///   peut s'ecrire (FormaliteOfficeV2.ControlerAsync) ; pas d'envoi en recommande (TypeRelance « A » : l'imprime LR, _CreerEditionLrar, PROC_ROFSURV.cs:680-698)
///   ni au coffre-fort du procureur (EnvoiCoffreFort, :709), ni ROSS (les avis URSSAF 90P, :112-118 et :409-433), pas encore repris.
///   Au plus 1 500 dossiers (DoVerifier, :75-81). Un dossier d'une mention d'office sans etablissement referent est ecarte, avec
///   l'avertissement de RIG v2 (« La radiation du dossier X a échoué (...) », :148-152), et les autres radies (point de sauvegarde par dossier).
///   CE QUI S'ECRIT (Sauvegarder, :82-250 ; GenererLesEditionsRadiation, :699-827), un lot par groupe de natures cochees :
///   - la demande du lot, MOFSURV, « Radiations d'office du groupe <libelle> - n occurence(s) » (:236-237) ; puis par dossier :
///   - v2.DEMANDE : « Mention d'Office <nature>- <designation> » (MOF, IsTypeInscriptionMof) ou « Radiation d'Office ... » (ROF), indicatif et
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
/// NON REPRIS, refuse en rouge sur sa ligne, sans rien ecrire :
///   - les natures dont les dossiers viennent d'Infogreffe (SADIRPM, SDEADBE, SDEADPM, SDENODI, SFORMDIR dans RIG_DEV) : un service que la V3
///     n'appelle pas ;
///   - les relances en recommande (TypeRelance « A » : S123-125 relance 1, SDIVBE47 et SDIVBE47-1 relance 2 dans RIG_DEV) : leur imprime LR
///     de La Poste (JLRAR, PROC_RSURV.cs:772-790) et la relance sur la divergence (:149-174) ne sont pas encore ecrits ;
///   - les « Injonctions » des natures INJ autres que SDCA et SDBE (SAGREM, SPERT, SDUREE... : le moteur ISURV generique) ;
///   - SRCAP a plusieurs exercices (NombreDCA = 3 dans RIG_DEV ; le compte des bilans consecutifs, NatureDiligence.parametre.cs:1333-1364).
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
    internal const string RadiationRoss = "La radiation d'office ROSS lit les avis URSSAF 90P (date d'effet, texte de la mention) : elle n'est pas encore reprise dans RIG v3. Rien n'est écrit pour elle : décochez la ligne.";
    internal static string SansCodeMention(string nature)
        => $"La surveillance {nature} n'a pas de code mention d'office (réglage CodeMentionOffice de la nature) : RIG v2 n'écrirait aucune mention (« {FormaliteOfficeV2.MentionIntrouvable("")} »). Rien n'est écrit pour elle : décochez la ligne.";

    /// <summary>La case de la console : la lettre au procureur (le bouton LETTRE_ENVOI de la barre de RIG v2, PROC_ROFSURV.cs:742).</summary>
    internal const string LettreProcureur = "Lettre au procureur";

    /// <summary>Refus en rouge, ligne par ligne, sans rien écrire : les « Injonctions » d'une nature INJ autre que SDCA et SDBE (le moteur
    /// ISURV générique n'est pas repris).</summary>
    internal static string SansEcran(string geste, string nature)
        => $"« {geste} » de la surveillance {nature} n'est pas encore reprise dans RIG v3 : faites ce geste dans RIG v2 pour l'instant. Rien n'est écrit pour elle : décochez la ligne.";
    internal static string RelanceRecommandee(string nature, int relance)
        => $"La relance {relance} de la surveillance {nature} part en recommandé (TypeRelance « A ») : l'imprimé LR de La Poste n'est pas encore repris dans RIG v3, faites-la dans RIG v2 pour l'instant. Rien n'est écrit pour elle : décochez la ligne.";
    internal static string SrcapPlusieursExercices(string nature, int nombre)
        => $"La surveillance {nature} compte {nombre} exercices consécutifs (NombreDCA) : ce compte n'est pas encore repris dans RIG v3, faites-la dans RIG v2 pour l'instant. Rien n'est écrit pour elle : décochez la ligne.";
    internal static string RienATraiter(string geste) => $"Aucun dossier à traiter pour « {geste} » sur les surveillances cochées : rien n'est enregistré.";

    /// <summary>Une surveillance de la console ; <paramref name="Groupe"/> : le libelle de son groupe (NDILGRP_LIBELLE), un lot de relances par groupe.</summary>
    private sealed record Surveillance(string Nature, string Gestion, bool SansRelance, bool SansRadiation, int NbMax, string Groupe);

    // Les dossiers que la recherche de l'ecran propose, par geste et nature (en tete) ; @nbMax, @aujourdhui, et les criteres de relance
    // par defaut (CriteresRelance.ParDefaut) pour les requetes SDCA.
    private const string RelancesSdca = $"""
        SELECT TOP (@nbMax) c.Id FROM (
            SELECT 0 AS Rang, s.Id AS Tri, '{LecteurRelancesComptesAnnuels.PrefixeDossier}' + CONVERT(varchar(12), s.Id) AS Id
            FROM rec.DossierRcs AS s
            WHERE EXISTS (SELECT 1 FROM v2.EXERCICE AS xd WHERE {LecteurRelancesComptesAnnuels.ExerciceRelance1Sql})
            UNION ALL
            SELECT 1, g.DLGRC_ID_DLGRC, CONVERT(varchar(12), g.DLGRC_ID_DLGRC)
            FROM v2.DILIGENCE_RCS AS g
            JOIN rec.ActionRegistre AS a ON a.Id = g.DLGRC_ID_ACTRC
            JOIN rec.DossierRcs AS s ON s.Id = a.IdDossier
            WHERE g.DLGRC_NATURE_DILIGENCE = 'SDCA'
              AND NOT EXISTS (SELECT 1 FROM v2.RELANCE_RCS AS i WHERE i.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC
                              AND i.RLCRC_TYPE_RELANCE = 'IDCA' AND i.RLCRC_ID_INSTN IS NOT NULL)
              AND ({LecteurRelancesComptesAnnuels.RelanceDueSql}) IS NOT NULL
        ) AS c
        ORDER BY c.Rang, c.Tri
        """;

    private const string RelancesSdbe = $"""
        SELECT TOP (@nbMax) '{LecteurRelancesBeneficiaires.PrefixeDossier}' + CONVERT(varchar(12), s.Id) AS Id
        FROM rec.DossierRcs AS s
        WHERE {LecteurRelancesBeneficiaires.DossierARelancerSql}
        ORDER BY s.Id
        """;

    private const string InjonctionsSdca = $"""
        SELECT TOP (@nbMax) '{LecteurInjonctionsComptesAnnuels.PrefixeDossier}' + CONVERT(varchar(12), s.Id) AS Id
        FROM rec.DossierRcs AS s
        WHERE EXISTS (SELECT 1 FROM v2.EXERCICE AS xd WHERE {LecteurInjonctionsComptesAnnuels.ExerciceAEnjoindreSql})
        ORDER BY s.Id
        """;

    private const string InjonctionsSdbe = $"""
        SELECT TOP (@nbMax) CONVERT(varchar(12), g.DLGRC_ID_DLGRC) AS Id
        FROM v2.DILIGENCE_RCS AS g
        JOIN rec.ActionRegistre AS a ON a.Id = g.DLGRC_ID_ACTRC
        JOIN rec.DossierRcs AS s ON s.Id = a.IdDossier
        WHERE g.DLGRC_NATURE_DILIGENCE = 'SDBE' AND ({LecteurInjonctionsBeneficiaires.RelanceSansEffet})
        ORDER BY g.DLGRC_ID_DLGRC DESC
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
        var generiques = new List<(Surveillance S, RechercheSurveillancesV2.Nature Nature, int Relance)>();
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
            if (nom != Relances) { erreurs.Add(IssueGeste.Ligne(nature, SansEcran(nom, nature))); continue; }
            // Les autres natures : le moteur PROC_RSURV sur la recherche generique (RechercheSurveillancesV2), aux criteres par defaut.
            var natureV2 = await RechercheSurveillancesV2.NatureAsync(geste, nature, ct);
            var relance = RechercheSurveillancesV2.CriteresParDefaut(natureV2, RechercheSurveillancesV2.Relance, geste.Maintenant.Date, s.NbMax).NumRelance;
            var refusGenerique = natureV2.IndicateursInfogreffe ? RechercheSurveillancesV2.Infogreffe(nature)
                : (await RelancesRsurv.ReglagesAsync(geste, nature, relance, ct)).Type == "A" ? RelanceRecommandee(nature, relance)
                : nature == "SRCAP" && NombreDca(natureV2) is { } nb && nb != 1 ? SrcapPlusieursExercices(nature, nb)
                : null;
            if (refusGenerique is not null) { erreurs.Add(IssueGeste.Ligne(nature, refusGenerique)); continue; }
            generiques.Add((s, natureV2, relance));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var messages = new List<string>();
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        var avertissement = false;

        // Les relances des autres natures : la recherche de chacune (lecture seule) avant toute ecriture, puis un lot par groupe.
        if (generiques.Count > 0)
        {
            var trouves = new List<(Surveillance S, RechercheSurveillancesV2.Nature Nature, int Relance, IReadOnlyList<RechercheSurveillancesV2.Trouve> Dossiers)>();
            foreach (var (s, natureV2, relance) in generiques)
            {
                var resultat = await RechercheSurveillancesV2.RechercherAsync(geste, natureV2, RechercheSurveillancesV2.Relance, s.NbMax, ct);
                if (resultat.Dossiers.Count == 0)
                {
                    messages.Add(resultat.Refus is { } sansRequete ? $"{s.Nature} : aucun dossier à traiter. {sansRequete}" : $"{s.Nature} : aucun dossier à traiter.");
                    continue;
                }
                trouves.Add((s, natureV2, relance, resultat.Dossiers));
            }
            // 1 500 relances au plus (DoVerifier, PROC_RSURV.cs:58-64).
            if (trouves.Sum(t => t.Dossiers.Count) > EcrivainRelancesComptesAnnuels.RelancesMax)
                return IssueGeste.Refuser(EcrivainRelancesComptesAnnuels.MessageVolume,
                    [.. trouves.Select(t => IssueGeste.Ligne(t.S.Nature, $"{t.S.Nature} : {t.Dossiers.Count} dossiers à relancer. {EcrivainRelancesComptesAnnuels.MessageVolume}"))]);
            foreach (var groupe in trouves.GroupBy(t => t.S.Groupe))
            {
                var ecrit = await RelancerGroupeAsync(geste, [.. groupe], ct);
                if (ecrit is IssueGeste.Refus r)
                    return IssueGeste.Refuser(r.Motif, [.. groupe.Select(t => IssueGeste.Ligne(t.S.Nature, $"{t.S.Nature} : {r.Motif}"))]);
                var fait = (IssueGeste.Fait)ecrit;
                messages.Add(fait.Message);
                traces.AddRange(fait.Traces);
            }
        }

        // Les radiations d'office : la recherche de chaque nature (lecture seule) avant toute ecriture, puis un lot par groupe.
        if (radiations.Count > 0)
        {
            var trouves = new List<(RadiationNature R, IReadOnlyList<RechercheSurveillancesV2.Trouve> Dossiers)>();
            foreach (var r in radiations)
            {
                var resultat = await RechercheSurveillancesV2.RechercherAsync(geste, r.Nature, RechercheSurveillancesV2.Radiation, r.S.NbMax, ct);
                if (resultat.Dossiers.Count == 0)
                {
                    messages.Add(resultat.Refus is { } sansRequete ? $"{r.S.Nature} : aucun dossier à radier. {sansRequete}" : $"{r.S.Nature} : aucun dossier à radier.");
                    continue;
                }
                trouves.Add((r, resultat.Dossiers));
            }
            // 1 500 dossiers au plus (DoVerifier, PROC_ROFSURV.cs:75-81).
            if (trouves.Sum(t => t.Dossiers.Count) > EcrivainRelancesComptesAnnuels.RelancesMax)
                return IssueGeste.Refuser(EcrivainRelancesComptesAnnuels.MessageVolume,
                    [.. trouves.Select(t => IssueGeste.Ligne(t.R.S.Nature, $"{t.R.S.Nature} : {t.Dossiers.Count} dossiers à radier. {EcrivainRelancesComptesAnnuels.MessageVolume}"))]);
            var procureur = EditionsRcsV2.Coche(geste.Demande.Valeurs.GetValueOrDefault(LettreProcureur));
            foreach (var groupe in trouves.GroupBy(t => t.R.S.Groupe))
            {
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

    /// <summary>Le critere NombreDCA de la nature (CriteresRechercheSurveillance.cs:572-576), null sans lui.</summary>
    private static int? NombreDca(RechercheSurveillancesV2.Nature n)
        => int.TryParse(n.ParType("NombreDCA", "CritereRecherche"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var nb) ? nb : null;

    /// <summary>
    /// Les relances d'un groupe de natures cochees (PROC_RSURV, en tete) : la demande du lot du groupe, puis par couple (dossier, nature)
    /// l'action, la diligence, la relance, la demande fille et son courrier ; enfin la liste des dossiers relances de chaque nature.
    /// </summary>
    private static async Task<IssueGeste> RelancerGroupeAsync(GesteEnCours geste,
        IReadOnlyList<(Surveillance S, RechercheSurveillancesV2.Nature Nature, int Relance, IReadOnlyList<RechercheSurveillancesV2.Trouve> Dossiers)> natures,
        CancellationToken ct)
    {
        var jour = geste.Maintenant.Date;
        var occurences = natures.Sum(t => t.Dossiers.Count);
        var lot = await RelancesRsurv.DemandeAsync(geste, null, $"Relances du groupe {natures[0].S.Groupe} - {occurences} occurence(s)", null, null, null, null, ct);
        if (lot.Refus is not null) return IssueGeste.Refuser(lot.Refus);

        var traces = new List<TraceGeste>();
        var parNature = new List<string>();
        foreach (var (s, n, relance, dossiers) in natures)
        {
            var nature = n.Code;
            var reglages = await RelancesRsurv.ReglagesAsync(geste, nature, relance, ct);
            var limite = RelancesRsurv.Limite(reglages.Delai, jour);
            var envoiEdi = n.ParProcessus("EnvoiEdi", RechercheSurveillancesV2.Relance)?.Trim() == "1";
            var courriers = new List<string>();
            var lignesListe = new List<RelancesRsurv.LigneListe>();
            foreach (var d in dossiers)
            {
                // Le dossier : sa designation (DesignationShortAvecCivilite, demande et courrier) et son immatriculation (liste).
                var fiche = await FormaliteOfficeV2.DossierAsync(geste, d.IdDossier, ct);
                string numero = fiche?.Numero ?? d.NumeroGestion, designation = fiche?.AvecCivilite ?? "";
                var immatriculation = await ImmatriculationAsync(geste, d.IdDossier, ct);

                // L'action, la diligence et la relance (Sauvegarder, PROC_RSURV.cs:176-181, 214-222).
                var (arrivee, refusArrivee) = await CreationV2.NumeroAsync(geste, "RA1", jour.Year, ct);
                if (arrivee is null) return IssueGeste.Refuser(refusArrivee!);
                var action = await geste.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = d.IdDossier, ["NumeroArrivee"] = arrivee, ["DateArrivee"] = jour, ["CodeProcessus"] = nature,
                    ["EtatInfo"] = "1", ["EtatAction"] = "2", ["SurNotification"] = false,
                }, ct);
                var diligence = new Dictionary<string, object?>
                {
                    ["DLGRC_ID_ACTRC"] = action, ["DLGRC_ORIGINE_INFO"] = "G", ["DLGRC_NATURE_DILIGENCE"] = nature, ["DLGRC_MOTIF_DILIGENCE"] = "NP",
                    ["DLGRC_ETAT_DILIGENCE"] = "1", ["DLGRC_ETAT_RELANCE"] = "2",
                };
                if (envoiEdi) diligence["DLGRC_ETAT_EDI"] = "1";
                string? valeurAttendue = null;
                if (nature == "SPERT" && d.IdExercice1 is { } n1 && d.IdExercice2 is { } n2)
                    diligence["DLGRC_VALEUR_ATTENDUE"] = valeurAttendue = await RechercheSurveillancesV2.InfosCourrierSpertAsync(geste, n1, n2, ct);
                var idDiligence = await geste.InsererAsync("v2.DILIGENCE_RCS", "DLGRC_ID_DLGRC", diligence, ct);
                await geste.InsererAsync("v2.RELANCE_RCS", "RLCRC_ID_RLCRC", new Dictionary<string, object?>
                {
                    ["RLCRC_ID_DLGRC"] = idDiligence, ["RLCRC_NUM_ORDRE"] = (short)relance, ["RLCRC_AUTEUR"] = "3", ["RLCRC_INTERVENANT"] = "1",
                    ["RLCRC_DATE_RELANCE"] = jour, ["RLCRC_TYPE_RELANCE"] = reglages.Type, ["RLCRC_DATE_LIMITE"] = limite, ["RLCRC_FACTURE"] = false,
                }, ct);

                // La demande du dossier (GenererLesEditionsRelance, :677-686 ; parametres :223-226) et son courrier (:701-745).
                var fille = await RelancesRsurv.DemandeAsync(geste, d.IdDossier, $"Relance {relance} {nature} : {designation}", numero, lot.Id,
                    $"NumRelance={relance};NatureDiligence={nature};IdDiligenceRcs={idDiligence}", action, ct);
                if (fille.Refus is not null) return IssueGeste.Refuser(fille.Refus);
                var destinataire = await DestinataireDossierV2.DestinataireAsync(geste, d.IdDossier, designation, reglages.Destinataire == "D", ct);
                var courrier = await RelancesRsurv.CourrierAsync(geste, fille.Id!.Value, d.IdDossier, destinataire.Designation, nature, reglages, ct);
                if (courrier is not null)
                {
                    courriers.Add(courrier);
                    await DestinataireCourrierAsync(geste, fille.Id!.Value, destinataire, numero, ct);
                    lignesListe.Add(new RelancesRsurv.LigneListe(numero, designation, null, null, immatriculation));
                }
                var details = new Dictionary<string, string>
                {
                    ["Relance"] = $"relance {relance} {nature} du {FormeLigne.Date(jour)}{(limite is { } l ? $", limite {FormeLigne.Date(l)}" : "")}",
                    ["Diligence"] = idDiligence.ToString(CultureInfo.InvariantCulture), ["Arrivee"] = arrivee, ["Demande"] = fille.Numero!,
                    ["Courrier"] = courrier ?? "aucun : pas de paramètre d'édition",
                };
                if (valeurAttendue is not null) details["Valeur attendue"] = valeurAttendue;
                traces.Add(new TraceGeste("dossier", $"le dossier {numero}", d.IdDossier.ToString(CultureInfo.InvariantCulture), "a cree", null, details));
            }
            // La liste Word des dossiers relances de la nature, sur la demande du lot (:812-870).
            var (liste, refusListe) = await RelancesRsurv.ListeDossiersAsync(geste, lot.Id!.Value, lot.Numero!, nature, relance, lignesListe, ct);
            if (refusListe is not null) return IssueGeste.Refuser(refusListe);
            if (liste is not null)
                traces.Add(new TraceGeste("demande", $"la liste des {lignesListe.Count} dossier(s) relancé(s) {nature}", lot.Id!.Value.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new { Demande = lot.Numero, Liste = liste }));
            parNature.Add($"{nature} ({dossiers.Count} dossier{(dossiers.Count > 1 ? "s" : "")} de sa recherche) : "
                          + EcrivainRelancesComptesAnnuels.Message(dossiers.Select(_ => relance), courriers)
                          + (liste is not null ? $" Liste des dossiers relancés dans la file des éditions ({liste})." : ""));
        }
        return IssueGeste.Ecrit($"Lot {lot.Numero} « Relances du groupe {natures[0].S.Groupe} » : {string.Join(" ", parNature)}",
            [.. natures.Select(t => t.S.Nature)], [.. traces]);
    }

    /// <summary>Le destinataire du courrier et le numero de gestion en libelle source (PROC_RSURV.cs:709, 741-742), sur la demande d'edition
    /// que RelancesRsurv.CourrierAsync vient d'ecrire pour la demande fille -- la meme ecriture que la relance SDBE
    /// (EcrivainRelancesBeneficiaires.DestinataireAsync, privee a son ecrivain).</summary>
    private static async Task DestinataireCourrierAsync(GesteEnCours geste, int idFille, DestinataireDossierV2.Destinataire d, string numeroGestion, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        var affectations = new List<string>();
        if (colonnes.Contains("DMNED_DESIGNATION_DESTINATAIRE")) affectations.Add("DMNED_DESIGNATION_DESTINATAIRE = @designation");
        if (colonnes.Contains("DMNED_BLOC_ADRESSE_DESTINATAIRE")) affectations.Add("DMNED_BLOC_ADRESSE_DESTINATAIRE = @bloc");
        if (colonnes.Contains("DMNED_LIBELLE_SOURCE")) affectations.Add("DMNED_LIBELLE_SOURCE = @source");
        if (affectations.Count == 0) return;
        await geste.EcrireAsync($"UPDATE v2.DEMANDE_EDITION SET {string.Join(", ", affectations)} WHERE DMNED_ID_DMND = @fille", ct,
            new SqlParameter("@designation", d.Designation), new SqlParameter("@bloc", d.Bloc), new SqlParameter("@source", numeroGestion),
            new SqlParameter("@fille", idFille));
    }

    // ------------------------------------------------------------ « RADIATIONS D'OFFICE » (PROC_ROFSURV, en tete)

    /// <summary>Une nature a radier : ses codes d'office, son numero de relance (criteres par defaut) et si c'est une mention d'office.</summary>
    private sealed record RadiationNature(Surveillance S, RechercheSurveillancesV2.Nature Nature, int Relance, string CodeMention, string CodeEvenement,
        bool MentionOffice);

    private static bool EstVrai(string? valeur) => valeur?.Trim() is "1" or "true" or "True";

    /// <summary>Les controles d'une nature a radier (en tete), avant toute ecriture ; la nature preparee, ou le refus de sa ligne.</summary>
    private static async Task<(RadiationNature? Nature, string? Refus)> PreparerRadiationAsync(GesteEnCours geste, Surveillance s, CancellationToken ct)
    {
        var n = await RechercheSurveillancesV2.NatureAsync(geste, s.Nature, ct);
        if (n.IndicateursInfogreffe) return (null, RechercheSurveillancesV2.Infogreffe(s.Nature));
        if (s.Nature == "ROSS") return (null, RadiationRoss);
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
                var (f, refusFormalite) = await FormaliteOfficeV2.CreerAsync(geste, new FormaliteOfficeV2.Parametres(idDemande.Value, r.CodeMention,
                    new Dictionary<string, string> { ["[DATE_EFFET]"] = jourTexte, ["[DATE_DISSOLUTION]"] = jourTexte }, processus,
                    r.MentionOffice ? "M" : "R", true, r.CodeEvenement, jour, true, FormaliteOfficeV2.Correspondance.Dossier), d, ct);
                if (f is null) return IssueGeste.Refuser(refusFormalite!);
                var (fin, refusFin) = await FormaliteOfficeV2.FinirRadiationAsync(geste, d, f, r.MentionOffice, numeroDemande!, ct);
                if (fin is null) return IssueGeste.Refuser(refusFin!);
                var (relance, avertissementRelance) = await RelanceRadiationAsync(geste, d, nature, r.Nature.DivergenceBe, ct);
                if (avertissementRelance is not null) avertissements.Add(avertissementRelance);
                var editions = await EditionsRadiationAsync(geste, r, d, idDemande.Value, lettreProcureur, ct);
                lignesListe.Add(new RelancesRsurv.LigneListe(d.Numero, d.AvecCivilite, null, null, await ImmatriculationAsync(geste, d.Id, ct)));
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

    private static async Task<DateTime?> ImmatriculationAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, "SELECT DateImmatriculation FROM rec.DossierRcs WHERE Id = @d", ct, new SqlParameter("@d", idDossier)) as DateTime?;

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
                SELECT g.DLGRC_ID_DLGRC FROM v2.DILIGENCE_RCS AS g JOIN rec.ActionRegistre AS a ON a.Id = g.DLGRC_ID_ACTRC
                WHERE a.IdDossier = @d AND g.DLGRC_NATURE_DILIGENCE = @n AND g.DLGRC_ETAT_DILIGENCE = '1'
                {(recommandee ? "AND EXISTS (SELECT 1 FROM v2.RELANCE_RCS AS x WHERE x.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC AND x.RLCRC_TYPE_RELANCE = 'A')" : "")}
                ORDER BY g.DLGRC_ID_DLGRC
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
                var action = await geste.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = d.Id, ["NumeroArrivee"] = arrivee, ["DateArrivee"] = geste.Maintenant.Date, ["CodeProcessus"] = nature, ["EtatInfo"] = "1",
                    ["EtatAction"] = "2", ["SurNotification"] = false,
                }, ct);
                idDiligence = await geste.InsererAsync("v2.DILIGENCE_RCS", "DLGRC_ID_DLGRC", new Dictionary<string, object?>
                {
                    ["DLGRC_ID_ACTRC"] = action, ["DLGRC_ORIGINE_INFO"] = "G", ["DLGRC_NATURE_DILIGENCE"] = nature, ["DLGRC_MOTIF_DILIGENCE"] = "NP",
                    ["DLGRC_ETAT_DILIGENCE"] = "1", ["DLGRC_ETAT_RELANCE"] = "2",
                }, ct);
                creee = true;
            }
        }
        var relances = Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.RELANCE_RCS WHERE RLCRC_ID_DLGRC = @g", ct,
            new SqlParameter("@g", idDiligence.Value)), CultureInfo.InvariantCulture);
        await geste.InsererAsync("v2.RELANCE_RCS", "RLCRC_ID_RLCRC", new Dictionary<string, object?>
        {
            ["RLCRC_ID_DLGRC"] = idDiligence.Value, ["RLCRC_NUM_ORDRE"] = (short)(relances + 1), ["RLCRC_AUTEUR"] = "4", ["RLCRC_INTERVENANT"] = "1",
            ["RLCRC_DATE_RELANCE"] = geste.Maintenant.Date, ["RLCRC_TYPE_RELANCE"] = "ROF", ["RLCRC_FACTURE"] = false,
        }, ct);
        await geste.EcrireAsync("UPDATE v2.DILIGENCE_RCS SET DLGRC_ETAT_RELANCE = @etat WHERE DLGRC_ID_DLGRC = @g", ct,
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
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.INFO_GREFFE", ct);
        if (!colonnes.Contains("CIVILITE_TGI") || !colonnes.Contains("NOM_TGI") || !colonnes.Contains("ADRESSE_TGI"))
            return new DestinataireDossierV2.Destinataire(" de la République. Tribunal Judiciaire de ", "");
        await using var r = await geste.LireAsync("SELECT TOP (1) CIVILITE_TGI, NOM_TGI, ADRESSE_TGI FROM v2.INFO_GREFFE", ct);
        if (!await r.ReadAsync(ct)) return new DestinataireDossierV2.Destinataire(" de la République. Tribunal Judiciaire de ", "");
        var civilite = FormeLigne.Texte(r, "CIVILITE_TGI") switch { "MR" => "Monsieur le Procureur", "MME" => "Madame la Procureure", var c => c };
        return new DestinataireDossierV2.Destinataire($"{civilite} de la République. Tribunal Judiciaire de {FormeLigne.Texte(r, "NOM_TGI")}",
            FormeLigne.Texte(r, "ADRESSE_TGI"));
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
