using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Releve de compte » (PROC_RELCLI) : les comptes clients debiteurs a qui editer un releve. Mode d'emploi : LecteurEcran.cs. Plan
/// « RIG v3 100 % fonctionnel », lot 12, 27/11/2026. Le geste « Valider les soldes » : EcrivainRelevesClients.cs.
///
/// SOURCE (ancien RIG) : MetierReleveClient.DoSearch (D:\RigApplication\Source\RIG\DLL\Processus\PROC_RELCLI ; le Detail OPE de
/// proc_relcli.md, « 1bis. La requete de recherche », fait foi), aux criteres de l'ouverture (SearchCriteriaReleveClient.cs:15-18) :
///   - population : CLIEN_IS_COMPTE_PC = 0 et CLIEN_RELEVE_FACTURE = 1 (MetierReleveClient.cs:114) ; statut actif « A » ; types
///     Standard (TYPE 'C', GROUPE &lt;&gt; 'GR', pas de compte web) et Greffes (TYPE 'C', GROUPE 'GR') (:117-125) ;
///   - le DERNIER solde valide (CLIENT_SOLDE, le plus recent ; un client sans solde n'est pas liste, INNER JOIN) ;
///   - solde courant = ce solde + ventilations posterieures - factures TTC posterieures (:129-179), en decimal exact (money) ;
///   - debiteur au-dela du rompu du greffe : solde courant &lt;= -GRPAR_ROMPU (GREFFE_PARAMETRE, OPE_CRITERES.cs:30 ; 1,52 € par defaut
///     dans RIG_DEV, DF_GREFFE_PARAMETRE_GRPAR_ROMPU) ; ordre : code abrege. La V3 n'a pas de v2.GREFFE_PARAMETRE : ses colonnes
///     sont reprises une par ligne dans soc.ParametreGreffe (RepriseReglages.cs:14, SOC-003). fix-ok: mesure sur la copie de dev
///     (27/11/2026, « Invalid object name v2.GREFFE_PARAMETRE », erreur 500 a l'ecran) -- le rompu se lit dans soc.ParametreGreffe.
/// Dans la base V3, CLIENT est la fiche fac.ClientNomme (REC-013). GROUPES : Standard / Greffes. ETAT : AFaire « À éditer » (l'edition et
/// la validation des soldes n'ont pas de trace lue ici).
/// LES CRITERES (lot 24 du plan-30d57fd7, 31/12/2026 ; tag 2026.6.6, _BuildSearchQuery, MetierReleveClient.cs:462-548) : statut, type de compte dont
/// « Divers » (type D, groupe DS, hors web) et « Web » (type D, groupe DS, web), solde minimum. « Client » (abrege ou n° de compte) est le releve
/// ouvert sur un seul client depuis la facture ou le remboursement (IdClientUnique, :84-91, :476-500) : ce client quel que soit son type, son
/// statut ou son solde, un solde de depart 0 sans solde valide ; tout client de type D est alors « Divers » (_GetTypeClient, :1359-1367).
/// NON REPRIS (nomme) : l'apercu et l'edition des releves (etats Crystal, envoi par courriel) -- la raison en tete
/// d'EcrivainRelevesClients.cs.
/// </summary>
internal sealed class LecteurRelevesClients : IRechercheEcran
{
    public string Procedure => "PROC_RELCLI";

    internal const string Standard = "Standard", Greffes = "Greffes", Divers = "Divers", Web = "Web";
    internal const string CritereStatut = "Statut du compte", CritereType = "Type de compte", CritereSolde = "Solde minimum", CritereClient = "Client";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereStatut, CritereType, CritereSolde, CritereClient];

    // fix-ok: mesure au banc (27/11/2026) -- LectureV2.ExigerLecture refuse une requete qui commence par WITH (seul un SELECT passe) :
    // le dernier solde se lit en sous-requete (ROW_NUMBER), le meme calcul que la requete optimisee de la V2.
    private const string Requete = """
        SELECT TOP (@plafond) c.*, ISNULL(c.CLISO_MONTANT, 0) + c.Ventilations - c.Factures AS SoldeCourant, COUNT(*) OVER () AS Total
        FROM (SELECT cl.Id, cl.Abrege, cl.Nom, cl.NumeroCompte, cl.Groupe, cl.Type, cl.EstCompteWeb, ls.CLISO_DATE_SOLDE, ls.CLISO_MONTANT,
                     ISNULL((SELECT SUM(f.FACTU_MONTANT_TTC) FROM v2.FACTURE AS f WHERE f.FACTU_ID_CLIEN = cl.Id AND f.FACTU_DATE_CREATION >= ISNULL(ls.CLISO_DATE_SOLDE, '19000101')), 0) AS Factures,
                     ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = cl.Id AND v.VENTI_DATE_VENTILATION >= ISNULL(ls.CLISO_DATE_SOLDE, '19000101')), 0) AS Ventilations
              FROM fac.ClientNomme AS cl
              /*jointure*/ JOIN (SELECT IdClient AS CLISO_ID_CLIEN, DateSolde AS CLISO_DATE_SOLDE, Montant AS CLISO_MONTANT,
                                 ROW_NUMBER() OVER (PARTITION BY IdClient ORDER BY DateSolde DESC) AS rn
                          FROM fac.SoldeClient) AS ls ON ls.CLISO_ID_CLIEN = cl.Id AND ls.rn = 1
              WHERE 1 = 1 /*filtres*/) AS c
        WHERE 1 = 1 /*solde*/
        ORDER BY c.Abrege, c.Id
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        string jointure = "INNER", solde = "";
        if (recherche.Critere(CritereClient) is { } client)
        {
            f.Ajouter("cl.Abrege = @client OR cl.NumeroCompte = @client", ("@client", client.Trim()));
            jointure = "LEFT";
        }
        else
        {
            f.Ajouter("cl.EstComptePc = 0 AND cl.ReleveFacture = 1");
            // Un statut ou un type qui n'est pas de la liste ne trouve rien : il n'ouvre pas tout le fichier des clients.
            if (!Tous(recherche.Critere(CritereStatut)))
                f.Ajouter("cl.Statut = @statut", ("@statut", Choix(recherche.Critere(CritereStatut), StatutActif, StatutSommeil, StatutBloque) switch
                    { null or StatutActif => "A", StatutSommeil => "S", StatutBloque => "B", _ => "-" }));
            const string standard = "(cl.Type = 'C' AND cl.Groupe <> 'GR' AND cl.EstCompteWeb = 0)", greffes = "(cl.Type = 'C' AND cl.Groupe = 'GR' AND cl.EstCompteWeb = 0)",
                         divers = "(cl.Type = 'D' AND cl.Groupe = 'DS' AND cl.EstCompteWeb = 0)", web = "(cl.Type = 'D' AND cl.Groupe = 'DS' AND cl.EstCompteWeb = 1)";
            f.Ajouter(Choix(recherche.Critere(CritereType), Standard, Greffes, Divers, Web) switch
            {
                null => $"{standard} OR {greffes}", Standard => standard, Greffes => greffes, Divers => divers, Web => web,
                var t when Tous(t) => $"{standard} OR {greffes} OR {divers} OR {web}", _ => "1 = 0",
            });
            solde = "AND ISNULL(c.CLISO_MONTANT, 0) + c.Ventilations - c.Factures <= -ISNULL(@mini, ISNULL((SELECT TOP (1) CONVERT(money, Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_ROMPU'), 1.52))";
        }
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("cl.Nom LIKE @texte OR cl.Abrege LIKE @texte OR cl.NumeroCompte LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        var requete = Requete.Replace("/*jointure*/", jointure, StringComparison.Ordinal).Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal)
                             .Replace("/*solde*/", solde, StringComparison.Ordinal);
        var mini = new SqlParameter("@mini", System.Data.SqlDbType.Money) { Value = (object?)MontantSaisi(recherche.Critere(CritereSolde)) ?? DBNull.Value };
        return LectureEcran.LireAsync(baseGreffe, requete, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond), mini));
    }

    internal const string StatutActif = "Actif", StatutSommeil = "Clôturé", StatutBloque = "Bloqué";

    /// <summary>La valeur de la liste que la saisie désigne, sans égard à la casse ni aux accents ; la saisie elle-même sinon.</summary>
    private static string? Choix(string? saisi, params string[] valeurs)
        => string.IsNullOrWhiteSpace(saisi) ? null
         : valeurs.FirstOrDefault(v => string.Compare(v, saisi.Trim(), System.Globalization.CultureInfo.InvariantCulture,
               System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) == 0) ?? saisi.Trim();

    private static bool Tous(string? saisi) => saisi?.Trim().Equals("Tous", StringComparison.OrdinalIgnoreCase) == true;

    private static decimal? MontantSaisi(string? saisi)
        => decimal.TryParse(saisi?.Replace(" ", "", StringComparison.Ordinal).Replace("€", "", StringComparison.Ordinal).Replace(',', '.'),
            System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var m) ? m : null;

    /// <summary>Le type montre (_GetTypeClient) : tout client de type D est divers, ou web.</summary>
    private static string TypeMontre(SqlDataReader r)
        => FormeLigne.Texte(r, "Type") == "D" ? CriteresConsultation.Vrai(r, "EstCompteWeb") ? Web : Divers
         : FormeLigne.Texte(r, "Groupe") == "GR" && !CriteresConsultation.Vrai(r, "EstCompteWeb") ? Greffes : Standard;

    private static LigneLue Ligne(SqlDataReader r)
    {
        var solde = CriteresConsultation.Decimal(r, "SoldeCourant") ?? 0m;
        var precisions = FormeLigne.Joindre(FormeLigne.Texte(r, "Abrege"), "compte " + FormeLigne.Texte(r, "NumeroCompte"),
            solde > 0 ? "solde créditeur " + CriteresConsultation.Euros(solde) : "solde débiteur " + CriteresConsultation.Euros(-solde),
            FormeLigne.DateDe(r, "CLISO_DATE_SOLDE") is null ? "aucun solde validé"
                : $"dernier solde validé le {FormeLigne.Date(FormeLigne.DateDe(r, "CLISO_DATE_SOLDE"))} : {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "CLISO_MONTANT"))}");
        return new LigneLue(FormeLigne.Texte(r, "Nom"), precisions, TypeMontre(r), "AFaire", [])
        {
            Id = FormeLigne.Texte(r, "Id"),
        };
    }
}
