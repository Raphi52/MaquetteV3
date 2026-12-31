using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.InscriptionsMasseV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La liste des lots recus et leurs fiches, pour « Inscriptions en masse » (PROC_INS_M ; EcrivainInscriptionsMasse dit les gestes). SOURCE : EdiImChargerLot.sql (la liste, ses
/// criteres, son ordre), EdiImSelectInscription.sql (les lignes d'un lot), EdiImSelectInfo*.sql (une inscription et son debiteur).
///
/// LA LISTE s'ouvre, comme dans RIG v2, sur les lots a traiter, traites et valides (cases « facturé » et « émis » decochees : ListeLots.vb). UNE RECHERCHE les cherche tous, sauf
/// si « État du lot » est choisi : RIG v2 ne trouvait pas un numero facture sans recocher sa case.
/// TROIS FICHES, selon l'identifiant : « L12 » le lot et ses lignes ; « I34 » une inscription, son debiteur recu et les entreprises du greffe qui lui ressemblent (son SIREN
/// d'abord, puis son nom : RechercherEntreprise, DetailsDebiteur.vb) ; « I34|carrefour » la meme, les entreprises cherchees sur ce texte (bouton « Rechercher »).
/// Le moteur de recherche est celui des Réquisitions (LectureEntreprisesRequi), comme RIG v2 partage RIG_CliSerL_Recherche.
/// </summary>
internal sealed class LecteurInscriptionsMasse : IRechercheEcran, IFicheEcran
{
    internal const string Groupe = "Lots d'inscriptions";
    internal const string CritereLot = "N° lot", CritereInscription = "N° inscription", CritereSiren = "SIREN débiteur", CritereDepuis = "Date d'arrivée à partir du",
        CritereJusqua = "Date d'arrivée jusqu'au", CritereEtat = "État du lot";
    internal const string SectionLot = "Lot", SectionLignes = "Inscriptions du lot", SectionRecue = "Inscription reçue", SectionEntreprises = "Entreprises trouvées", SectionListes = "Listes";
    private const int EntreprisesMax = 60;

    public string Procedure => EcrivainInscriptionsMasse.CodeProcedure;
    public IReadOnlyCollection<string> Criteres { get; } = [CritereLot, CritereInscription, CritereSiren, CritereDepuis, CritereJusqua, CritereEtat];

    /// <summary>L'etat de la ligne de l'ecran : les gestes de chacun sont dans le descripteur (EtatsGestes).</summary>
    internal static string EtatEcran(string etat) => etat switch { "A" => "AFaire", "T" => "EnCours", "V" => "Validee", "F" => "Facture", _ => "Emis" };

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ListeAsync(baseGreffe, "l.IMLOT_ETAT_TRAITEMENT IN ('A', 'T', 'V')", plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var conditions = new List<string>();
        var parametres = new List<SqlParameter>();
        void Si(string? valeur, string condition, string nom, Func<string, object> lire)
        {
            if (valeur is null) return;
            conditions.Add(condition);
            parametres.Add(new SqlParameter(nom, lire(valeur)));
        }
        // Plusieurs numeros colles : separes par « ; » dans RIG v2, ici aussi par une virgule ou un espace.
        Si(recherche.Critere(CritereLot), "l.IMLOT_NUMERO_EDI IN (SELECT value FROM OPENJSON(@lots))", "@lots",
            v => System.Text.Json.JsonSerializer.Serialize(v.ToUpperInvariant().Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries)));
        const string dansLot = "EXISTS (SELECT 1 FROM v2.EDI_IM_INSCRIPTION AS i LEFT JOIN v2.EDI_IM_DEBITEUR AS d ON d.IMDEB_ID_IMINS = i.IMINS_ID_IMINS WHERE i.IMINS_ID_IMLOT = l.IMLOT_ID_IMLOT AND ";
        Si(recherche.Critere(CritereInscription), dansLot + "@inscription IN (i.IMINS_NUM_INSCRIPTION, i.IMINS_NUMERO_EDI))", "@inscription", v => v);
        Si(recherche.Critere(CritereSiren), dansLot + "d.IMDEB_NUM_SIREN = @siren)", "@siren", v => v.Replace(" ", "", StringComparison.Ordinal));
        Si(recherche.Critere(CritereDepuis), "l.IMLOT_DATE_ARRIVEE >= @depuis", "@depuis", v => CreationV2.Date(v) ?? DateTime.MaxValue);
        Si(recherche.Critere(CritereJusqua), "l.IMLOT_DATE_ARRIVEE <= @jusqua", "@jusqua", v => CreationV2.Date(v) ?? new DateTime(1753, 1, 1));
        Si(recherche.Critere(CritereEtat), "l.IMLOT_ETAT_TRAITEMENT = @etat", "@etat", v => new[] { "A", "T", "V", "F", "E" }.FirstOrDefault(e => LibelleEtat(e) == v) ?? "");
        Si(string.IsNullOrWhiteSpace(recherche.Texte) ? null : recherche.Texte, $"(l.IMLOT_NUMERO_EDI LIKE @texte OR c.IMCRN_NOM LIKE @texte OR {FactureDuLot} LIKE @texte OR " + dansLot +
            "(i.IMINS_NUM_INSCRIPTION LIKE @texte OR i.IMINS_NUMERO_EDI LIKE @texte OR d.IMDEB_DENOMINATION LIKE @texte OR d.IMDEB_DESIGNATION LIKE @texte OR d.IMDEB_NUM_SIREN LIKE @texte)))",
            "@texte", FormeLigne.Contient);
        return conditions.Count == 0 ? LireAsync(baseGreffe, aujourdhui, plafond, ct) : ListeAsync(baseGreffe, string.Join(" AND ", conditions), plafond, ct, [.. parametres]);
    }

    private static Task<LignesLues> ListeAsync(SqlConnection baseGreffe, string filtre, int plafond, CancellationToken ct, params SqlParameter[] parametres)
        => LectureEcran.LireAsync(baseGreffe, $"""
            SELECT x.*, u.Login FROM (SELECT TOP (@plafond) l.IMLOT_ID_IMLOT, l.IMLOT_NUMERO_EDI, l.IMLOT_ETAT_TRAITEMENT, l.IMLOT_DATE_ARRIVEE, {FactureDuLot} AS IMLOT_NUMERO_FACTURE, l.IMLOT_ID_UTLST, c.IMCRN_CIVILITE, c.IMCRN_NOM,
                COUNT(*) OVER () AS Total, ROW_NUMBER() OVER (ORDER BY {OrdreLots}) AS Rang FROM v2.EDI_IM_LOT AS l LEFT JOIN v2.EDI_IM_CREANCIER AS c ON c.IMCRN_ID_IMCRN = l.IMLOT_ID_IMCRN
                WHERE {filtre} ORDER BY {OrdreLots}) AS y
            CROSS APPLY (SELECT y.*, n.* FROM (SELECT SUM(CASE WHEN i.IMINS_ETAT_TRAITEMENT = 'A' THEN 1 ELSE 0 END) AS EnAttente, SUM(CASE WHEN i.IMINS_ETAT_TRAITEMENT = 'V' THEN 1 ELSE 0 END) AS Acceptees,
                SUM(CASE WHEN i.IMINS_ETAT_TRAITEMENT = 'N' THEN 1 ELSE 0 END) AS Rejetees, MAX(t.Libelle) AS LibelleType, MAX(i.IMINS_TYPE_INSCRIPTION) AS CodeType, COUNT(DISTINCT i.IMINS_TYPE_INSCRIPTION) AS Types
                FROM v2.EDI_IM_INSCRIPTION AS i LEFT JOIN rcs.TypeSurete AS t ON t.Code = i.IMINS_TYPE_INSCRIPTION WHERE i.IMINS_ID_IMLOT = y.IMLOT_ID_IMLOT) AS n) AS x
            OUTER APPLY (SELECT TOP (1) CompteWindows AS Login FROM soc.Compte WHERE IdV2 = x.IMLOT_ID_UTLST ORDER BY Id) AS u ORDER BY x.Rang
            """, r =>
        {
            var etat = FormeLigne.Texte(r, "IMLOT_ETAT_TRAITEMENT").Trim();
            string N(string colonne) => r[colonne] is DBNull ? "0" : Convert.ToString(r[colonne], CultureInfo.InvariantCulture)!;
            static string Accord(string nombre, string mot) => $"{nombre} {mot}{(nombre is "0" or "1" ? "" : "s")}";
            var (numero, facture) = (FormeLigne.Texte(r, "IMLOT_NUMERO_EDI"), FormeLigne.Texte(r, "IMLOT_NUMERO_FACTURE").Trim());
            var creancier = AvecCivilite(FormeLigne.Texte(r, "IMCRN_CIVILITE").Trim(), FormeLigne.Texte(r, "IMCRN_NOM"));
            var type = r["Types"] is int and > 1 ? "Plusieurs types" : LecteurRechercheInscriptions.Clair(FormeLigne.Texte(r, "LibelleType").Trim(), FormeLigne.Texte(r, "CodeType"));
            var arrive = FormeLigne.DateDe(r, "IMLOT_DATE_ARRIVEE");
            return new LigneLue(FormeLigne.Joindre(numero, creancier), FormeLigne.Joindre(FormeLigne.Date(arrive), type, $"{N("EnAttente")} à traiter", Accord(N("Acceptees"), "acceptée"),
                Accord(N("Rejetees"), "rejetée"), facture.Length > 0 ? $"facture {facture}" : null), Groupe, EtatEcran(etat), [])
            {
                Id = PrefixeLot + Convert.ToString(r["IMLOT_ID_IMLOT"], CultureInfo.InvariantCulture),
                Valeurs = [numero, creancier, FormeLigne.DateFiche(arrive), type, N("EnAttente"), N("Acceptees"), N("Rejetees"), facture, FormeLigne.Texte(r, "Login")],
                Filtres = new Dictionary<string, string> { [LigneLue.NatureFiltre] = type, [CritereEtat] = LibelleEtat(etat) },
            };
        }, ct, [.. parametres, new SqlParameter("@plafond", plafond)]);

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        var parties = id.Split('|', 2);
        return Identifiant(parties[0], PrefixeLot) is { } lot ? await FicheLotAsync(baseGreffe, id, lot, ct)
            : Identifiant(parties[0], PrefixeInscription) is { } recue ? await FicheRecueAsync(baseGreffe, id, recue, parties.ElementAtOrDefault(1)?.Trim(), ct) : null;
    }

    private static string Montant(Recue i) => i.Montant is { } m ? $"{m.ToString("0.00", CultureInfo.InvariantCulture)}" : "";

    private async Task<FicheEcran?> FicheLotAsync(SqlConnection cn, string id, int idLot, CancellationToken ct)
    {
        if ((await LotsAsync(cn, null, [idLot], ct)).SingleOrDefault() is not { } lot) return null;
        var recues = await RecuesAsync(cn, null, [idLot], true, ct);
        var (travail, reception, suivant) = (await UneAsync(cn, "SELECT CONVERT(varchar(10), DateTravail, 23) FROM ref.DateTravail WHERE Code = 'WINS' AND EstActif = 1", ct),
            await UneAsync(cn, "SELECT Valeur FROM soc.Reglage WHERE Code = 'IM_DATE_DERNIERE_RECEPTION'", ct), await UneAsync(cn, "SELECT Valeur FROM soc.Reglage WHERE Code = 'IM_AFFICHER_LOT_SUIVANT'", ct));
        return new FicheEcran(Procedure, id, FormeLigne.Joindre(lot.Numero, lot.Creancier),
        [
            new SectionFiche(SectionLot,
            [
                new("N° lot", lot.Numero), new("Créancier", lot.Creancier), new("Date d'arrivée", FormeLigne.DateFiche(lot.Arrive)), new("État", LibelleEtat(lot.Etat)), new("N° facture", lot.Facture),
                new("Date de travail", travail), new("Date de la dernière réception", CreationV2.Date(reception) is { } d ? FormeLigne.DateFiche(d)
                    : DateTime.TryParseExact(reception, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fr) ? FormeLigne.DateFiche(fr) : ""),
                new("Enchaîner sur le lot suivant", suivant.Trim() == "OUI" ? "oui" : ""),
            ]),
            new SectionFiche(SectionLignes,
            [
                new("Inscriptions", "")
                {
                    Colonnes = ["Identifiant", "N° reçu", "Type", "Débiteur", "SIREN", "Montant", "Décision", "N° inscription", "N° demande", "Motif de rejet"],
                    Lignes = [.. recues.Select(i => new[] { PrefixeInscription + i.Id.ToString(CultureInfo.InvariantCulture), i.Numero, i.LibelleType, i.Premier?.Nom ?? "", i.Premier?.Siren ?? "", Montant(i),
                        LibelleDecision(i.Etat), i.NumeroInscription, i.Demande, i.LibelleMotif })],
                },
            ]),
        ]) { LectureSeule = lot.Fige, Motif = lot.Fige ? $"lot {LibelleEtat(lot.Etat).ToLowerInvariant()}" : null };
    }

    private async Task<FicheEcran?> FicheRecueAsync(SqlConnection cn, string id, int idRecue, string? cherche, CancellationToken ct)
    {
        if ((await RecuesAsync(cn, null, [idRecue], false, ct)).SingleOrDefault() is not { } i || (await LotsAsync(cn, null, [i.IdLot], ct)).SingleOrDefault() is not { } lot) return null;
        var d = i.Premier;
        var fige = lot.Fige;
        ChampFiche S(string libelle, string? valeur) => new(libelle, valeur ?? "") { Modifiable = !fige };
        var retenue = i.Etat == "V" && d is { EntrepriseConnue: true, IdEntreprise: { } e } ? "E" + e.ToString(CultureInfo.InvariantCulture) : "";
        var trouvees = fige || d is null ? [] : await EntreprisesAsync(cn, d, cherche, ct);
        var lignes = trouvees.Select(x => new[]
        {
            (x.NonInscrit ? "N" : "D") + x.Id.ToString(CultureInfo.InvariantCulture), x.IdAdresse?.ToString(CultureInfo.InvariantCulture) ?? "", x.Designation, FormeLigne.Joindre(x.Adresse, $"{x.CodePostal} {x.Ville}"),
            x.Siren, x.Gestion, x.NbInscriptions.ToString(CultureInfo.InvariantCulture), x.ProcedureCollective ? "oui" : "", x.Radie ? "oui" : "", x.Personne, x.TypeAdresse,
        }).ToList();
        if (retenue.Length > 0)
            lignes.Insert(0, [retenue, d!.IdAdresse?.ToString(CultureInfo.InvariantCulture) ?? "", d.Nom, await AdresseAsync(cn, d.IdAdresse, ct), d.Siren, "", "", "", "", d.Civilite == "PM" ? "PM" : "PP", "retenue"]);
        return new FicheEcran(Procedure, id, FormeLigne.Joindre(i.Numero, d?.Nom),
        [
            new SectionFiche(SectionRecue,
            [
                new("N° reçu", i.Numero), new("Type", i.LibelleType), new("Montant", Montant(i)), new("Monnaie", i.Monnaie), new("Date d'expiration", FormeLigne.DateFiche(i.Expiration)),
                new("Référence du contrat", i.Reference), new("Description du bien", i.Description), new("N° inscription", i.NumeroInscription), new("Adresse reçue", await AdresseAsync(cn, d?.IdAdresse, ct)),
                new("Forme juridique reçue", d?.LibelleForme ?? ""),
            ]),
            new SectionFiche(EcrivainInscriptionsMasse.SectionDebiteur,
            [
                S(EcrivainInscriptionsMasse.ChampSiren, d?.Siren), S(EcrivainInscriptionsMasse.ChampCivilite, d?.Civilite),
                S(EcrivainInscriptionsMasse.ChampDenomination, d is null ? "" : d.Denomination.Length > 0 ? d.Denomination : d.Designation),
                S(EcrivainInscriptionsMasse.ChampDesignation, d is null ? "" : d.Designation.Length > 0 ? d.Designation : d.Denomination), S(EcrivainInscriptionsMasse.ChampPatronyme, d?.Patronyme),
                S(EcrivainInscriptionsMasse.ChampPrenoms, d?.Prenoms), S(EcrivainInscriptionsMasse.ChampNomUsage, d?.NomConjoint), S(EcrivainInscriptionsMasse.ChampForme, d?.FormeJuridique),
                S(EcrivainInscriptionsMasse.ChampActivite, d?.Activite), S(EcrivainInscriptionsMasse.ChampEntreprise, retenue), S(EcrivainInscriptionsMasse.ChampNouvelle, ""),
                S(EcrivainInscriptionsMasse.ChampAdresse, d?.IdAdresse?.ToString(CultureInfo.InvariantCulture)),
            ]),
            new SectionFiche(SectionEntreprises,
            [
                new("Entreprises", "")
                    { Colonnes = ["Entreprise", "Adresse", "Nom", "Adresse en clair", "SIREN", "Numéro", "Inscriptions", "Procédure", "Radié", "Personne", "Nature"], Lignes = [.. lignes] },
            ]),
            new SectionFiche(EcrivainInscriptionsMasse.SectionDecision,
            [
                S(EcrivainInscriptionsMasse.ChampDecision, i.Etat == "N" ? EcrivainInscriptionsMasse.Rejetee : i.Etat == "V" ? EcrivainInscriptionsMasse.Acceptee : ""),
                S(EcrivainInscriptionsMasse.ChampMotif, i.Motif.Length > 0 ? $"{i.Motif} · {i.LibelleMotif}" : ""), S(EcrivainInscriptionsMasse.ChampCommentaire, i.Commentaire),
                S(EcrivainInscriptionsMasse.ChampDateCommentaire, FormeLigne.DateFiche(i.DateCommentaire)), S(EcrivainInscriptionsMasse.ChampPubliable, FormeLigne.Case(i.Publiable)),
            ]),
            new SectionFiche(SectionListes,
            [
                new("Motifs de rejet", "") { Colonnes = ["Motif"], Lignes = await CodesAsync(cn, "SELECT CONCAT(CONVERT(varchar(18), IMREJ_VALEUR), ' · ', RTRIM(IMREJ_LIBELLE)) FROM v2.EDI_IM_MOTIF_REJET ORDER BY IMREJ_VALEUR", ct) },
                new("Civilités", "") { Colonnes = ["Civilité"], Lignes = await CodesAsync(cn, "SELECT Code FROM ref.Civilite WHERE Code <> 'ND' ORDER BY Code", ct) },
            ]),
        ]) { LectureSeule = fige, Motif = fige ? $"lot {LibelleEtat(lot.Etat).ToLowerInvariant()}" : null };
    }

    /// <summary>Les entreprises du greffe qui ressemblent au debiteur : son SIREN, puis son nom si aucune ne le porte ; ou celles du texte cherche.</summary>
    internal static async Task<EntrepriseLue[]> EntreprisesAsync(SqlConnection cn, Debiteur d, string? cherche, CancellationToken ct)
    {
        async Task<EntrepriseLue[]> Q(string nom, string siren) => nom.Length + siren.Length == 0 ? []
            : (await LectureEntreprisesRequi.LireAsync(cn, new RechercheEntreprises(nom, siren, "", "", "", "", true, EntreprisesMax, NonInscrits: true, Moteur: true, TousEtablissements: true), ct)).Lignes;
        if (cherche is { Length: > 0 })
            return cherche.Replace(" ", "", StringComparison.Ordinal) is { Length: 9 } s && s.All(char.IsAsciiDigit) ? await Q("", s) : await Q(cherche, "");
        var parSiren = d.Siren is { Length: 9 } and not "000000000" ? await Q("", d.Siren) : [];
        return parSiren.Length > 0 ? parSiren : await Q(d.Denomination.Length > 0 ? d.Denomination : $"{d.Patronyme} {d.Prenoms}".Trim(), "");
    }

    internal static async Task<string> AdresseAsync(SqlConnection cn, int? id, CancellationToken ct) => id is null ? ""
        : await UneAsync(cn, $"SELECT LTRIM(CONCAT(NULLIF(RTRIM(CONCAT_WS(' ', NULLIF(NumeroVoie, ''), NULLIF(TypeVoie, ''), NULLIF(NomVoie, ''), NULLIF(SuiteAdresse, ''))), '') + ' · ', CodePostal, ' ', Localite)) FROM rcs.Adresse WHERE Id = {id.Value.ToString(CultureInfo.InvariantCulture)}", ct);

    private static async Task<string> UneAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(cn, sql, ct);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : "";
    }

    internal static async Task<string[][]> CodesAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        var codes = new List<string[]>();
        await using var r = await LectureV2.LireAsync(cn, sql, ct);
        while (await r.ReadAsync(ct)) codes.Add([r.GetString(0)]);
        return [.. codes];
    }
}
