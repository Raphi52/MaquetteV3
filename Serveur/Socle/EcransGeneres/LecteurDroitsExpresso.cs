using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Droits Expresso » (PROC_GESTDROITSEXP) : les comptes du greffe et, sur la fiche d'un compte, les menus d'Expresso qu'il a, un par case,
/// rangés par onglet. Mode d'emploi : LecteurEcran.cs ; Valider : EcrivainDroitsExpresso.cs. Lot 15 du plan-0b5d53ce (04/12/2026, conv-2364),
/// Expresso 1/6 (le paramétrage, « droits » compris : décision du chef, msg-e4a30595).
///
/// SOURCE (ancien RIG) : l'outil DROITS d'Expresso (« Gestion des droits », fonction GESTDROITSEXP de PROCESSUS_ET_FONCTIONALITE ; frmLeft.frm
/// ouvre frmDroitsGestion), Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmDroitsGestion.frm :
///   - ChargerListeUtilisateurs (:695-742) : les comptes, « ORDER BY UTLST_LOGIN », filtrés par cboStatut (Actifs par défaut, Form_Load :683 ;
///     Inactifs, Tous) et par chkGreffe / chkAmitel (UTLST_ISAMITEL, chkGreffe coché par défaut :685) ;
///   - CmdCharger_Click (:379-431) : la liste de TOUS les menus (« SELECT * FROM EXPRESSO_MENU ORDER BY EXPME_ID_EXPON, EXPME_ID_EXPME »), cochés
///     quand le compte a la ligne EXPRESSO_DROITS du menu.
/// LA V3 : EXPRESSO_MENU et EXPRESSO_DROITS ne sont pas recopiées en v2.* ; la reprise SOC-002 les a traduites (RepriseDroits.cs) en droits
/// DIRECTS du compte, soc.CompteFonction origine « comptabilite », sur la fonction au nom du menu (EXPME_CLE) ou à son ancien nom
/// (RepriseDroits.AnciensNomsDeMenu : DROITS -> GESTDROITSEXP...) ; la recopie les réécrit dans EXPRESSO_DROITS (DroitsRecopies.cs, étape 5).
/// Les menus sont donc le catalogue ci-dessous, lu dans RIG_DEV (EXPRESSO_MENU joint à EXPRESSO_ONGLET, le 04/12/2026 : 93 menus, 14 onglets) ;
/// une case est cochée quand le compte a le droit direct de comptabilité sur la fonction du menu. Une case est modifiable quand cette fonction
/// existe dans la base du greffe (soc.Fonction) et passe par les menus (pas FONCVB6) ; les menus sans fonction dans RIG v2 (ENCAISSRECH,
/// BODACC : aucune ligne PROCESSUS_ET_FONCTIONALITE) se lisent sans s'écrire : soc.CompteFonction ne tient qu'une fonction connue.
/// GROUPES : « Comptes du greffe » (UTLST_ISAMITEL = 0), « Comptes Amitel ». REGLE D'ETAT : un compte désactivé -> EnCours « Désactivé » ; sinon
/// au moins un menu -> Validee « Avec droits Expresso », aucun -> AFaire « Sans droit Expresso ». LireAsync : les comptes actifs du greffe,
/// comme la fenêtre de la V2 à son ouverture ; la recherche (texte : compte, nom ou prénom ; critères Statut et Comptes) ouvre les autres.
/// </summary>
internal sealed class LecteurDroitsExpresso : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_GESTDROITSEXP";

    internal const string CritereStatut = "Statut", CritereComptes = "Comptes";
    internal const string SectionCompte = "Compte", SectionCopie = "Copie", ChampCopie = "Copier les droits du compte";
    internal const string GroupeGreffe = "Comptes du greffe", GroupeAmitel = "Comptes Amitel";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereStatut, CritereComptes];

    /// <summary>Un menu d'Expresso (EXPRESSO_MENU de RIG_DEV) : son identifiant, sa clé (EXPME_CLE), son libellé et son onglet (EXPON_LIBELLE).</summary>
    internal sealed record MenuExpresso(int Id, string Cle, string Libelle, string Onglet)
    {
        /// <summary>La fonction de la V3 qui porte le menu : sa clé, ou la fonction nouvelle de son ancien nom (Utilisateur.cs:329-336).</summary>
        public string Fonction => AnciensNoms.GetValueOrDefault(Cle) ?? Cle;

        /// <summary>Le détail du droit, comme la reprise l'écrit (RepriseDroits.cs) : « menu GESTCOMM », « menu DROITS (ancien nom) ».</summary>
        public string Detail => AnciensNoms.ContainsKey(Cle) ? $"menu {Cle} (ancien nom)" : $"menu {Cle}";
    }

    private static readonly Dictionary<string, string> AnciensNoms =
        RepriseDroits.AnciensNomsDeMenu.ToDictionary(p => p.Value, p => p.Key, StringComparer.Ordinal);

    /// <summary>Les menus d'Expresso, dans l'ordre de la fenêtre (EXPME_ID_EXPON, EXPME_ID_EXPME), lus dans RIG_DEV le 04/12/2026.</summary>
    internal static readonly MenuExpresso[] Menus =
    [
        new(1, "GESTCOMM", "Gestion commerciale", "Gestion commerciale"),
        new(2, "CLIRELEVERAPIDELR", "Relevé rapide d'un compte", "Gestion commerciale"),
        new(3, "CLIPROVILR", "Provisionner un compte", "Gestion commerciale"),
        new(4, "JCAISSELR", "Journal de caisse", "Gestion commerciale"),
        new(5, "SOLDEMULTIFACT", "Solde de plusieurs factures", "Gestion commerciale"),
        new(6, "JCAISSE", "Journal de caisse", "Trait. journaliers"),
        new(7, "JVENTE", "Journal de vente", "Trait. journaliers"),
        new(8, "FIGEAGE", "Figer les écritures", "Trait. journaliers"),
        new(9, "BORDEREAU", "Remise en banque générale", "Trait. journaliers"),
        new(10, "REMBANQ", "Remise en banque détaillée", "Trait. journaliers"),
        new(11, "SUIVIENCAISS", "Suivi des encaissements", "Trait. journaliers"),
        new(93, "ENCAISSRECH", "Recherche d'encaissements", "Trait. journaliers"),
        new(12, "RELCPTEPC", "Comptes PC", "Procédures collectives"),
        new(13, "CPTEMANDATAIRE", "Comptes Tiers payeur", "Procédures collectives"),
        new(14, "PAYEURCHANGE", "Gestion de l'affectation (écritures déjà créées)", "Procédures collectives"),
        new(15, "PCORDTRESOR", "Ordonnances au Trésor", "Procédures collectives"),
        new(16, "PCENCAISS", "Provision multi-compte PC", "Procédures collectives"),
        new(17, "PAYEURAFFECT", "Affect. T. Payeur défaut (écritures futures)", "Procédures collectives"),
        new(18, "PCREPART", "Ventilation coût PC", "Procédures collectives"),
        new(19, "PCETAT", "Etat des comptes PC", "Procédures collectives"),
        new(20, "FACTPCMASSE", "Saisie rapide de factures PC", "Procédures collectives"),
        new(21, "FACTPCMASSEACTE", "Saisie rapide d'actes d'huissiers", "Procédures collectives"),
        new(22, "JONCTIONPC", "Jonction de PC", "Procédures collectives"),
        new(23, "RELCPTEPREV", "Comptes préventions", "Préventions"),
        new(24, "PAYEURCHANGEPREV", "Gestion de l'affectation (écritures déjà créées)", "Préventions"),
        new(25, "PAYEURAFFECTPREV", "Affect. T. Payeur défaut (écritures futures)", "Préventions"),
        new(26, "PREVREPART", "Ventilation coût préventions", "Préventions"),
        new(27, "PREVETAT", "Etat des comptes préventions", "Préventions"),
        new(28, "CLIRELEVERAPIDE", "Relevé rapide d'un compte", "Gestion Clients"),
        new(29, "CLIPROVI", "Provisionner un compte", "Gestion Clients"),
        new(30, "CLIRELEVE", "Relevé clients en compte", "Gestion Clients"),
        new(31, "CLIGESTION", "Gestion des comptes", "Gestion Clients"),
        new(32, "CLIBALANCE", "Balance des comptes", "Gestion Clients"),
        new(33, "CLILISTE", "Edition de la liste des Clients en compte", "Gestion Clients"),
        new(34, "CLIDIVERS", "Gestion des clients divers", "Gestion Clients"),
        new(35, "CLIETIQUETTE", "Edition d'étiquettes client", "Gestion Clients"),
        new(36, "ARTGESTION", "Liste des Articles", "Gestion Tarifs"),
        new(37, "ARTGESTION2", "Liste des Charges", "Gestion Tarifs"),
        new(38, "ARTGROUPE", "Groupes d'Articles", "Gestion Tarifs"),
        new(39, "ARTTVA", "Taux de TVA", "Gestion Tarifs"),
        new(40, "ARTCAT", "Catégories d'Articles", "Gestion Tarifs"),
        new(41, "ARTEDITTARIF", "Editer les tarifs", "Gestion Tarifs"),
        new(42, "TROPPERCU", "Gestion des trop perçus", "Lettres chèques"),
        new(43, "LCGROUPEES", "Lettres chèques groupées", "Lettres chèques"),
        new(44, "EDNOTIF", "Lettres chèques des notifications", "Lettres chèques"),
        new(45, "LCCLTCPTE", "Lettres chèques des clients en comptes", "Lettres chèques"),
        new(46, "EDCHQEMIS", "Liste des chèques émis", "Lettres chèques"),
        new(47, "ENCPERDUS", "Visualisation des Chèques perdus", "Lettres chèques"),
        new(92, "EDNOTIFEDI", "Lettres chèques des notifications EDI", "Lettres chèques"),
        new(48, "CLIRELEVERAPIDEW", "Relevé rapide d'un compte WEB", "Internet"),
        new(49, "CLIPROVIW", "Provisionner un compte WEB", "Internet"),
        new(50, "CLIRELEVEW", "Relevé clients WEB", "Internet"),
        new(51, "CLIGESTIONW", "Gestion des comptes WEB", "Internet"),
        new(52, "CLIBALANCEW", "Balance des comptes", "Internet"),
        new(53, "CLIEVOLSOLDEW", "Evolution du CA", "Internet"),
        new(54, "CLILISTEW", "Edition de la liste des Clients en compte", "Internet"),
        new(55, "RELFACIMP", "Factures impayées", "Trait. périodiques"),
        new(56, "JTVA", "Journal de TVA", "Trait. périodiques"),
        new(57, "CENTRAVOC", "Centralisation des comptes avocats", "Trait. périodiques"),
        new(58, "JVENTEP", "Journal de vente", "Trait. périodiques"),
        new(59, "NONUTIL", "Encaissements non utilisés", "Trait. périodiques"),
        new(60, "ENCREJET", "Visualisation des encaissements rejetés", "Trait. périodiques"),
        new(94, "BODACC", "Gestion du BODACC", "Trait. périodiques"),
        new(61, "EXPERTCOMPTES", "Gestion des comptes d'expertises", "Expertises"),
        new(62, "EXPERTERB", "Etat de rapprochement", "Expertises"),
        new(63, "EXPERTBALANCE", "Editions des expertises", "Expertises"),
        new(64, "GESTBANQEXP", "Gestion des banques d'expertises", "Expertises"),
        new(65, "EXPERTTRANSFERT", "Transfert compte à compte", "Expertises"),
        new(66, "PARAM", "Paramètres globaux", "Administration"),
        new(67, "PAYEURLISTE", "Gestion des T.payeurs principaux", "Administration"),
        new(68, "GESTBANQ", "Gestion des banques", "Administration"),
        new(69, "GESTMODEPAIEMENT", "Gestion des modes de paiement", "Administration"),
        new(70, "LIBEREAFFAIRE", "Libération d'affaire", "Administration"),
        new(71, "REGENLIGNE", "Régénération d'une ligne d'édition", "Administration"),
        new(72, "STATS", "Statistiques", "Administration"),
        new(90, "DROITS", "Gestion des droits", "Administration"),
        new(73, "RELVEBOD", "Relevé Bodacc", "Outils divers"),
        new(74, "EDIFIBEN", "Rapport FIBEN", "Outils divers"),
        new(75, "INTCREANCE", "Intégration automatique des créances", "Outils divers"),
        new(76, "STATINTERNES", "Statistiques internes", "Outils divers"),
        new(77, "COMPTA_ECRITURES", "Saisie des écritures", "Comptabilité"),
        new(78, "ETAT_RAPPROCHEMENT", "Etat de rapprochement", "Comptabilité"),
        new(79, "EDITION", "Editions", "Comptabilité"),
        new(80, "PASSAGE_COMPTA", "Transfert des écritures en compta", "Comptabilité"),
        new(81, "LCFOURNISSEUR", "Lettre chèques fournisseurs", "Comptabilité"),
        new(82, "CLOTJOURNAUX", "Clôture partielle de journaux", "Comptabilité"),
        new(83, "RECHECRITURE", "Recherche d'écritures", "Comptabilité"),
        new(91, "COMPTA_IMPORT", "Importation d'écritures", "Comptabilité"),
        new(84, "CPTPLAN", "Plan comptable", "Paramétrages"),
        new(85, "COMPTA_JOURNAUX", "Liste des journaux", "Paramétrages"),
        new(86, "FOURNISSEUR", "Gestion des fournisseurs", "Paramétrages"),
        new(87, "COMPTA_EXERCICE", "Gestion des exercices", "Paramétrages"),
        new(88, "COMPTA_MODELE", "Gestion des modèles", "Paramétrages"),
    ];

    /// <summary>Les onglets, dans l'ordre de la fenêtre : les sections de la fiche après « Compte » et « Copie ».</summary>
    internal static readonly string[] Onglets = [.. Menus.Select(m => m.Onglet).Distinct()];

    /// <summary>La liste des fonctions des menus, pour la requête (des constantes du catalogue, jamais une saisie).</summary>
    private static readonly string FonctionsSql = string.Join(", ", Menus.Select(m => $"'{m.Fonction}'").Distinct());

    private static readonly string Requete = $"""
        SELECT TOP (@plafond) c.Id, c.CompteWindows, c.Nom, c.Prenom, c.Desactive, c.EstAmitel, c.EstAdministrateur,
               (SELECT COUNT(*) FROM soc.CompteFonction AS f WHERE f.IdCompte = c.Id AND f.Origine = 'comptabilite' AND f.Fonction IN ({FonctionsSql})) AS Menus,
               (SELECT STRING_AGG(r.Role, ', ') WITHIN GROUP (ORDER BY r.Role) FROM soc.CompteRole AS r WHERE r.IdCompte = c.Id) AS Roles,
               COUNT(*) OVER () AS Total
        FROM soc.Compte AS c
        WHERE 1 = 1 /*filtres*/
        ORDER BY c.CompteWindows
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        // Form_Load : cboStatut sur « Actifs », chkGreffe coché, chkAmitel non.
        var f = new FiltresRecherche();
        f.Ajouter("c.Desactive = 0");
        f.Ajouter("c.EstAmitel = 0");
        return Lire(baseGreffe, f, plafond, ct);
    }

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(c.CompteWindows LIKE @texte OR c.Nom LIKE @texte OR c.Prenom LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        // cboStatut : Tous, Actifs (défaut), Inactifs (UTLST_DESACTIVE, :721-722).
        switch ((recherche.Critere(CritereStatut) ?? "Actifs").Trim().ToLowerInvariant())
        {
            case "tous": break;
            case "inactifs" or "inactif" or "désactivés" or "désactivé": f.Ajouter("c.Desactive = 1"); break;
            default: f.Ajouter("c.Desactive = 0"); break;
        }
        // chkGreffe / chkAmitel (UTLST_ISAMITEL, :711-718) : le greffe par défaut.
        switch ((recherche.Critere(CritereComptes) ?? "Greffe").Trim().ToLowerInvariant())
        {
            case "tous": break;
            case "amitel": f.Ajouter("c.EstAmitel = 1"); break;
            default: f.Ajouter("c.EstAmitel = 0"); break;
        }
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var compte = FormeLigne.Texte(r, "CompteWindows");
        var nom = $"{FormeLigne.Texte(r, "Prenom")} {FormeLigne.Texte(r, "Nom")}".Trim();
        var menus = CriteresConsultation.EntierDe(r, "Menus") ?? 0;
        var desactive = (bool)r["Desactive"];
        var amitel = (bool)r["EstAmitel"];
        var etat = desactive ? "EnCours" : menus > 0 ? "Validee" : "AFaire";
        // Les rôles du compte : nommés jusqu'à trois, comptés au-delà. fix-ok: mesuré sur la copie de RIG_DEV (04/12/2026, capture du bureau
        // caché) -- la ligne d'un administrateur citait ses 27 rôles et l'écran la coupait avant la fin ; fichier neuf du lot 15, écrit en trois fois.
        var roles = FormeLigne.Texte(r, "Roles") is { Length: > 0 } liste ? liste.Split(", ") : [];
        var precisions = FormeLigne.Joindre(compte, menus == 0 ? "aucun menu Expresso" : $"{menus} menu{(menus > 1 ? "s" : "")} Expresso",
            (bool)r["EstAdministrateur"] ? "administrateur" : "",
            roles.Length switch { 0 => "", <= 3 => $"rôles {string.Join(", ", roles)}", _ => $"{roles.Length} rôles" },
            desactive ? "désactivé" : "");
        return new LigneLue(nom.Length > 0 ? nom : compte, precisions, amitel ? GroupeAmitel : GroupeGreffe, etat, [])
        {
            Id = FormeLigne.Texte(r, "Id"),
        };
    }

    /// <summary>Les fonctions de la base du greffe qui portent un menu : leur type V2 et leurs réserves (soc.Fonction).</summary>
    internal static async Task<Dictionary<string, (string TypeV2, bool ReserveAmitel, bool ReserveAdministrateur)>> FonctionsAsync(
        SqlConnection baseGreffe, SqlTransaction? tx, CancellationToken ct)
    {
        var fonctions = new Dictionary<string, (string, bool, bool)>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand($"SELECT Code, TypeV2, ReserveAmitel, ReserveAdministrateur FROM soc.Fonction WHERE Code IN ({FonctionsSql})", baseGreffe, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) fonctions[r.GetString(0)] = (r.GetString(1), r.GetBoolean(2), r.GetBoolean(3));
        return fonctions;
    }

    /// <summary>Les fonctions des menus que le compte a en droit direct de comptabilité (soc.CompteFonction).</summary>
    internal static async Task<HashSet<string>> DroitsAsync(SqlConnection baseGreffe, SqlTransaction? tx, int idCompte, CancellationToken ct)
    {
        var droits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand($"SELECT Fonction FROM soc.CompteFonction WHERE IdCompte = @id AND Origine = 'comptabilite' AND Fonction IN ({FonctionsSql})",
            baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@id", System.Data.SqlDbType.Int) { Value = idCompte });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) droits.Add(r.GetString(0));
        return droits;
    }

    /// <summary>Le menu se donne-t-il ici : sa fonction existe dans la base du greffe et passe par les menus (pas FONCVB6) ?</summary>
    internal static bool Modifiable(MenuExpresso m, IReadOnlyDictionary<string, (string TypeV2, bool ReserveAmitel, bool ReserveAdministrateur)> fonctions)
        => fonctions.TryGetValue(m.Fonction, out var f) && !RepriseDroits.EstFonctionVb6(f.TypeV2);

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, out var idCompte)) return null;
        string compte, nom, statut, roles;
        await using (var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT c.CompteWindows, c.Prenom, c.Nom, c.Desactive, c.EstAmitel, c.EstAdministrateur,
                   (SELECT STRING_AGG(r.Role, ', ') WITHIN GROUP (ORDER BY r.Role) FROM soc.CompteRole AS r WHERE r.IdCompte = c.Id) AS Roles
            FROM soc.Compte AS c WHERE c.Id = @id
            """, ct, new SqlParameter("@id", idCompte)))
        {
            if (!await r.ReadAsync(ct)) return null;
            compte = r.GetString(0);
            nom = $"{r.GetString(1)} {r.GetString(2)}".Trim();
            statut = FormeLigne.Joindre(r.GetBoolean(3) ? "désactivé" : "actif", r.GetBoolean(4) ? "compte Amitel" : "compte du greffe",
                r.GetBoolean(5) ? "administrateur" : "");
            roles = r.IsDBNull(6) ? "" : r.GetString(6);
        }
        var fonctions = await FonctionsAsync(baseGreffe, null, ct);
        var droits = await DroitsAsync(baseGreffe, null, idCompte, ct);
        SectionFiche[] sections =
        [
            new(SectionCompte, [new("Compte Windows", compte), new("Nom", nom), new("Statut", statut), new("Rôles", roles)]),
            new(SectionCopie, [new(ChampCopie, "") { Modifiable = true }]),
            .. Onglets.Select(o => new SectionFiche(o, Menus.Where(m => m.Onglet == o)
                .Select(m => new ChampFiche(m.Libelle, FormeLigne.Case(droits.Contains(m.Fonction))) { Modifiable = Modifiable(m, fonctions) }).ToArray())),
        ];
        return new FicheEcran(Procedure, id, nom.Length > 0 ? $"{nom} ({compte})" : compte, sections);
    }
}
