using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;
using LigneLue = RigV3.Contrats.EcransGeneres.LigneLue;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Divergences BEN » (PROC_DBEN_ALERT) : le tableau de bord des signalements de divergence sur les beneficiaires effectifs
/// encore ouverts. Mode d'emploi des lecteurs : LecteurEcran.cs. Plan « RIG v3 100 % fonctionnel », lot 8, 26/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_DBEN\PROC_DBEN_ALERT\PROC_DBEN_ALERT.cs, _SqlBase
/// (l. 50-61) et RefreshResultats (l. 63-85) : DIVERGENCE JOIN DOSSIER_RCS (DIVER_ID_DSRCS), WHERE DIVER_STATUS = 0 (les
/// divergences ouvertes), le detail = les references de divergence de ses lignes (DIVERGENCE_DETAIL JOIN
/// DIVERGENCE_REFERENCE : « code (libelle) », STRING_AGG), ORDER BY DIVER_DATE_CREATION (la plus ancienne en tete). A
/// l'ouverture, aucun critere : « Exclure les dossiers radies » n'est pas coche (l. 80-81 : DSSRC_DATE_RADIATION IS NULL
/// quand il l'est). Dans la base V3, DOSSIER_RCS est rcs.Dossier ; DIVERGENCE, DIVERGENCE_DETAIL et DIVERGENCE_REFERENCE
/// sont les tables V2 (v2.*).
///
/// GROUPE : le critere « Exclure les dossiers radies » de la V2 -- « Dossiers radies » si le dossier a une date de radiation
/// (rcs.Dossier.DateRadiation, la DSSRC_DATE_RADIATION de la V2), sinon « Dossiers actifs ».
/// REGLE D'ETAT : toute ligne est « Ouverte » (AFaire) -- la V2 ne liste QUE DIVER_STATUS = 0. Les deux autres tuiles du
/// descripteur restent a 0 : la V2 n'a pas d'etat intermediaire, et une divergence traitee (statut 1, 2) sort de la liste.
///
/// LES SIGNALEMENTS RECUS DU PORTAIL (lot 32 du plan-9ec7f16d, 25/12/2026), que RIG v2 montre dans la fiche du dossier (PROC_DBEN\Signalements\OPE_SIGNALEMENTS.cs, « signalements en cours ») : en tete,
/// ceux a etudier (statut -1, « Signalements reçus »), puis les decisions pas encore envoyees (« Décisions à envoyer », etat EnCours), qui se remettent en vigueur. La ligne dit qui est vise, ce que le controle
/// automatique en a dit (rcs.DivergenceRapport) et ce que le demandeur ecrit ; elle offre les beneficiaires de SON dossier (LigneLue.Choix). Les pieces du signalement se lisent dans le dossier, qu'un clic ouvre.
///
/// CHERCHER (reception du lot 32 du plan-9ec7f16d, 25/12/2026) : les cinq criteres de la V2 (RefreshResultats, l. 66-81), dans la base. Elle liste TOUTES les divergences ouvertes (6 491 dans RIG_DEV) ;
/// l'ecran, qui n'en montre que les 200 premieres, ne retrouvait pas les autres. « Demandeur » : contient, la V2 le veut exact. Le texte : le dossier, la societe, le demandeur ou le numero du signalement.
///
/// GESTE (lot 7 du plan-0b5d53ce, 03/12/2026) : « Visualiser le signalement » de la V2 (Resultat\OPE_DIVERGENCES.cs:49-59, 115-117,
/// 132) OUVRE la divergence dans PROC_DBEN, qui la traite ; la V3 joue ce traitement sur les lignes cochees -- « Terminer le
/// signalement », EcrivainDivergencesBen.cs (Id = DIVER_ID_DIVER).
/// </summary>
internal sealed class LecteurDivergencesBen : IRechercheEcran
{
    public string Procedure => "PROC_DBEN_ALERT";

    /// <summary>Les groupes du descripteur, au mot pres.</summary>
    internal const string Actifs = "Dossiers actifs", Radies = "Dossiers radiés", Recus = "Signalements reçus", AEnvoyer = "Décisions à envoyer";

    private const string Dossier = "Numéro de dossier", Demandeur = "Demandeur", Debut = "Date de début", Fin = "Date de fin", SansRadies = "Exclure les dossiers radiés";

    public IReadOnlyCollection<string> Criteres { get; } = [Dossier, Demandeur, Debut, Fin, SansRadies];

    private const string Requete = """
        SELECT TOP (@plafond) dv.Id, dv.CreeLe, dv.Demandeur, s.NumeroGestion, s.DateRadiation,
               e.Denomination,
               (SELECT STRING_AGG(CAST(rf.Code + ' (' + rf.Libelle + ')' AS nvarchar(max)), ', ')
                       WITHIN GROUP (ORDER BY dd.Id)
                FROM rcs.DivergenceDetail AS dd JOIN rcs.TypeDivergence AS rf ON rf.Code = dd.TypeDivergence
                WHERE dd.IdDivergence = dv.Id) AS Detail,
               COUNT(*) OVER () AS Total, dv.IdDossier, dv.Statut, dv.EtatAvancement, m.Numero, dv.Description, v.TypeDivergence, v.IdBeneficiaireEffectif, v.NomSignale, k.Rang,
               (SELECT STRING_AGG(CONVERT(varchar(3), x.CodeRapport), ',') FROM rcs.DivergenceRapport AS x WHERE x.IdDivergenceDetail = v.Id) AS Rapport
        FROM rcs.Divergence AS dv
        JOIN rcs.Dossier AS s ON s.Id = dv.IdDossier
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        OUTER APPLY (SELECT TOP (1) RTRIM(x.DIVDMT_NUM_DIV) AS Numero FROM v2.DIVERGENCE_DEMAT AS x WHERE x.DIVDMT_ID_DIVER = dv.Id ORDER BY x.DIVDMT_ID_DIVDMT DESC) AS m
        OUTER APPLY (SELECT TOP (1) x.Id, x.TypeDivergence, x.IdBeneficiaireEffectif, x.NomSignale FROM rcs.DivergenceDetail AS x WHERE x.IdDivergence = dv.Id ORDER BY x.Id) AS v
        CROSS APPLY (SELECT CASE WHEN m.Numero IS NOT NULL AND dv.Statut = -1 THEN 0
                                 WHEN m.Numero IS NOT NULL AND dv.EtatAvancement IN ('Accepte', 'Refuse') AND dv.EtatTraitement = 'AEnvoyer' AND dv.DateTraitement IS NULL THEN 1
                                 WHEN dv.Statut = 0 THEN 2 END AS Rang) AS k
        WHERE k.Rang IS NOT NULL /*recherche*/
        ORDER BY k.Rang, dv.CreeLe, dv.Id
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => LireAsync(baseGreffe, "", [], plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (filtres, valeurs) = (new List<string>(), new List<SqlParameter>());
        void Ajouter(string filtre, string nom, object valeur) { filtres.Add(filtre); valeurs.Add(new SqlParameter(nom, valeur)); }
        if (recherche.Critere(Dossier) is { } dossier) Ajouter("s.NumeroGestion = @dossier", "@dossier", CriteresConsultation.Numero(dossier));
        if (recherche.Critere(Demandeur) is { } demandeur) Ajouter("dv.Demandeur LIKE @demandeur", "@demandeur", FormeLigne.Contient(demandeur));
        if (CriteresConsultation.Date(recherche.Critere(Debut)) is { } debut) Ajouter("dv.CreeLe >= @debut", "@debut", debut.Date);
        if (CriteresConsultation.Date(recherche.Critere(Fin)) is { } fin) Ajouter("dv.CreeLe < @finExclue", "@finExclue", fin.Date.AddDays(1));
        if (CriteresConsultation.OuiNon(recherche.Critere(SansRadies)) == true) filtres.Add("s.DateRadiation IS NULL");
        if (recherche.Texte is { } texte && !string.IsNullOrWhiteSpace(texte))
        {
            Ajouter("(e.Denomination LIKE @texte OR dv.Demandeur LIKE @texte OR m.Numero LIKE @texte OR s.NumeroGestion LIKE @numero)", "@texte", FormeLigne.Contient(texte));
            valeurs.Add(new SqlParameter("@numero", FormeLigne.Contient(CriteresConsultation.Numero(texte))));
        }
        return LireAsync(baseGreffe, string.Concat(filtres.Select(f => " AND " + f)), [.. valeurs], plafond, ct);
    }

    private static async Task<LignesLues> LireAsync(SqlConnection baseGreffe, string filtres, SqlParameter[] valeurs, int plafond, CancellationToken ct)
    {
        var dossiers = new Dictionary<string, (int Dossier, int? Rattache)>();
        var lues = await LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*recherche*/", filtres, StringComparison.Ordinal), r => Ligne(r, dossiers), ct, [new SqlParameter("@plafond", plafond), .. valeurs]);
        if (dossiers.Count == 0) return lues;
        var presents = (await DivergencesBeneficiaires.PresentsAsync(baseGreffe, null, [.. dossiers.Values.Select(d => d.Dossier)], ct)).ToLookup(b => b.Dossier);
        return lues with
        {
            Lignes = [.. lues.Lignes.Select(l => l.Id is { } id && dossiers.TryGetValue(id, out var d) && presents[d.Dossier].Any()
                ? l with
                {
                    Saisies = new Dictionary<string, string> { [DecisionsSignalementV2.ChampBeneficiaire] = presents[d.Dossier].Where(b => b.Id == d.Rattache).Select(b => b.Libelle).FirstOrDefault() ?? "" },
                    Choix = new Dictionary<string, string[]> { [DecisionsSignalementV2.ChampBeneficiaire] = [.. presents[d.Dossier].Select(b => b.Libelle)] },
                } : l)],
        };
    }

    /// <summary>Ce que le controle automatique dit d'un signalement recu, en quelques mots, par code du rapport (DivergencesBeneficiaires.cs) ; <paramref name="rattache"/> : un agent a deja corrige le beneficiaire.</summary>
    internal static string Avis(string rapport, bool rattache) => string.Join(" ; ", rapport.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(c => c switch
    {
        "1" when !rattache => "à corriger : aucun bénéficiaire nommé", "2" when !rattache => "à corriger : nom du bénéficiaire incomplet", "3" when !rattache => "à corriger : bénéficiaire introuvable au dossier",
        "4" => "ce bénéficiaire est déclaré au dossier", "5" => "déjà signalé", "7" => "ce bénéficiaire est déclaré chez Infogreffe", "8" => "le dossier a une déclaration de bénéficiaires", "9" when !rattache => "trouvé chez Infogreffe",
        _ => "",
    }).Where(a => a.Length > 0));

    private static LigneLue Ligne(SqlDataReader r, Dictionary<string, (int Dossier, int? Rattache)> dossiers)
    {
        var rang = Convert.ToInt32(r["Rang"], CultureInfo.InvariantCulture);
        if (rang < 2) return Signalement(r, rang == 0, dossiers);
        var nom = FormeLigne.Joindre(FormeLigne.Texte(r, "Denomination"), FormeLigne.NumeroGestion(FormeLigne.Texte(r, "NumeroGestion")));
        var radiation = FormeLigne.DateDe(r, "DateRadiation");
        var precisions = FormeLigne.Joindre($"Divergence du {FormeLigne.Date(FormeLigne.DateDe(r, "CreeLe"))}",
                                            FormeLigne.Texte(r, "Demandeur") is { Length: > 0 } d ? $"demandeur {d}" : null,
                                            FormeLigne.Texte(r, "Detail"),
                                            radiation is null ? null : $"radié le {FormeLigne.Date(radiation)}");
        // La regle d'etat (en tete du fichier) : toute divergence listee est ouverte.
        return new LigneLue(nom, precisions, radiation is null ? Actifs : Radies, "AFaire", []) { Id = FormeLigne.Texte(r, "Id") };
    }

    private static LigneLue Signalement(SqlDataReader r, bool aEtudier, Dictionary<string, (int Dossier, int? Rattache)> dossiers)
    {
        string T(string c) => FormeLigne.Texte(r, c).Trim();
        var (id, signale) = (T("Id"), new ParametresV2(T("NomSignale")));
        var rattache = r["IdBeneficiaireEffectif"] is DBNull ? (int?)null : Convert.ToInt32(r["IdBeneficiaireEffectif"], CultureInfo.InvariantCulture);
        if (aEtudier && T("TypeDivergence") != DivergencesBeneficiaires.Absence) dossiers[id] = (Convert.ToInt32(r["IdDossier"], CultureInfo.InvariantCulture), rattache);
        var vise = $"{signale.Lire("Nom")} {signale.Lire("Prenoms")}".Trim();
        var precisions = FormeLigne.Joindre($"Signalement n° {T("Numero")} du {FormeLigne.Date(FormeLigne.DateDe(r, "CreeLe"))}", T("Demandeur") is { Length: > 0 } d ? $"demandeur {d}" : null, T("Detail"),
            vise.Length > 0 ? $"vise {vise}" : null, aEtudier ? Avis(T("Rapport"), rattache is not null) is { Length: > 0 } a ? a : null : T("EtatAvancement") == "Accepte" ? "accepté" : "refusé",
            T("Description") is { Length: > 0 } texte ? $"« {texte.ReplaceLineEndings(" ")} »" : null, FormeLigne.DateDe(r, "DateRadiation") is { } radie ? $"radié le {FormeLigne.Date(radie)}" : null);
        return new LigneLue(FormeLigne.Joindre(T("Denomination"), FormeLigne.NumeroGestion(T("NumeroGestion"))), precisions, aEtudier ? Recus : AEnvoyer, aEtudier ? "AFaire" : "EnCours", aEtudier ? [] : [0]) { Id = id };
    }
}
