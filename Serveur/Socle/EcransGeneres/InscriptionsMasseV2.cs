using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES INSCRIPTIONS EN MASSE D'INS_M, telles que les tables EDI_IM_* de RIG v2 les portent (lot 11 du plan-9ec7f16d, 23/12/2026) : un LOT envoye par un
/// creancier (Docapost, EdiInscriptionInsMEdiEntrant.cs), ses inscriptions, leurs debiteurs. Lu ici pour l'ecran (LecteurInscriptionsMasse) et pour ses
/// gestes (EcrivainInscriptionsMasse) : une seule lecture, la meme regle des etats.
///
/// L'ETAT DU LOT (EdiImChargerLot.sql) : A a traiter, T traite (toutes ses lignes acceptees ou rejetees, EdiImUpdateLot.sql), V valide dans RIG, F facture,
/// E emis (renvoye au creancier). L'ETAT D'UNE INSCRIPTION : A en attente, V acceptee, N rejetee, R reservee (jamais posee par l'ecran de RIG v2).
/// </summary>
internal static class InscriptionsMasseV2
{
    /// <summary>L'identifiant d'une ligne de l'ecran : « L40506 », un lot ; « I90668 », une inscription recue.</summary>
    internal const char PrefixeLot = 'L', PrefixeInscription = 'I';

    internal sealed record Lot(int Id, string Numero, string Etat, DateTime? Arrive, string CiviliteCreancier, string NomCreancier, int? AdresseCreancier, string Facture)
    {
        /// <summary>LotsInscription.cls, Charger : « PM » n'est pas une civilite a ecrire.</summary>
        public string Creancier => AvecCivilite(CiviliteCreancier, NomCreancier);
        /// <summary>Le lot n'est plus modifiable : valide, facture ou emis (ListeInscriptions.vb, ChargerInfosLot).</summary>
        public bool Fige => Etat is "V" or "F" or "E";
    }

    internal sealed record Debiteur(int Id, short Ordre, int? IdEntreprise, bool EntrepriseConnue, int? IdAdresse, string Civilite, string Designation, string Patronyme, string Prenoms,
                                    string NomConjoint, string Denomination, string Siren, string FormeJuridique, string LibelleForme, string Activite)
    {
        /// <summary>Inscription.cls, RstToObj : NomPremierDebiteur.</summary>
        public string Nom => AvecCivilite(Civilite, Designation.Length > 0 ? Designation : Denomination);
    }

    internal sealed record Recue(int Id, int IdLot, string Numero, string Type, string LibelleType, string LibelleDeveloppe, DateTime? Date, DateTime? Expiration, string Etat, string Motif,
                                 string LibelleMotif, string Description, decimal? Montant, string Monnaie, DateTime? DateCommentaire, string Commentaire, bool Publiable, string Reference,
                                 string NumeroInscription, string Demande)
    {
        public Debiteur[] Debiteurs { get; init; } = [];
        public Debiteur? Premier => Debiteurs.FirstOrDefault(d => d.Ordre == 1) ?? Debiteurs.FirstOrDefault();
    }

    internal static string AvecCivilite(string civilite, string nom) => civilite is "" or "PM" or "ND" ? nom : $"{civilite} {nom}";

    internal static string LibelleEtat(string etat) => etat switch { "A" => "À traiter", "T" => "Traité, à valider", "V" => "Validé, à facturer", "F" => "Facturé", "E" => "Émis", _ => etat };

    internal static string LibelleDecision(string etat) => etat switch { "V" => "Acceptée", "N" => "Rejetée", "R" => "Réservée", _ => "En attente" };

    internal static int? Identifiant(string? id, char prefixe)
        => id is { Length: > 1 } && id[0] == prefixe && int.TryParse(id.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>Le numero de la facture d'un lot « l ». IMLOT_NUMERO_FACTURE ne tient que 9 signes (« 26-019110 ») : un numero V3 plus long (la serie provisoire « V3-26-000123 ») n'y
    /// entre pas, il se lit sur la facture de la demande du lot, que RIG v2 pose aussi (IMLOT_ID_DMND).</summary>
    internal const string FactureDuLot = """
        COALESCE(NULLIF(RTRIM(l.IMLOT_NUMERO_FACTURE), ''), (SELECT TOP (1) f.FACTU_NUMERO_FACTURE FROM rcs.Demande AS df JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = df.NumeroDemande
            WHERE df.Id = l.IMLOT_ID_DMND ORDER BY f.FACTU_NUMERO_FACTURE), '')
        """;

    /// <summary>L'ordre de la liste de RIG v2 (EdiImChargerLot.sql) : c'est aussi l'ordre des lots d'une facture.</summary>
    internal const string OrdreLots = "l.IMLOT_DATE_ARRIVEE, c.IMCRN_NOM, l.IMLOT_NUMERO_EDI";

    internal static async Task<List<Lot>> LotsAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var lots = new List<Lot>();
        if (ids.Count == 0) return lots;
        await using var r = await LectureV2.LireAsync(cn, tx, $"""
            SELECT l.IMLOT_ID_IMLOT, l.IMLOT_NUMERO_EDI, l.IMLOT_ETAT_TRAITEMENT, l.IMLOT_DATE_ARRIVEE, {FactureDuLot} AS IMLOT_NUMERO_FACTURE, c.IMCRN_CIVILITE, c.IMCRN_NOM, c.IMCRN_ID_ADRBS
            FROM v2.EDI_IM_LOT AS l LEFT JOIN v2.EDI_IM_CREANCIER AS c ON c.IMCRN_ID_IMCRN = l.IMLOT_ID_IMCRN
            WHERE l.IMLOT_ID_IMLOT IN (SELECT CONVERT(int, value) FROM OPENJSON(@ids)) ORDER BY {OrdreLots}
            """, ct, Liste(ids));
        while (await r.ReadAsync(ct))
            lots.Add(new Lot(r.GetInt32(0), T(r, "IMLOT_NUMERO_EDI"), T(r, "IMLOT_ETAT_TRAITEMENT"), D(r, "IMLOT_DATE_ARRIVEE"), T(r, "IMCRN_CIVILITE"), T(r, "IMCRN_NOM"),
                             N(r, "IMCRN_ID_ADRBS"), T(r, "IMLOT_NUMERO_FACTURE")));
        return lots;
    }

    /// <summary>Les inscriptions recues dont l'identifiant (<paramref name="parLot"/> faux) ou le lot est dans <paramref name="ids"/>, dans l'ordre de leur numero recu.</summary>
    internal static async Task<List<Recue>> RecuesAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyCollection<int> ids, bool parLot, CancellationToken ct)
    {
        var filtre = $"i.{(parLot ? "IMINS_ID_IMLOT" : "IMINS_ID_IMINS")} IN (SELECT CONVERT(int, value) FROM OPENJSON(@ids))";
        if (ids.Count == 0) return [];
        var debiteurs = new Dictionary<int, List<Debiteur>>();
        await using (var r = await LectureV2.LireAsync(cn, tx, $"""
            SELECT d.*, CASE WHEN e.Id IS NULL THEN 0 ELSE 1 END AS EntrepriseConnue FROM v2.EDI_IM_DEBITEUR AS d JOIN v2.EDI_IM_INSCRIPTION AS i ON i.IMINS_ID_IMINS = d.IMDEB_ID_IMINS
            LEFT JOIN rcs.Identite AS e ON e.Id = d.IMDEB_ID_RPRTR WHERE {filtre} ORDER BY d.IMDEB_NUM_ORDRE, d.IMDEB_ID_IMDEB
            """, ct, Liste(ids)))
            while (await r.ReadAsync(ct))
            {
                var inscription = Convert.ToInt32(r["IMDEB_ID_IMINS"], CultureInfo.InvariantCulture);
                if (!debiteurs.TryGetValue(inscription, out var liste)) debiteurs[inscription] = liste = [];
                liste.Add(new Debiteur(Convert.ToInt32(r["IMDEB_ID_IMDEB"], CultureInfo.InvariantCulture), Convert.ToInt16(r["IMDEB_NUM_ORDRE"], CultureInfo.InvariantCulture), N(r, "IMDEB_ID_RPRTR"),
                    Convert.ToInt32(r["EntrepriseConnue"], CultureInfo.InvariantCulture) == 1, N(r, "IMDEB_ID_ADRBS"), T(r, "IMDEB_CIVILITE"), T(r, "IMDEB_DESIGNATION"), T(r, "IMDEB_PATRONYME"),
                    T(r, "IMDEB_PRENOMS"), T(r, "IMDEB_NOM_CONJOINT"), T(r, "IMDEB_DENOMINATION"), T(r, "IMDEB_NUM_SIREN"), T(r, "IMDEB_FORME_JURIDIQUE_UTI"), T(r, "IMDEB_LIBELLE_FORME_JURI"),
                    T(r, "IMDEB_ACTIVITE")));
            }
        var recues = new List<Recue>();
        await using (var r = await LectureV2.LireAsync(cn, tx, $"""
            SELECT i.*, t.Libelle AS LibelleType, t.LibelleDeveloppe AS DeveloppeType, m.IMREJ_LIBELLE, dm.NumeroDemande AS DMND_NUM_DEMANDE
            FROM v2.EDI_IM_INSCRIPTION AS i LEFT JOIN rcs.TypeSurete AS t ON t.Code = i.IMINS_TYPE_INSCRIPTION
            LEFT JOIN v2.EDI_IM_MOTIF_REJET AS m ON m.IMREJ_VALEUR = TRY_CONVERT(numeric(18, 0), i.IMINS_MOTIF_REJET)
            LEFT JOIN rcs.Demande AS dm ON dm.Id = i.IMINS_ID_DMND WHERE {filtre} ORDER BY i.IMINS_NUMERO_EDI, i.IMINS_ID_IMINS
            """, ct, Liste(ids)))
            while (await r.ReadAsync(ct))
            {
                var id = Convert.ToInt32(r["IMINS_ID_IMINS"], CultureInfo.InvariantCulture);
                recues.Add(new Recue(id, Convert.ToInt32(r["IMINS_ID_IMLOT"], CultureInfo.InvariantCulture), T(r, "IMINS_NUMERO_EDI"), T(r, "IMINS_TYPE_INSCRIPTION"), LecteurRechercheInscriptions.Clair(T(r, "LibelleType"), T(r, "IMINS_TYPE_INSCRIPTION")),
                    T(r, "DeveloppeType"), D(r, "IMINS_DATE_INSCRIPTION"), D(r, "IMINS_DATE_EXPIRATION"), T(r, "IMINS_ETAT_TRAITEMENT"), T(r, "IMINS_MOTIF_REJET"), T(r, "IMREJ_LIBELLE"),
                    T(r, "IMINS_DESCRIPTION_BIEN"), r["IMINS_MONTANT_TOTAL"] is decimal m ? m : null, T(r, "IMINS_MONNAIE"), D(r, "IMINS_DATE_COMMENTAIRE"), T(r, "IMINS_TEXTE_COMMENTAIRE"),
                    r["IMINS_COMMENTAIRE_PUBLIABLE"] is true, T(r, "IMINS_REFERENCE_CONTRAT"), T(r, "IMINS_NUM_INSCRIPTION"), T(r, "DMND_NUM_DEMANDE"))
                    { Debiteurs = debiteurs.TryGetValue(id, out var siens) ? [.. siens] : [] });
            }
        return recues;
    }

    private static SqlParameter Liste(IEnumerable<int> ids) => new("@ids", $"[{string.Join(',', ids)}]");

    private static string T(SqlDataReader r, string colonne) => FormeLigne.Texte(r, colonne).Trim();
    private static DateTime? D(SqlDataReader r, string colonne) => FormeLigne.DateDe(r, colonne);
    private static int? N(SqlDataReader r, string colonne) => r[colonne] is DBNull ? null : Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);
}
