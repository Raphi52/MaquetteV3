using RigV3.Serveur.Import;

namespace RigV3.Bancs;

/// <summary>
/// LES ANNONCES LEGALES D'UN JEU (lot 24 du plan-ed72ac5b, 01/01/2027 ; EDI-027) : chaque table des cartes Import.Annonces se pose, se corrige et se relit sous ses noms de RIG v2, comme une procedure
/// (LiensDuJeu.Procedures.cs) : jeu.AnnonceV2 (BODACC), jeu.BordereauV2 (BORDEREAU), jeu.TypeAnnonceV2 (TYPE_BODACC), jeu.AnnonceContenuV2 (BODACC_RCS_XML)... En plus :
///   - LES DEUX SUPPORTS D'UNE MEME TABLE ont chacun leur vue : jeu.AnnonceJournalV2 (PUBLICITE), jeu.BordereauJournalV2 (BORDEREAU_JAL), jeu.TypeAnnonceJournalV2 (TYPE_JAL) ;
///   - une annonce du BODACC garde son numero, celle d'un journal est decalee de <see cref="Decalage"/> et se lit sous son numero V2, comme le code la nomme ;
///   - ce qu'Infogreffe a fait d'une annonce (BDCCR_INFOG_ETAT) se relit sur sa transmission, sans s'y ecrire.
/// </summary>
internal static partial class LiensDuJeu
{
    private static bool EstAnnonce(CarteTable t) => Annonces.Tables.Any(a => a.V2 == t.V2);

    private static bool EstDunJournal(CarteTable t) => t.V2 is "PUBLICITE" or "BORDEREAU_JAL" or "TYPE_JAL";

    /// <summary>La vue d'une carte : le nom de sa table V3, et son support quand deux tables de RIG v2 s'y reunissent.</summary>
    private static string Nom(CarteTable t) => EstDunJournal(t) ? t.V3 + "Journal" : t.V3;

    /// <summary>Un type d'annonce se nomme par son code et son support : sa table n'est pas une liste de codes.</summary>
    private static bool EstUnTypeDAnnonce(CarteTable t) => t.V3 == "TypeAnnonce";

    private static string NumeroDuJournal(string alias) => $"ISNULL(TRY_CONVERT(int, {alias}.IdV2), {alias}.Id)";

    private static string LaLigneDuJournal(string table, string numero) => $"ISNULL((SELECT j.Id FROM edi.{table} AS j WHERE j.Support = N'Journal' AND {NumeroDuJournal("j")} = {numero}), {numero} + {Decalage})";

    private static string SonNumeroV2(string table, string colonne) => $"(SELECT {NumeroDuJournal("j")} FROM edi.{table} AS j WHERE j.Id = f.{colonne})";

    private static IEnumerable<CarteTable> LesAnnonces => Annonces.Tables.Select(t => (CarteTable)(t.V2 switch
    {
        "PUBLICITE" => t with
        {
            Colonnes = [("PBLCT_ID_PBLCT", "Id"), .. t.Colonnes],
            Rendues = new() { ["PBLCT_ID_PBLCT"] = NumeroDuJournal("f"), ["PBLCT_ID_BRDRJ"] = SonNumeroV2("Bordereau", "IdBordereau"), ["PBLCT_ID_PREC_JAL"] = SonNumeroV2("Annonce", "IdAnnoncePrecedente"), ["PBLCT_TYPE_PUBLICITE"] = "CAST(N'JAL' AS nvarchar(10))" },
        },
        "BORDEREAU_JAL" => t with { Colonnes = [("BRDRJ_ID_BRDRJ", "Id"), .. t.Colonnes], Rendues = new() { ["BRDRJ_ID_BRDRJ"] = NumeroDuJournal("f") } },
        "BORDEREAU" => t with { Rendues = new() { ["BRDRC_DATE_TRANSMISSION"] = "CONVERT(nvarchar(24), f.TransmisLe, 103) + ' ' + CONVERT(nvarchar(8), f.TransmisLe, 108)" } },   // le texte de RIG v2
        "BODACC" => t with
        {
            Rendues = new()
            {
                ["BDCCR_INFOG_ETAT"] = "(SELECT CASE i.Etat WHEN N'SansObjet' THEN '0' WHEN N'AEnvoyer' THEN '1' WHEN N'Envoyee' THEN '2' WHEN N'Acceptee' THEN '3' WHEN N'EnErreur' THEN '8' WHEN N'Rejetee' THEN '9' END "
                    + "FROM edi.Transmission AS i WHERE i.Partenaire = N'Infogreffe' AND i.IdAnnonce = f.Id)",
            },
        },
        _ => t,
    }));

    /// <summary>La ligne que le jeu nomme <paramref name="numero"/>, dans une table que deux supports se partagent.</summary>
    private static string? LaLigneDeLAnnonce(CarteTable t, string d, string numero) => !EstAnnonce(t) ? null
        : EstUnTypeDAnnonce(t) ? $"{d}.Support = N'{(EstDunJournal(t) ? "Journal" : "Bodacc")}' AND {d}.Code = {numero}"
        : EstDunJournal(t) ? $"{d}.Support = N'Journal' AND {NumeroDuJournal(d)} = {numero}" : null;

    /// <summary>Ce que la carte tire d'ailleurs que d'une colonne (le support, le partenaire, l'etat que disent les dates), et le numero neuf d'une ligne de journal.</summary>
    private static (string V3, string Valeur)[] EnPlusDeLAnnonce(CarteTable t) =>
    [
        .. ((Recommandes.Table)t).Complements.Select(c => (c.V3, c.Conversion!.Sql(c.V2))),
        .. EstUnTypeDAnnonce(t) ? [("Id", $"(SELECT j.Id FROM {t.Cible} AS j WHERE {LaLigneDeLAnnonce(t, "j", "i." + t.CleV2)})")] : Array.Empty<(string, string)>(),
        .. EstDunJournal(t) && !EstUnTypeDAnnonce(t) ? [("IdV2", $"CAST(i.{t.CleV2} AS nvarchar(50))"), ("TableV2", $"CASE WHEN i.{t.CleV2} IS NOT NULL THEN N'{t.V2}' END")] : Array.Empty<(string, string)>(),
    ];

    private static string? DiteParLAnnonce(CarteTable t, (string V2, string V3) c, string i) => c.V2 switch
    {
        "PBLCT_ID_PBLCT" or "BRDRJ_ID_BRDRJ" => $"{i}.{c.V2} + {Decalage}",
        "PBLCT_ID_BRDRJ" => LaLigneDuJournal("Bordereau", $"{i}.{c.V2}"),
        "PBLCT_ID_PREC_JAL" => LaLigneDuJournal("Annonce", $"{i}.{c.V2}"),
        "BRDRC_DATE_TRANSMISSION" or "BRDRJ_DATE_MIN" or "BRDRJ_DATE_MAX" => t.Conversions[c.V2].Sql($"{i}.{c.V2}"),
        _ => null,
    };

    /// <summary>L'etat d'un envoi a l'INPI suit ses dates.</summary>
    private static string EtatDeLEnvoi(CarteTable t) => t.V2 != "INPI_TRANS_DEPOT_IMR" ? ""
        : $" UPDATE d SET Etat = {((Recommandes.Table)t).Complements.Single(c => c.V3 == "Etat").Conversion!.Sql("")} FROM {t.Cible} AS d JOIN inserted AS i ON i.{t.CleV2} = d.Id;";
}
