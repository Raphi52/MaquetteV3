namespace RigV3.Serveur.Import;

/// <summary>
/// LES DEMANDES DU GUICHET (lot 19 du plan-ed72ac5b, 25/12/2026) : la demande, ce qu'elle concerne, la demande dont elle est nee et celle qui la bloque, les moyens d'arrivee.
/// Base/migrations/RCS-014_demandes.sql ; modele-cible.md § 4.6 ; explique : docs/reconstruction/modele-v3/guichet.md.
///
/// CE QU'UNE DEMANDE CONCERNE etait dit a trois endroits, sans controle :
///   - six colonnes de DEMANDE (dossier, action, seconde action, surete, formalite d'endettement) : un objet principal chacune ;
///   - DMND_ID_AUTRE : une table differente selon le traitement. Rien dans RIG v2 ne dit laquelle ; mesure traitement par traitement (<see cref="Autre"/>) ;
///   - DOSSIER_DEMANDE : un code de sequenceur et une valeur EN TEXTE (« 2J », « 158204 »). La table visee est celle que DICO_CHEMIN donne a la racine de ce code.
/// Chaque ligne de rcs.DemandeObjet a sa colonne, et sa cle des que la table visee est au modele neuf.
///
/// Mesure sur RIG_DEV entier le 25/12/2026 (lecture seule) : 5 084 090 demandes ; 584 numeros portes par plusieurs demandes ; 2 demandes dans un etat que RIG v2 n'a pas (C en 2002, D en 2024) ;
/// 3 128 000 lignes de DOSSIER_DEMANDE, 36 codes ; 163 264 demandes nees d'une autre, 14 188 bloquees par une autre ou l'ayant ete, aucune par elle-meme.
/// </summary>
public sealed class ReglesDemandes : IReglesImport
{
    private const string Demande = "DEMANDE", Cle = "DMND_ID_DMND", Dossier = "DOSSIER_DEMANDE", Code = "DSSDM_CODE_SEQUENCEUR", Valeur = "DSSDM_VALEUR_SEQUENCEUR",
        DossierV2 = "DOSSIER_RCS", NonInscritV2 = "NON_INSCRIT", Disparu = "l'objet a disparu de RIG v2 : la demande ne mene plus a rien";

    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables =>
    [
        Demandes.Arrivees.Regle(), LesDemandes,
        Principal("Dossier", "Dossier", "Principal", "IdDossier", "DMND_ID_DSRCS", "DOSSIER_RCS", "DSSRC_ID_DSRCS", DossierV2),
        Principal("Action", "Action", "Principal", "IdAction", "DMND_ID_ACTRC", "ACTION_RCS", "ACTRC_ID_ACTRC", null),
        Principal("ActionSecondaire", "Action", "Secondaire", "IdAction", "DMND_ID_ACTION_2", "ACTION_RCS", "ACTRC_ID_ACTRC", null),
        Principal("Surete", "Surete", "Principal", "IdSurete", "DMND_ID_INSCR", "INSCRIPTION", "INEDT_ID_INSCR", null),
        Principal("Formalite", "FormaliteSurete", "Principal", "IdFormaliteSurete", "DMND_ID_FMEDT", "FORMALITE_ENDETTEMENT", "FMEDT_ID_FMEDT", "FORMALITE_ENDETTEMENT"),
        LesAutres, LesDossiersDemande,
        Lien("Mere", "Fille", "DMND_ID_DMND_MERE"), Lien("Inhibitrice", "Bloquante", "DMND_ID_DMND_INHIBITRICE"),
    ];

    /// <summary>Une valeur que la regle calcule : <paramref name="motif"/>, et son expression SQL (V2).</summary>
    private static ColonneReprise De(string v3, string motif, string expression) => new("", v3, new Conversion(motif, expression) { Vides = "1 = 1" });

    // ------------------------------------------------------------------------------------------------ La demande

    /// <summary>Le demandeur : une ligne d'EXPRIMER par demande au plus, 1 513 145 dans RIG_DEV le 29/12/2026, toutes avec leur demande et leur client.</summary>
    private static readonly TableFondue Demandeur = new("EXPRIMER", "X_EXPRM_ID_DMND", "X_EXPRM_ID_DMND = DMND_ID_DMND")
    {
        Ecartees = EcartsDeListe.Ecarter("X_EXPRM_",
            ("le nom et l'adresse du demandeur, saisis a la main avant 2003 (58 738 lignes, aucune depuis) et qu'aucun ecran ne lit : ils restent dans l'archive, le client et le courrier disent les leurs",
                "DESIGNATION COMPLEMENT_DESIGNATION CIVILITE NOM PRENOM NUM_VOIE COMPLEMENT_NO TYPE_VOIE SUITE_ADRESSE BOITE_POSTALE CODE_POSTAL LOCALITE_POSTALE CEDEX DIVISION_TERRIT PAYS ADRESSE_ID LIGNE_ADRESSE TYPE_ADRESSE"),
            ("la sorte de demandeur, que sa fiche de client dit, et qu'aucun ecran ne lit ici", "APAR_ID TYPE_INTERVENANT TYPE_CLI_DIVERS CATEGORIE_CLIENT")),
    };

    private static TableImport LesDemandes => ReglesPersonnes.Regle("rcs.Demande", null, new OrigineV2(Demande, Cle,
        [
            new(Cle, "Id"), new("DMND_NUM_DEMANDE", "NumeroDemande"), new("DMND_ID_ARRV", "IdArrivee"), new("DMND_ID_AFFRE", "IdAffaire"), new("DMND_ID_CTGR", "IdTypeDemande"), new("DMND_CODE_PROSS", "CodeFonction"),
            new("DMND_ETAT_DEMANDE", "Etat", new Conversion("un etat que RIG v2 n'a pas dans sa liste : validee si elle a sa date de validation, sinon supprimee (RIG v2 ne la montre nulle part)",
                "CASE WHEN {0} IN ('A', 'Q', 'I', 'N', 'W', 'V', 'T', 'O', 'R', 'X') THEN {0} WHEN DMND_DATE_VALIDATION IS NOT NULL THEN 'V' ELSE 'X' END")),
            new("DMND_EN_COURS", "EstEnCours"), new("DMND_INHIBEE", "EstBloquee"), new("DMND_TEXTE_INHIBITEUR", "MotifBlocage"), new("DMND_NOM", "Nom"), new("DMND_NUM_INDICATIF", "NumeroIndicatif"),
            new("DMND_LES_NUMEROS", "Numeros"), new("DMND_NUM_LIAISON", "NumeroLiaison"), new("DMND_LIBELLE", "Libelle"), new("DMND_LIBELLE_ECRAN", "LibelleEcran"), new("DMND_ID_UTLST", "IdCompte"),
            new("DMND_NOM_UTILISATEUR", "NomAgent"), new("DMND_ID_CLIENT_EXPEDITION", "IdClientExpedition", Clients.SiConnu("exp", "le client, si RIG v2 l'a encore")),
            new("", "IdClient", new Conversion("son client (EXPRIMER), si RIG v2 l'a encore", "CASE WHEN cli.Id IS NOT NULL THEN X_EXPRM_ID_CLIEN END")), new("", "ReferenceClient", new Conversion("sa reference (EXPRIMER)", "NULLIF(X_EXPRM_REFERENCES, '')")),
            new("", "AttentionClient", new Conversion("à l'attention de (EXPRIMER)", "NULLIF(X_EXPRM_ALATTENTION, '')")),
            new("DMND_ARRIVEE_SAISIE", "EstArriveeSaisie"), new("DMND_EDITION", "EstEditee"),
            new("DMND_FACTURE", "EstFacturee"), new("DMND_TEXTE_PARAMETRE", "Parametre"), new("DMND_INTERROMPU", "SaisieInterrompue"), new("DMND_DATE_CREATION", "CreeLe"),
            new("DMND_DATE_MODIFICATION", "ModifieeLe"), new("DMND_DATE_VALIDATION", "ValideeLe"),
            new("", "EstRecueParEchange", new Conversion("un fichier recu la porte (EDI_DOSSIER)", "CAST(CASE WHEN recue.Id IS NULL THEN 0 ELSE 1 END AS bit)")),
        ])
        {
            Jointure = $"LEFT JOIN dbo.EXPRIMER ON X_EXPRM_ID_DMND = DMND_ID_DMND {Clients.ClientConnu("X_EXPRM_ID_CLIEN")} {Clients.ClientConnu("DMND_ID_CLIENT_EXPEDITION", "exp")} " +
                       "LEFT JOIN (SELECT DISTINCT EDIDO_ID_DMND AS Id FROM dbo.EDI_DOSSIER) AS recue ON recue.Id = DMND_ID_DMND", Jointes = [Demandeur],
            ColonnesEcartees = EcartsDeListe.Ecarter("DMND_",
                ("ou en etait l'ecran de RIG v2 (son curseur, son moteur) : la V3 l'ecrivait sans le relire", "FOCUS ETAT_PROSS"),
                ("l'adresse du dossier ce jour-la, que la V3 ecrivait sans la relire : l'adresse envoyee est sur le courrier", "ID_ADRBS"),
                ("code du partenaire d'une demande recue (17 134 sur 5 084 090), qu'aucun ecran ne lit : l'echange recu le porte", "CODE_PARTENAIRE")),
        }, ("IdCompte", null), ("IdClient", null), ("IdClientExpedition", null))
        with { Numeros = [new("NumeroDemande", $"SELECT DMND_NUM_DEMANDE FROM dbo.{Demande}")] };

    // ------------------------------------------------------------------------------------------------ Ce qu'elle concerne

    /// <summary>Un objet que la demande nomme dans une colonne a elle. Une cle que RIG v2 ne gardait pas (la seconde action, la formalite) vise parfois une ligne effacee.</summary>
    private static TableImport Principal(string etiquette, string nature, string role, string colonne, string v2, string visee, string cleVisee, string? tableVisee)
        => ReglesPersonnes.Regle("rcs.DemandeObjet", $"{Demande}:{etiquette}", new OrigineV2(Demande, Cle,
            [new(Cle, "IdDemande"), new("", "Nature", Conversion.Constante(nature)), new("", "Role", Conversion.Constante(role)), new(v2, colonne)])
            {
                Jointure = $"LEFT JOIN (SELECT vis.{cleVisee} AS Id FROM dbo.{visee} AS vis) AS vise ON vise.Id = {v2}",
                Filtre = $"{v2} IS NOT NULL", EstComplement = true, Ecartees = [new("vise.Id IS NULL", Disparu)],
            }, ("IdDemande", null), (colonne, tableVisee));

    /// <summary>Les traitements dont DMND_ID_AUTRE est une entreprise : les courriers, les requisitions, les commandes du site. Mesure : 99,8 % de leurs valeurs sont une fiche ENTREPRISE.</summary>
    private const string DEntreprise = "'LPLURI', 'REQUI', 'LET', 'MAP', 'BOAP', 'XENTREP', 'CNIRC', 'CMD_WEB'";

    /// <summary>Ceux dont il est la demande qu'ils corrigent ou reprennent (94 a 100 % sont une demande ; 53 % pour XDEMANDE, dont les autres ont ete effacees).</summary>
    private const string DeDemande = "'XACTION', 'XDEMANDE', 'MDEMANDE', 'REPRIPM', 'REPRIPM2', 'REPRIPP', 'REPRIAC', 'XDAS', 'XDCA', 'RDAS', 'RDCA'";

    /// <summary>Ce que DMND_ID_AUTRE est, ligne par ligne : un non-inscrit quand la demande porte aussi SON numero (« 2026NI00186 »), sinon ce que dit le traitement. Null : rien que la V3 lise.</summary>
    private const string Autre = $"""
        CASE WHEN nin.NINSC_ID_NINSC IS NOT NULL THEN 'NonInscrit' WHEN DMND_CODE_PROSS IN ({DEntreprise}) AND ent.ENTRP_ID_RPRTR IS NOT NULL THEN 'Entreprise'
             WHEN DMND_CODE_PROSS IN ({DeDemande}) AND dem.Id IS NOT NULL THEN 'Demande' WHEN DMND_CODE_PROSS = 'CJRECT' AND cas.CSRJD_ID_CSRJD IS NOT NULL THEN 'DemandeCasier' END
        """;

    /// <summary>Les tables que DMND_ID_AUTRE peut viser, chacune par sa cle : une ligne au plus.</summary>
    private const string JointuresAutre = $"""
        LEFT JOIN dbo.{NonInscritV2} AS nin ON nin.NINSC_ID_NINSC = DMND_ID_AUTRE AND nin.NINSC_NUM_NON_INSCRIT = DMND_NUM_INDICATIF
        LEFT JOIN dbo.ENTREPRISE AS ent ON ent.ENTRP_ID_RPRTR = DMND_ID_AUTRE LEFT JOIN dbo.CASIER_JUDICIAIRE AS cas ON cas.CSRJD_ID_CSRJD = DMND_ID_AUTRE
        LEFT JOIN (SELECT vis.{Cle} AS Id FROM dbo.{Demande} AS vis) AS dem ON dem.Id = DMND_ID_AUTRE
        """;

    private static ColonneReprise SiAutre(string nature, string colonne, string? table = null)
        => De(colonne, $"DMND_ID_AUTRE, quand il est : {nature}", $"CASE WHEN {Autre} = '{nature}' THEN {(table is null ? "DMND_ID_AUTRE" : $"CONCAT(N'{table}|', DMND_ID_AUTRE)")} END");

    private static TableImport LesAutres => ReglesPersonnes.Regle("rcs.DemandeObjet", $"{Demande}:Autre", new OrigineV2(Demande, Cle,
        [
            new(Cle, "IdDemande"), new("", "Role", Conversion.Constante("Principal")), new("DMND_ID_AUTRE", "Nature", new Conversion("ce que « autre » vise, d'apres le traitement", $"CAST({Autre} AS nvarchar(16))")),
            SiAutre("NonInscrit", "IdDossier", NonInscritV2), SiAutre("Entreprise", "IdIdentite"), SiAutre("Demande", "IdDemandeVisee"), SiAutre("DemandeCasier", "IdDemandeCasier"),
        ])
        {
            Jointure = JointuresAutre, Filtre = "DMND_ID_AUTRE IS NOT NULL", EstComplement = true,
            Ecartees =
            [
                new($"{Autre} IS NULL AND DMND_CODE_PROSS IN ({DEntreprise}, {DeDemande}, 'CJRECT')", Disparu),
                new("DMND_CODE_PROSS = 'ARRIVEE' AND nin.NINSC_ID_NINSC IS NULL", "l'affaire du pli : ses demandes la portent toutes, aucun ecran ne la lit ici"),
                new("DMND_CODE_PROSS = 'PARAPH' AND nin.NINSC_ID_NINSC IS NULL", "le livre paraphe, qui dit lui-meme sa demande (rcs.Paraphe.IdDemande, lot 9)"),
                new("DMND_CODE_PROSS IN ('REGR', 'LRAR', 'MANDAT_CLI', 'INPI', 'NPAI', 'RETIQ1', 'LNSIREN', 'TRCJ') AND nin.NINSC_ID_NINSC IS NULL",
                    "une COLLECTION, la liste de travail que le moteur d'impression de RIG v2 fabriquait pour lui (archivee, modele-cible.tsv)"),
                new($"{Autre} IS NULL", "ce que « autre » vise n'est dit nulle part dans RIG v2, et aucun ecran de la V3 ne le lit pour ce traitement"),
            ],
        }, ("IdDemande", null), ("IdDossier", LienImport.SelonLaLigne), ("IdIdentite", "ENTREPRISE"), ("IdDemandeVisee", null), ("IdDemandeCasier", null));

    // ------------------------------------------------------------------------------------------------ DOSSIER_DEMANDE : un code, une valeur

    /// <summary>Un code de sequenceur : l'objet qu'il designe, sa colonne, la table de RIG v2 et sa cle. <paramref name="Redite"/> : la colonne de DEMANDE qui dit deja le meme objet.</summary>
    private sealed record Sequenceur(string Code, string Nature, string Colonne, string TableV2, string CleV2, string? Redite = null, bool SelonLaLigne = false);

    private static readonly Sequenceur[] Sequenceurs =
    [
        new("2J", "Instance", "IdInstance", "INSTANCE", "INSTN_ID_INSTN"), new("2P", "Procedure", "IdProcedure", "PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL"), new("2R", "Prevention", "IdPrevention", "PREVENTION", "PREVE_ID_PREVE"),
        new("2V", "Evenement", "IdEvenement", "EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR"), new("2W", "Decision", "IdDecision", "DECISION_JUDICIAIRE", "DCJDC_ID_DCJDC"),
        new("DECISION_JUD", "Instance", "IdInstance", "INSTANCE", "INSTN_ID_INSTN"), new("2F", "Mesure", "IdMesure", "MESURE", "MSINS_ID_MSINS"), new("2D", "DepotProcedure", "IdDepotProcedure", "DEPOT_PC", "DPTPC_ID_DPTPC"),
        new("2C", "AnnonceBodacc", "IdAnnonceBodacc", "BODACC", "BDCCR_ID_BDCRC"), new("2U", "AnnonceJournal", "IdAnnonceJournal", "PUBLICITE", "PBLCT_ID_PBLCT"), new("2I", "Enrolement", "IdEnrolement", "DEMAT_RPJC_ENR", "RPJCE_ID_RPJCE"),
        new("3E", "InscriptionRecue", "IdInscriptionRecue", "EDI_IM_INSCRIPTION", "IMINS_ID_IMINS"), new("5E", "Encaissement", "IdEncaissement", "ENCAISSEMENT", "ENCMT_ID_ENCMT"),
        new("R", "Dossier", "IdDossier", DossierV2, "DSSRC_ID_DSRCS", "DMND_ID_DSRCS", SelonLaLigne: true), new("N", "NonInscrit", "IdDossier", NonInscritV2, "NINSC_ID_NINSC", "DMND_ID_AUTRE", SelonLaLigne: true),
        new("W", "Action", "IdAction", "ACTION_RCS", "ACTRC_ID_ACTRC", "DMND_ID_ACTRC"), new("E", "Surete", "IdSurete", "INSCRIPTION", "INEDT_ID_INSCR", "DMND_ID_INSCR"), new("G", "Entreprise", "IdIdentite", "ENTREPRISE", "ENTRP_ID_RPRTR", "DMND_ID_AUTRE"),
        new("J", "DemandeCasier", "IdDemandeCasier", "CASIER_JUDICIAIRE", "CSRJD_ID_CSRJD", "DMND_ID_AUTRE"), new("T", "Demande", "IdDemandeVisee", Demande, Cle, "DMND_ID_AUTRE"),
    ];

    private const string Entier = $"TRY_CONVERT(int, {Valeur})";

    /// <summary>La colonne d'une sorte d'objet : la valeur, pour les codes qui la designent.</summary>
    private static ColonneReprise Objet(IGrouping<string, Sequenceur> g)
        => De(g.Key, $"la valeur des codes {string.Join(", ", g.Select(s => s.Code))}, en nombre",
            $"CASE {string.Join(" ", g.Select(s => $"WHEN {Code} = '{s.Code}' THEN {(s.SelonLaLigne ? $"CONCAT(N'{s.TableV2}|', {Entier})" : Entier)}"))} END");

    private static TableImport LesDossiersDemande => ReglesPersonnes.Regle("rcs.DemandeObjet", Dossier, new OrigineV2(Dossier, "DSSDM_ID_DSSDM",
        [
            new("DSSDM_ID_DSSDM", "Id"), new("DSSDM_ID_DMND", "IdDemande"),
            new(Code, "Nature", new Conversion("ce que le code de sequenceur designe (DICO_CHEMIN)", $"CAST(CASE {{0}} {string.Join(" ", Sequenceurs.Select(s => $"WHEN '{s.Code}' THEN '{s.Nature}'"))} END AS nvarchar(16))")),
            De("Role", "principal si aucune colonne de la demande ne dit cette sorte d'objet, sinon cite par ses editions",
                $"CASE WHEN {Code} IN ({string.Join(", ", Sequenceurs.Where(s => s.Redite is not null).Select(s => $"'{s.Code}'"))}) THEN N'Cite' ELSE N'Principal' END"),
            .. Sequenceurs.GroupBy(s => s.Colonne).Select(Objet),
        ])
        {
            // L'objet de chaque code, s'il existe encore : une jointure par table (un filtre qui les lirait serait recopie dans chaque controle, ImportCheck).
            Jointure = $"JOIN (SELECT vue.{Cle} AS Id, vue.DMND_ID_DSRCS, vue.DMND_ID_ACTRC, vue.DMND_ID_INSCR, vue.DMND_ID_AUTRE FROM dbo.{Demande} AS vue) AS sademande ON sademande.Id = DSSDM_ID_DMND "
                + $"LEFT JOIN (SELECT DISTINCT dit.DSSDM_ID_DMND AS Id FROM dbo.{Dossier} AS dit WHERE dit.{Code} = '2J') AS instancedite ON instancedite.Id = DSSDM_ID_DMND "
                + string.Join(" ", Sequenceurs.Select(s => $"LEFT JOIN (SELECT vis.{s.CleV2} AS Id FROM dbo.{s.TableV2} AS vis) AS vise{s.Code} ON {Code} = '{s.Code}' AND vise{s.Code}.Id = {Entier}")),
            Ecartees =
            [
                // DECISION_JUD dit l'INSTANCE de la decision envoyee (LDEC), malgre son nom : 306 valeurs sur 306 sont l'instance de l'affaire de la demande, aucune n'en est une decision (RIG_DEV, 25/12/2026).
                new($"{Code} = 'DECISION_JUD' AND instancedite.Id IS NOT NULL", "la meme demande dit deja son instance (2J)"),
                // L'objet que la demande nomme deja dans sa colonne.
                new(string.Join(" OR ", Sequenceurs.Where(s => s.Redite is not null).Select(s => $"{Code} = '{s.Code}' AND {Entier} = {s.Redite}")), "la demande nomme deja cet objet dans sa colonne"),
                new(string.Join(" OR ", Sequenceurs.Select(s => $"{Code} = '{s.Code}' AND vise{s.Code}.Id IS NULL")), Disparu),
                new($"{Code} IN ('C', 'S', 'D', '8J')", "une collection, une selection, une surveillance ou un modele : listes de travail de RIG v2, archivees (modele-cible.tsv)"),
                new($"{Code} IN ('2B', 'Y')", "l'affaire ou l'arrivee du pli : ses demandes les portent"),
                new($"{Code} = 'P'", "le livre paraphe, qui dit lui-meme sa demande (rcs.Paraphe.IdDemande, lot 9)"),
                new($"{Code} = 'V'", "un avis de l'INSEE d'avant 2009 : aucun ecran de la V3 ne va de la demande a son avis"),
                new($"{Code} NOT IN ({string.Join(", ", Sequenceurs.Select(s => $"'{s.Code}'"))})", "mandataire, juge, audience... : aucune edition ni aucun ecran de la V3 ne va de la demande a cet objet"),
            ],
            ColonnesEcartees = [new(Valeur, "la valeur en texte, devenue la cle de l'objet (la colonne de sa sorte)", ColonneEcartee.Toutes)],
        }, ("IdDemande", null), ("IdEncaissement", null), ("IdDossier", LienImport.SelonLaLigne), ("IdAction", null), ("IdSurete", null), ("IdIdentite", "ENTREPRISE"), ("IdDemandeCasier", null), ("IdDemandeVisee", null),
        ("IdProcedure", null), ("IdPrevention", null), ("IdMesure", null), ("IdEvenement", null), ("IdInstance", null), ("IdDecision", null), ("IdAnnonceBodacc", "BODACC"), ("IdAnnonceJournal", "PUBLICITE"), ("IdInscriptionRecue", null), ("IdEnrolement", DepotsDemat.DesEnrolements.V2));

    // ------------------------------------------------------------------------------------------------ Une demande et une autre

    private static TableImport Lien(string etiquette, string nature, string v2) => ReglesPersonnes.Regle("rcs.LienDemande", $"{Demande}:{etiquette}", new OrigineV2(Demande, Cle,
        [new(Cle, "IdDemande"), new(v2, "IdDemandeOrigine"), new("", "Nature", Conversion.Constante(nature))]) { Filtre = $"{v2} IS NOT NULL", EstComplement = true }, ("IdDemande", null), ("IdDemandeOrigine", null));

    /// <summary>Le code de sequenceur d'une sorte d'objet, et sa colonne : ce qu'un modele d'edition de RIG v2 demande encore par son code (FluxModelesHtml).</summary>
    public static IEnumerable<(string Code, string Nature, string Colonne)> CodesDesObjets => Sequenceurs.Where(s => s.Code != "DECISION_JUD").Select(s => (s.Code, s.Nature, s.Colonne));
}

/// <summary>
/// CE QUE LE CODE LIT DES DEMANDES, sous les noms de RIG v2 : un SQL de RIG v2 range en donnee (requete metier, surveillance) nomme DEMANDE et DOSSIER_DEMANDE. L'import, lui, ecrit les tables
/// (<see cref="ReglesDemandes"/>) ; la demande se lit avec ses objets dans rcs.DemandeLiee.
/// </summary>
public static class Demandes
{
    internal static readonly Registre.Table Arrivees = new("MODE_ARRIVEE", "ModeArrivee", "R_MODEARRIVE_VALEUR",
    [
        ("R_MODEARRIVE_VALEUR", "Code"), ("R_MODEARRIVE_LIBELLE_ECRAN", "Libelle"), ("R_MODEARRIVE_ABREGE_EDIT", "LibelleAbrege"), ("R_MODEARRIVE_SIMPLIFIE_EDIT", "LibelleEdition"),
        ("R_MODEARRIVE_DEVELOPPE_EDIT", "LibelleDeveloppe"), ("R_MODEARRIVE_UTILISABLE_SAISIE", "EstActif"), ("R_MODEARRIVE_INFOGREFFE", "CodeInfogreffe"),
    ])
    {
        EstListe = true, HorsListe = new([new("ARRIVEE", "ARRV_MODE_ARRIVEE", "ARRV_MODE_ARRIVEE <> ''")]),
        Ecartees = EcartsDeListe.Ecarter("R_MODEARRIVE_",
            (EcartsDeListe.AncienCode, "ISO SYNONYME AMITEL AGORA GAGI PARIS"), (EcartsDeListe.AideSaisie, "AIDE_LIGNE CONSIGNES REC_FREQEXPERT REC_AUTH REC_STOP REC_NIV EMI_FREQEXPERT EMI_AUTH EMI_STOP"),
            (EcartsDeListe.FormeEdition, "EXHAUSTIF_EDIT"), (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIF AUTEUR_MODIF DATE_DESACTIVATIO ETAT")),
    };

    private static readonly Registre.Table Demande = new("DEMANDE", "DemandeLiee", "DMND_ID_DMND",
    [
        ("DMND_ID_DMND", "Id"), ("DMND_NUM_DEMANDE", "NumeroDemande"), ("DMND_ID_ARRV", "IdArrivee"), ("DMND_ID_AFFRE", "IdAffaire"), ("DMND_ID_CTGR", "IdTypeDemande"), ("DMND_CODE_PROSS", "CodeFonction"),
        ("DMND_ETAT_DEMANDE", "Etat"), ("DMND_EN_COURS", "EstEnCours"), ("DMND_INHIBEE", "EstBloquee"), ("DMND_TEXTE_INHIBITEUR", "MotifBlocage"), ("DMND_NOM", "Nom"), ("DMND_NUM_INDICATIF", "NumeroIndicatif"),
        ("DMND_LES_NUMEROS", "Numeros"), ("DMND_NUM_LIAISON", "NumeroLiaison"), ("DMND_LIBELLE", "Libelle"), ("DMND_LIBELLE_ECRAN", "LibelleEcran"), ("DMND_NOM_UTILISATEUR", "NomAgent"),
        ("DMND_ID_CLIENT_EXPEDITION", "IdClientExpedition"), ("DMND_ARRIVEE_SAISIE", "EstArriveeSaisie"), ("DMND_EDITION", "EstEditee"), ("DMND_FACTURE", "EstFacturee"), ("DMND_TEXTE_PARAMETRE", "Parametre"),
        ("DMND_INTERROMPU", "SaisieInterrompue"), ("DMND_DATE_CREATION", "CreeLe"), ("DMND_DATE_MODIFICATION", "ModifieeLe"), ("DMND_DATE_VALIDATION", "ValideeLe"),
        ("DMND_ID_DSRCS", "IdDossier"), ("DMND_ID_ACTRC", "IdAction"), ("DMND_ID_ACTION_2", "IdActionSecondaire"), ("DMND_ID_INSCR", "IdSurete"), ("DMND_ID_FMEDT", "IdFormaliteSurete"),
        ("DMND_ID_DMND_MERE", "IdDemandeMere"), ("DMND_ID_DMND_INHIBITRICE", "IdDemandeBloquante"),
    ])
    {
        Rendues = new()
        {
            ["DMND_ID_UTLST"] = "(SELECT cpt.IdV2 FROM soc.Compte AS cpt WHERE cpt.Id = f.IdCompte)",
            ["DMND_ID_AUTRE"] = "COALESCE((SELECT nin.NumeroNonInscrit FROM rcs.Dossier AS nin WHERE nin.Id = f.IdNonInscrit), f.IdEntreprise, f.IdDemandeVisee, f.IdDemandeCasier)",
        },
    };

    private static readonly Registre.Table Objet = new("DOSSIER_DEMANDE", "DemandeObjet", "DSSDM_ID_DSSDM", [("DSSDM_ID_DSSDM", "Id"), ("DSSDM_ID_DMND", "IdDemande")])
    {
        Rendues = new()
        {
            ["DSSDM_CODE_SEQUENCEUR"] = $"CASE f.Nature {string.Join(" ", ReglesDemandes.CodesDesObjets.Select(c => $"WHEN N'{c.Nature}' THEN N'{c.Code}'"))} END",
            ["DSSDM_VALEUR_SEQUENCEUR"] = $"CONVERT(nvarchar(100), COALESCE({string.Join(", ", ReglesDemandes.CodesDesObjets.Select(c => c.Colonne).Distinct().Select(c => "f." + c))}))",
        },
        Filtre = "f.Role <> N'Secondaire' AND f.Nature <> N'FormaliteSurete'",
    };

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Registre.Table[] Tables = [Demande, Objet, Arrivees];
}
