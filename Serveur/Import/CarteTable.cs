using System.Text.RegularExpressions;

namespace RigV3.Serveur.Import;

/// <summary>
/// LA CARTE D'UNE TABLE V2 PASSEE AU MODELE NEUF (methode du pilote, lot 4 du plan-ed72ac5b ; commune a tous les domaines depuis le lot 5) :
/// sa table V2, sa table V3, la cle V2 de la ligne (elle devient IdV2) et ses colonnes, chacune « colonne V2 -> colonne V3 ». La source
/// de l'import en est tiree (<see cref="Regle"/>), et le code s'en sert pour lire la table neuve sous ses noms V2 quand une DONNEE les
/// nomme (champ de fusion, etiquette de courriel, SQL de RIG v2 range en base : <see cref="ColonnesSousNomsV2"/>, <see cref="TableCommuneV2"/>).
/// Chaque domaine derive la sienne (<see cref="Referentiels.Table"/>, <see cref="DiligencesRcs.Table"/>) et range ses tables dans
/// <see cref="ModeleNeuf"/>.
/// </summary>
/// <param name="V2">La table de RIG v2 (CIVILITE).</param>
/// <param name="V3">La table neuve, sans son schema (Civilite).</param>
/// <param name="CleV2">La colonne V2 de la cle de la ligne : elle devient IdV2.</param>
/// <param name="Colonnes">Chaque colonne reprise : (colonne V2, colonne V3).</param>
public abstract record CarteTable(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes)
{
    /// <summary>Le schema du domaine (« ref », « rcs »).</summary>
    public abstract string Schema { get; }

    /// <summary>Les colonnes V3 a cle etrangere vers une autre table du domaine : elles rendent la cle V2 de la ligne visee (son code, ou
    /// son identifiant), que le moteur traduit par l'IdV2 de la table visee.</summary>
    public string[] Liens { get; init; } = [];

    /// <summary>Les colonnes V2 converties a dessein (real, float -> decimal ; oui/non -> bit ; vide -> NULL) : <see cref="Conversion"/>. Sans
    /// declaration ici, une valeur qui change entre la V2 et la V3 est un ecart.</summary>
    public Dictionary<string, Conversion> Conversions { get; init; } = [];

    /// <summary>Les colonnes V2 non reprises, chacune avec sa raison (<see cref="OrigineV2.ColonnesEcartees"/>).</summary>
    public ColonneEcartee[] Ecartees { get; init; } = [];

    /// <summary>Les lignes V2 non reprises, chacune avec sa raison (<see cref="OrigineV2.Ecartees"/>).</summary>
    public LignesEcartees[] LignesEcartees { get; init; } = [];

    /// <summary>La table, ou ces colonnes, sont arrivees tard dans RIG v2 (<see cref="TableImport.EstRecente"/>, <see cref="TableImport.ColonnesRecentes"/>).</summary>
    public bool EstRecente { get; init; }

    /// <inheritdoc cref="EstRecente"/>
    public string[] ColonnesRecentes { get; init; } = [];

    /// <summary>Une liste de codes a la forme unique (modele-cible.md § 2.3) : Code est sa cle primaire et l'identifiant V2 de la ligne ; ni Id, ni IdV2.</summary>
    public bool EstListe { get; init; }

    /// <summary>Le numero V2 d'une ligne de liste que son code remplace (DIVREF_ID_DIVREF) : un SQL de RIG v2 range en donnee joint encore par lui (<see cref="TableCommuneV2"/>).</summary>
    public string? NumeroDeListe { get; init; }

    /// <summary>Les codes que d'autres tables V2 portent et que cette liste n'a pas (<see cref="OrigineV2.HorsListe"/>).</summary>
    public CodesHorsListe? HorsListe { get; init; }

    /// <summary>Les colonnes tirees d'AILLEURS que de la ligne V2 (les chiffres d'un exercice, le texte d'une mention : deux tables V2, une ligne V3) : chacune par
    /// sa conversion, qui lit <see cref="Jointure"/>.</summary>
    public ColonneReprise[] Complements { get; init; } = [];

    /// <summary>La table jointe que lisent <see cref="Complements"/> et les conversions, au plus une ligne par ligne V2 (<see cref="OrigineV2.Jointure"/>).</summary>
    public string? Jointure { get; init; }

    /// <summary>La table neuve reunit plusieurs tables V2 : celle-ci y porte son nom (<see cref="TableImport.TableV2"/>).</summary>
    public bool EstUneSource { get; init; }

    /// <summary>Pour un lien vers une table neuve qui reunit plusieurs tables V2 : celle des lignes visees (<see cref="LienImport.TableV2Visee"/>), par colonne V3.</summary>
    public Dictionary<string, string> Visees { get; init; } = [];

    /// <summary>Les colonnes V3 qui portent un numero legal (RCS, gestion, depot, chrono) : l'ensemble en est compare a la V2, caractere pour caractere.</summary>
    public string[] Numeros { get; init; } = [];

    /// <summary>Les colonnes V3 qui portent un montant : leur somme est comparee a la V2.</summary>
    public string[] Sommes { get; init; } = [];

    /// <summary>Les colonnes V3 qui portent un montant et se comparent aussi groupe par groupe (la somme des lignes de CHAQUE facture).</summary>
    public SommeParGroupe[] SommesParGroupe { get; init; } = [];

    /// <summary>Les tables V2 fondues dans celle-ci (<see cref="OrigineV2.Jointes"/>).</summary>
    public TableFondue[] Jointes { get; init; } = [];

    /// <summary>« ref.Civilite »</summary>
    public string Cible => $"{Schema}.{V3}";

    /// <summary>La colonne V3 d'une colonne V2 (R_CIVILITE_LIBELLE_ECRAN -> LibelleEcran) ; null si elle n'est pas reprise.</summary>
    public string? ColonneV3(string colonneV2)
        => Colonnes.FirstOrDefault(c => string.Equals(c.V2, colonneV2, StringComparison.OrdinalIgnoreCase)).V3;

    /// <summary>La colonne qui rend la cle V2 quand aucune colonne reprise ne la porte.</summary>
    protected virtual string CleRendue => "IdV2";

    /// <summary>
    /// Les colonnes de la table neuve sous leur NOM V2 (« x.LibelleEcran AS [R_CIVILITE_LIBELLE_ECRAN], ... ») : pour une donnee qui
    /// nomme une colonne V2 (les etiquettes [ADRESSE_MAIL_JUDICIAIRE] des modeles de courriel, ValeursGreffe.cs), jamais pour une
    /// lecture qui choisit ses colonnes. <paramref name="alias"/> : l'alias de la table neuve dans la requete.
    /// </summary>
    public string ColonnesSousNomsV2(string alias)
        => string.Join(", ", (CleV2.Contains('|') || Colonnes.Any(c => c.V2 == CleV2) || Rendues.ContainsKey(CleV2) ? [] : new[] { $"{alias}.{CleRendue} AS [{CleV2}]" })
                             .Concat(Colonnes.Where(c => !Rendues.ContainsKey(c.V2) && Conversions.GetValueOrDefault(c.V2) is not { EstCodeVise: true }).Select(c => $"{alias}.{c.V3} AS [{c.V2}]"))
                             .Concat(Rendues.Select(r => $"{r.Value.Replace("f.", alias + ".", StringComparison.Ordinal)} AS [{r.Key}]")));

    /// <summary>Le nom neuf de chaque colonne V2 reprise.</summary>
    public Dictionary<string, string> NomsV3 => Colonnes.ToDictionary(c => c.V2, c => c.V3, StringComparer.OrdinalIgnoreCase);

    /// <summary>Ceux que la fiche peut corriger la ou elle les lit : une colonne <see cref="Rendues"/> par une expression se corrige sur la ligne qui la porte.</summary>
    public Dictionary<string, string> NomsCorrigeables => Colonnes.Where(c => !Rendues.ContainsKey(c.V2)).ToDictionary(c => c.V2, c => c.V3, StringComparer.OrdinalIgnoreCase);

    /// <summary>La table commune qui rend la table neuve sous son nom et ses colonnes V2 : « CIVILITE AS (SELECT f.Code AS [R_CIVILITE_VALEUR],
    /// ... FROM ref.Civilite AS f) ». Pour un texte SQL de RIG v2 range en donnee (requete metier, requete de surveillance) : il garde ses noms,
    /// la table neuve est lue. Le numero d'une ligne de liste et la colonne qui le vise y valent tous deux le CODE : la jointure de RIG v2 garde son sens.</summary>
    public string TableCommuneV2 => $"{V2} AS (SELECT {string.Join(", ", ParLeCode.Prepend(ColonnesSousNomsV2("f")))} FROM {Cible} AS f{(Filtre is null ? "" : " WHERE " + FiltreSur("f"))})";

    private IEnumerable<string> ParLeCode => Colonnes.Where(c => !Rendues.ContainsKey(c.V2) && Conversions.GetValueOrDefault(c.V2) is { EstCodeVise: true }).Select(c => $"f.{c.V3} AS [{c.V2}]")
        .Concat(NumeroDeListe is null ? [] : [$"f.Code AS [{NumeroDeListe}]"]);

    /// <summary>Les colonnes V2 qui n'ont plus de colonne neuve a elles, mais que la fiche ou un SQL de RIG v2 range en donnee lit encore : l'expression qui les rend (« f » : la table
    /// neuve). « EXRCC_ID_CHPSL », le numero des chiffres d'un exercice : les chiffres sont sur sa ligne, il est le sien.</summary>
    public Dictionary<string, string> Rendues { get; init; } = [];

    /// <summary>Les lignes de la table neuve qui viennent de cette table V2 (« f » : la table neuve), quand elle en reunit d'autres : « f.Genre = N'Rcs' » (un dossier du
    /// registre, pas un non-inscrit), « f.EstCapitalVariable IS NOT NULL » (une societe qui avait une ligne CAPITAL). Null : toutes.</summary>
    public string? Filtre { get; init; }

    /// <summary><see cref="Filtre"/>, la table neuve lue sous <paramref name="alias"/> ; « 1 = 1 » sans filtre.</summary>
    public string FiltreSur(string alias) => Filtre?.Replace("f.", alias + ".", StringComparison.Ordinal) ?? "1 = 1";

    /// <summary>La table V2 sous les noms V3 : chaque colonne V2 sous son nom V3, la cle sous IdV2 (la source de l'import, et ce que lit
    /// une requete ecrite pour la V3 quand elle part dans une base RIG v2 elle-meme : DossierDca.Sql).</summary>
    public string SourceV2 => $"SELECT {(EstListe ? "" : $"{Cle} AS IdV2, ")}{string.Join(", ", Reprises.Select(c => $"{Expression(c)} AS {c.V3}"))} FROM {De}";

    /// <summary>La cle V2 en SQL : sa colonne, ou ses colonnes jointes (<see cref="OrigineV2.ExpressionCle"/>, « AAA_ID|AAA_RANG »).</summary>
    private string Cle => CleV2.Contains('|') ? new OrigineV2(V2, CleV2, []).ExpressionCle : CleV2;

    private string De => $"dbo.{V2}{(Jointure is null ? "" : " " + Jointure)}";

    /// <summary>Toutes les colonnes reprises, avec leur conversion : celles de la ligne, puis <see cref="Complements"/>.</summary>
    private IEnumerable<ColonneReprise> Reprises => Colonnes.Select(c => new ColonneReprise(c.V2, c.V3, Conversions.GetValueOrDefault(c.V2))).Concat(Complements);

    private static string Expression(ColonneReprise c) => c.Conversion?.Sql(c.V2) ?? c.V2;

    /// <summary>L'expression V2 d'une colonne V3.</summary>
    private string ExpressionDe(string v3) => Expression(Reprises.First(c => c.V3 == v3));

    private OrigineV2 Origine => new(V2, CleV2, [.. Reprises]) { Ecartees = LignesEcartees, ColonnesEcartees = Ecartees, HorsListe = HorsListe, Jointure = Jointure, Jointes = Jointes };

    /// <summary>La regle d'import : la source, le nombre de lignes V2, un controle par lien, et l'origine de chaque colonne (chaque valeur est
    /// relue dans la colonne V2 que cette carte nomme).</summary>
    public TableImport Regle()
        => LignesEcartees.Length > 0 ? ReglesPersonnes.Regle(Cible, EstUneSource ? V2 : null, Origine, [.. Liens.Select(l => (l, Visees.GetValueOrDefault(l)))])
            : new(Cible, SourceV2, $"SELECT COUNT(*) FROM dbo.{V2}")
        {
            TableV2 = EstUneSource ? V2 : null, EstRecente = EstRecente, ColonnesRecentes = ColonnesRecentes,
            SansColonnes = absentes => (this with { Colonnes = [.. Colonnes.Where(c => !absentes.Contains(c.V2))], ColonnesRecentes = [] }).Regle(),
            Origine = Origine,
            Liens = [.. Liens.Select(l => new LienImport(l, $"SELECT {Cle}, {ExpressionDe(l)} FROM {De}") { TableV2Visee = Visees.GetValueOrDefault(l) })],
            Numeros = [.. Numeros.Select(n => new ControleColonne(n, $"SELECT {ExpressionDe(n)} FROM {De}"))],
            Sommes = [.. Sommes.Select(m => new ControleColonne(m, $"SELECT SUM({ExpressionDe(m)}) FROM {De}"))],
            SommesParGroupe = [.. SommesParGroupe.Select(g => new ControleParGroupe(g.Colonne, g.Groupe, g.GroupeV3,
                $"SELECT par.Groupe, CAST(SUM(par.Montant) AS decimal(38,4)) FROM (SELECT {g.GroupeV2} AS Groupe, {ExpressionDe(g.Colonne)} AS Montant FROM {De}) AS par GROUP BY par.Groupe"))],
        };
}

/// <summary>
/// LES TABLES DE TOUS LES DOMAINES PASSES AU MODELE NEUF : ce que le code demande quand il ne sait pas de quel domaine est une table V2
/// (un SQL de RIG v2 range en donnee, une valeur codee traduite par la table qui porte le nom de sa colonne). Un domaine migre ajoute
/// ses tables a <see cref="Tables"/>.
/// </summary>
public static class ModeleNeuf
{
    /// <summary>Les tables neuves des domaines migres : referentiels (ref, lot 4), diligences et relances du RCS (rcs, lot 5), audiences et
    /// roles (pcol, lot 6), registre (rcs, lot 18), inscrits et
    /// dirigeants, beneficiaires et divergences (rcs, lot 26 : des VUES, <see cref="Inscrits"/>, <see cref="Dirigeants"/>, <see cref="Beneficiaires"/>), etablissements, casier et passages au CFE (rcs, lot 27), suretes (rcs, lot 28), demandes du guichet (rcs, lot 19 : la vue rcs.DemandeLiee), affaires, arrivees et passages (rcs, lot 29), instances (pcol, lot 21).</summary>
    public static readonly IReadOnlyList<CarteTable> Tables = [.. Referentiels.Tables, .. DiligencesRcs.Tables, .. Audiences.Tables, .. Registre.Tables, .. Inscrits.Tables, .. Dirigeants.Tables, .. Beneficiaires.Tables,
        .. Etablissements.Tables, .. Casiers.Tables, .. Passages.Tables, .. Suretes.Tables, .. Demandes.Tables, .. Affaires.Tables, .. Reclamations.Tables, .. Commandes.Tables, .. Saisies.Tables, .. Procedures.Tables, .. Organes.Roles, .. PartiesInstance.Roles, .. Instances.Tables,
        .. Preventions.Tables, .. Preventions.Roles, .. Banques.Tables, .. Tarifs.Tables, .. Comptabilite.Tables, .. Clients.Tables, .. Factures.Tables, CourriersJudiciaires.Modele, .. Recommandes.Tables, CommandesDuWeb.Commande, .. Partenaires.Tables, .. Annonces.Tables, .. BanqueDeFrance.Tables, .. InscriptionsDesCreanciers.Tables, .. NotificationsEntreGreffes.Tables, .. Editions.Tables, .. Maquettes.Tables, .. DepotsDemat.Tables,
        .. Experian.Tables];

    /// <summary>La table neuve d'une table V2 (casse ignoree) ; null si elle n'est pas encore au modele neuf.</summary>
    public static CarteTable? DeV2(string tableV2) => Tables.FirstOrDefault(t => string.Equals(t.V2, tableV2, StringComparison.OrdinalIgnoreCase));

    /// <summary>La table d'un nom V3 sans schema (« Civilite », « Diligence ») ; null si elle n'en est pas.</summary>
    public static CarteTable? DeV3(string tableV3) => Tables.FirstOrDefault(t => string.Equals(t.V3, tableV3, StringComparison.OrdinalIgnoreCase));

    /// <summary>Les tables V2 qui n'ont plus de table neuve a elles, reunies a une autre : leur table commune, pour le SQL de RIG v2 range en donnee.</summary>
    private static readonly Dictionary<string, string> Reunies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CHIFFRES_SEUILS"] = "CHIFFRES_SEUILS AS (SELECT f.Id AS [CHPSL_ID_CHPSL], f.DureeBilan AS [CHPSL_DUREE], f.Monnaie AS [CHPSL_MONNAIE], f.TotalActif AS [CHPSL_ACTIF], " +
            "f.ChiffreAffaires AS [CHPSL_CHIFFRE_AFFAIRE], f.Resultat AS [CHPSL_RESULTAT], f.NombreSalaries AS [CHPSL_N_SALARIES], f.CapitauxPropres AS [CHPSL_TOTAL_CAPITAUX_PROPRES], " +
            "f.AutresFondsPropres AS [CHPSL_TOTAL_AUTRES_FONDS_PROPRES], f.CapitalSocial AS [CHPSL_CAPITAL_SOCIAL] FROM rcs.Exercice AS f WHERE f.Monnaie IS NOT NULL)",
        ["OBSERVATION_RCS"] = "OBSERVATION_RCS AS (SELECT f.Id AS [OBSRC_ID_OBSRC], f.Texte AS [OBSRC_TEXTE_MENTION] FROM rcs.Mention AS f WHERE f.Texte IS NOT NULL)",
        ["EXPRIMER"] = "EXPRIMER AS (SELECT f.Id AS [X_EXPRM_ID_DMND], f.IdClient AS [X_EXPRM_ID_CLIEN], f.ReferenceClient AS [X_EXPRM_REFERENCES], f.AttentionClient AS [X_EXPRM_ALATTENTION] " +
            "FROM rcs.Demande AS f WHERE f.IdClient IS NOT NULL)",
        ["INDUIRE"] = "INDUIRE AS (SELECT f.Id AS [X_INDR_ID_X_INDR], f.IdDemande AS [X_INDR_ID_DMND_DEMANDE_INDUITE], f.IdDemandeOrigine AS [X_INDR_ID_DMND_DEMANDE_INDUCTR] " +
            "FROM rcs.LienDemande AS f WHERE f.Nature = N'Induite')",
        ["PARAM_EDITIONS"] = Maquettes.NomDuGreffeV2,
        ["CREANCIER_PC"] = Preventions.CreancierV2,
        ["MODE_PAIEMENT_BANQUE"] = "MODE_PAIEMENT_BANQUE AS (SELECT f.Code AS [MODBQ_MODE_PAIEMENT], f.IdBanque AS [MODBQ_ID_BANQU] FROM fac.ModePaiement AS f WHERE f.IdBanque IS NOT NULL)",
    };

    /// <summary>Les colonnes V2 que portaient quatre tables de RIG v2 a cote de la mention, et leur nom dans rcs.Mention (ReglesRegistre.cs, Jointure) : la fiche
    /// « Informations du dossier » les montre encore sous leur nom d'alors.</summary>
    public static readonly IReadOnlyDictionary<(string Table, string Colonne), string> DansLaMention = new Dictionary<(string Table, string Colonne), string>
    {
        [("OBSERVATION_RCS", "OBSRC_TEXTE_MENTION")] = "Texte",
        [("OFFICE_PC", "OFFPC_TEXTE_MENTION")] = "Texte",
        [("OFFICE_AUTRE", "OFFAU_TEXTE_MENTION")] = "Texte",
        [("MENTION_SPECIAL", "MNTSP_JUGEMENT_EN_DATE_DU")] = "DateJugement",
        [("MENTION_SPECIAL", "MNTSP_DUREE_INTERDICTION")] = "DureeInterdiction",
    };

    /// <summary>Vrai quand le modele neuf porte cette table V2, sous sa table a elle ou reunie a une autre.</summary>
    public static bool Porte(string tableV2) => NomsV2.Concat(DansLaMention.Keys.Select(c => c.Table)).Contains(tableV2, StringComparer.OrdinalIgnoreCase);

    /// <summary>Le nom V2 de chaque table passee au modele neuf, reunie a une autre ou non.</summary>
    public static IEnumerable<string> NomsV2 => Tables.Select(t => t.V2).Concat(Reunies.Keys);

    /// <summary>La table commune de chaque table V2 passee au modele neuf que <paramref name="demandee"/> retient, sous ses noms V2.</summary>
    public static IEnumerable<string> CommunesPour(Func<string, bool> demandee)
        => Tables.Where(t => demandee(t.V2)).Select(t => t.TableCommuneV2).Concat(Reunies.Where(r => demandee(r.Key)).Select(r => r.Value));

    /// <summary>Les tables qu'un texte SQL de RIG v2 nomme : le nom V2 en mot entier, seul ou sous « dbo. », sans autre point devant (« x.PAYS » est une colonne).</summary>
    private static IReadOnlyList<string> NommeesDans(string sqlV2)
        => [.. NomsV2.Where(t => Regex.IsMatch(sqlV2, $@"(?<![\w.$@#])(?:dbo\.)?{t}(?![\w$#])", RegexOptions.IgnoreCase))];

    /// <summary>
    /// Un texte SQL de RIG v2 (un SELECT seul, ou WITH ... SELECT) precede des tables communes des tables neuves qu'il nomme
    /// (<see cref="CarteTable.TableCommuneV2"/>) ; « dbo.CIVILITE » devient « CIVILITE ». Sans table neuve : le texte tel quel.
    /// </summary>
    public static string AvecTablesCommunes(string sqlV2)
    {
        var nommees = NommeesDans(sqlV2);
        if (nommees.Count == 0) return sqlV2;
        var sql = Regex.Replace(sqlV2, $@"\bdbo\.(?=(?:{string.Join("|", nommees)})\b)", "", RegexOptions.IgnoreCase).TrimStart();
        var communes = string.Join(",\r\n", CommunesPour(t => nommees.Contains(t, StringComparer.OrdinalIgnoreCase)));
        return sql.StartsWith("WITH ", StringComparison.OrdinalIgnoreCase) ? $"WITH {communes},\r\n{sql[5..]}" : $"WITH {communes}\r\n{sql}";
    }
}
