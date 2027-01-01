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

    internal sealed record Debiteur(int Id, short Ordre, int? IdEntreprise, int? IdAdresse, string Civilite, string Designation, string Patronyme, string Prenoms,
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

    /// <summary>Le numero de la facture d'un lot « l ». Sans numero ecrit sur le lot, il se lit sur la facture de sa demande : RIG v2 n'en gardait que 9 signes,
    /// et un numero plus long (« V3-26-000123 ») n'y entrait pas.</summary>
    internal const string FactureDuLot = """
        COALESCE(NULLIF(RTRIM(l.NumeroFacture), ''), (SELECT TOP (1) f.NumeroFacture FROM rcs.Demande AS df JOIN fac.Facture AS f ON f.NumeroDemande = df.NumeroDemande
            WHERE df.Id = l.IdDemande ORDER BY f.NumeroFacture), '')
        """;

    /// <summary>L'ordre de la liste de RIG v2 (EdiImChargerLot.sql) : c'est aussi l'ordre des lots d'une facture.</summary>
    internal const string OrdreLots = "l.RecuLe, c.Nom, l.NumeroEdi";

    internal static async Task<List<Lot>> LotsAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var lots = new List<Lot>();
        if (ids.Count == 0) return lots;
        await using var r = await LectureV2.LireAsync(cn, tx, $"""
            SELECT l.Id, l.NumeroEdi, l.Etat, l.RecuLe, {FactureDuLot} AS NumeroFacture, c.Civilite, c.Nom, c.IdAdresse
            FROM edi.LotInscription AS l LEFT JOIN edi.CreancierEmetteur AS c ON c.Id = l.IdCreancierEmetteur
            WHERE l.Id IN (SELECT CONVERT(int, value) FROM OPENJSON(@ids)) ORDER BY {OrdreLots}
            """, ct, Liste(ids));
        while (await r.ReadAsync(ct))
            lots.Add(new Lot(r.GetInt32(0), T(r, "NumeroEdi"), T(r, "Etat"), D(r, "RecuLe"), T(r, "Civilite"), T(r, "Nom"),
                             N(r, "IdAdresse"), T(r, "NumeroFacture")));
        return lots;
    }

    /// <summary>Les inscriptions recues dont l'identifiant (<paramref name="parLot"/> faux) ou le lot est dans <paramref name="ids"/>, dans l'ordre de leur numero recu.</summary>
    internal static async Task<List<Recue>> RecuesAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyCollection<int> ids, bool parLot, CancellationToken ct)
    {
        var filtre = $"i.{(parLot ? "IdLotInscription" : "Id")} IN (SELECT CONVERT(int, value) FROM OPENJSON(@ids))";
        if (ids.Count == 0) return [];
        var debiteurs = new Dictionary<int, List<Debiteur>>();
        await using (var r = await LectureV2.LireAsync(cn, tx, $"""
            SELECT d.* FROM edi.DebiteurRecu AS d JOIN edi.InscriptionRecue AS i ON i.Id = d.IdInscriptionRecue WHERE {filtre} ORDER BY d.Ordre, d.Id
            """, ct, Liste(ids)))
            while (await r.ReadAsync(ct))
            {
                var inscription = Convert.ToInt32(r["IdInscriptionRecue"], CultureInfo.InvariantCulture);
                if (!debiteurs.TryGetValue(inscription, out var liste)) debiteurs[inscription] = liste = [];
                liste.Add(new Debiteur(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), Convert.ToInt16(r["Ordre"], CultureInfo.InvariantCulture), N(r, "IdIdentite"),
                    N(r, "IdAdresse"), T(r, "Civilite"), T(r, "Designation"), T(r, "Patronyme"),
                    T(r, "Prenoms"), T(r, "NomConjoint"), T(r, "Denomination"), T(r, "Siren"), T(r, "FormeJuridique"), T(r, "LibelleFormeJuridique"),
                    T(r, "Activite")));
            }
        var recues = new List<Recue>();
        await using (var r = await LectureV2.LireAsync(cn, tx, $"""
            SELECT i.*, t.Libelle AS LibelleType, t.LibelleDeveloppe AS DeveloppeType, m.Libelle, dm.NumeroDemande AS DMND_NUM_DEMANDE
            FROM edi.InscriptionRecue AS i LEFT JOIN rcs.TypeSurete AS t ON t.Code = i.TypeSurete
            LEFT JOIN edi.MotifRejetInscription AS m ON m.Code = i.MotifRejet
            LEFT JOIN rcs.Demande AS dm ON dm.Id = i.IdDemande WHERE {filtre} ORDER BY i.NumeroEdi, i.Id
            """, ct, Liste(ids)))
            while (await r.ReadAsync(ct))
            {
                var id = Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture);
                recues.Add(new Recue(id, Convert.ToInt32(r["IdLotInscription"], CultureInfo.InvariantCulture), T(r, "NumeroEdi"), T(r, "TypeSurete"), LecteurRechercheInscriptions.Clair(T(r, "LibelleType"), T(r, "TypeSurete")),
                    T(r, "DeveloppeType"), D(r, "DateInscription"), D(r, "DateExpiration"), T(r, "Etat"), T(r, "MotifRejet"), T(r, "Libelle"),
                    T(r, "DescriptionBien"), r["MontantTotal"] is decimal m ? m : null, T(r, "Monnaie"), D(r, "DateCommentaire"), T(r, "TexteCommentaire"),
                    r["EstCommentairePubliable"] is true, T(r, "ReferenceContrat"), T(r, "NumeroInscription"), T(r, "DMND_NUM_DEMANDE"))
                    { Debiteurs = debiteurs.TryGetValue(id, out var siens) ? [.. siens] : [] });
            }
        return recues;
    }

    private static SqlParameter Liste(IEnumerable<int> ids) => new("@ids", $"[{string.Join(',', ids)}]");

    private static string T(SqlDataReader r, string colonne) => FormeLigne.Texte(r, colonne).Trim();
    private static DateTime? D(SqlDataReader r, string colonne) => FormeLigne.DateDe(r, colonne);
    private static int? N(SqlDataReader r, string colonne) => r[colonne] is DBNull ? null : Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);
}
