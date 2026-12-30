using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les EVENEMENTS DE PROCEDURE d'une instance que les gestes ecrivent comme RIG v2 (pcol.Evenement), ecrits ici une seule
/// fois pour tous les ecrivains : le Retour d'audience et les Convocations (lot 7), et les lots qui en auront besoin. Plan « RIG v3
/// 100 % fonctionnel », lot 7, 26/11/2026.
///
/// L'EVENEMENT SURVENU (EvenementProcedure.CreateEvenementProcedure, Outils\DLL\RigMetier\JUDICIAIRE\EvenementProcedure.cs:1721-1757,
/// survenu = vrai, expire = faux) : le code, la date sans l'heure, un numero source GUID, le type du code
/// (R_CODEEVEPRO_TYPE_EVE_PRO), la piece numerisee quand le code la demande pour une instance (R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
/// avec sa nature et son type de deposant GED) ; son numero d'ordre = le nombre d'evenements de l'instance une fois ajoute
/// (Instance.AddEvenementProcedure, Instance.cs:589-602).
///
/// L'EVENEMENT FUTUR LIE (EvenementProcedure.creationEvenementFutur, EvenementProcedure.cs:1769-1806, branche INSTANCE) : seulement
/// pour un survenu DATE (« Création d'évenement futur sur survenu », OPE_EVENEMENT.cs:1587-1608) dont le code porte un code futur
/// (R_CODEEVEPRO_CODE_EVE_PRO_FUTUR). Ses trois dates se calculent depuis la date du survenu avec les delais du code SURVENU
/// (Outils.CalculDateFixe/Maxi/MiniEveProSurvenuInstanceMesure, JUDICIAIRE\Fonctions diverses\Outils.cs:495-566) : les mois, sinon
/// les jours, sinon les semaines x 7, sinon pas de date. Puis IEntiteJudiciaireExtensions.AddEvenementProcedureFuturOuExpire
/// (Interfaces Internes\IEntiteJudiciaire.cs:159-197) : aucune date -> aucun evenement ; plusieurs -> la fixe, sinon la maxi, sinon
/// la mini ; l'evenement est cree au code futur, non survenu, non expire, sans date, avec ces dates (CreateEvenementProcedure : type
/// et piece numerisee lus sur le code FUTUR) ; numero d'ordre suivant ; EVNPR_NUMERO_SOURCE_EP_LIE = le numero source du survenu
/// (:1800). En masse (PROC_MJUDS, PROC_RETAUD\PROC_MJUDS\PROC_MJUDS.cs:1557-1576), chaque instance recoit une copie du survenu et de
/// ses futurs lies, chacun avec un GUID neuf, le futur lie au GUID du survenu copie : c'est ce qu'ecrit cette classe, instance par
/// instance.
///
/// LE PASSAGE EN SURVENU D'UN FUTUR (EvenementProcedure.PasserEnSurvenuEveProFutur, EvenementProcedure.cs:1968-1996 ; lot 11, le
/// retour d'un LRAR, PROC_RETOURLRAR) : l'evenement futur existant devient survenu a la date donnee, ses trois dates s'effacent, son
/// texte aussi (reconstruit par la V2 a l'enregistrement), ses champs de piece numerisee se reprennent du code (GererPiecesNum,
/// :2120-2149, branche instance : la piece si le code la demande, sa nature, son type et son nom de deposant GED) ; avec la creation
/// du futur, son propre futur lie se cree comme ci-dessus (creationEvenementFutur), lie a SON numero source.
///
/// LA CONVOCATION (EVNPR_TEXTE_CONVOC) d'un survenu d'instance (EvenementProcedure.Sauve, :2227-2234) : le modele du code
/// (R_CODEEVEPRO_TEXTE_CONVOC) recopie tel quel quand le code porte la convocation (R_CODEEVEPRO_AVEC_CONVOC), vide sinon. Ecrite par
/// SurvenuAsync, et par PasserEnSurvenuAsync quand un futur devient survenu (ConvocationAsync). Le code n'ajoute aucune salle : elle est
/// dans le modele (ConstructionTexteConvocation, :1401-1410).
///
/// LE TEXTE (EVNPR_TEXTE, EvenementProcedure.ConstructionTexte, :1332-1365, pose a l'enregistrement s'il est vide, :2245-2247) : « Le jj/mm/aaaa,
/// &lt;developpe&gt; » d'un survenu, « Au plus tôt le / Au plus tard le / Pour le ... » d'un futur (DepotsPcV2.TexteSurvenu, TexteAVenir), le developpe
/// du code (R_CODEEVEPRO_DEVELOPPE_EDIT). Repris au lot 2 du plan-9ec7f16d (22/12/2026) : l'ordonnance rejouee de D2607700698 le laissait vide,
/// RIG v2 le porte sur les 53 evenements NOP et OPPIECES des OPRAG de RIG_DEV depuis 2025.
///
/// NON REPRIS (nomme) : le texte d'une signification d'IP (ISIGNI, IPSIGNIF : « à personne » / « non à personne »,
/// ConstructionTexteAPersonneIPSignification, :1375-1399), laisse vide ici ; le courriel a la hotline quand
/// le code futur a plusieurs delais (IEntiteJudiciaire.cs:170-182 : service externe, la priorite fixe / maxi / mini est appliquee) ;
/// les evenements inter-entites d'une instance liee a une PC ou une prevention (OPE_EVENEMENT.cs:1534-1584 : PROC_MJUDS les cree sur
/// son instance de saisie, qui n'a ni PC ni prevention en lot).
/// </summary>
internal static class EvenementsProcedureV2
{
    /// <summary>Ce qui a ete ecrit : le survenu (id, numero source) et, s'il y en a un, le futur lie (id, code) ; et chacun tel que
    /// ses editions le lisent (<see cref="EditionsEvenementV2.Evenement"/> : code, numero source, date, rang, piece), survenu d'abord.</summary>
    internal sealed record Ecrits(int IdSurvenu, string NumeroSource, int? IdFutur, string? CodeFutur,
                                  IReadOnlyList<EditionsEvenementV2.Evenement> Evenements);

    /// <summary>Ecrit l'evenement SURVENU <paramref name="codeEve"/> sur l'instance, a <paramref name="date"/> ; avec
    /// <paramref name="avecFutur"/>, aussi l'evenement futur lie que son code porte (voir l'en-tete).</summary>
    internal static async Task<Ecrits> SurvenuAsync(GesteEnCours geste, int idInstance, string codeEve, DateTime? date, bool avecFutur,
                                                    CancellationToken ct)
    {
        var jour = date?.Date;
        var numeroSource = Guid.NewGuid().ToString().ToUpperInvariant();
        var code = await LireCodeAsync(geste, codeEve, avecFutur, ct);
        var valeurs = new Dictionary<string, object?>
        {
            ["DateEvenement"] = jour, ["EstSurvenu"] = true, ["NumeroSource"] = numeroSource,
        };
        // fix-ok: convocation absente du socle ; cause mesuree : aucun ecrivain V3 ne posait EVNPR_TEXTE_CONVOC (grep TEXTE_CONVOC),
        // alors que RIG v2 la pose a l'enregistrement d'un survenu d'instance (EvenementProcedure.Sauve, :2227-2234). Voir ConvocationAsync.
        if (await ConvocationAsync(geste, codeEve, ct) is { } convocation) valeurs["TexteConvocation"] = convocation;
        var (idSurvenu, rang, piece) = await InsererAsync(geste, idInstance, codeEve, code, valeurs, ct);
        var survenu = new EditionsEvenementV2.Evenement(codeEve, numeroSource, jour, rang, piece);
        if (!avecFutur || jour is not { } depuis) return new Ecrits(idSurvenu, numeroSource, null, null, [survenu]);
        return await FuturLieAsync(geste, idInstance, code, depuis, numeroSource, ct) is { } futur
            ? new Ecrits(idSurvenu, numeroSource, futur.Id, futur.Evenement.Code, [survenu, futur.Evenement])
            : new Ecrits(idSurvenu, numeroSource, null, null, [survenu]);
    }

    /// <summary>Passe en SURVENU, a <paramref name="date"/>, l'evenement FUTUR existant <paramref name="idEvenement"/> de l'instance
    /// (PasserEnSurvenuEveProFutur, en-tete) ; avec <paramref name="creerFutur"/>, cree aussi le futur lie que son code porte. Rend
    /// l'id et le code de ce futur cree, null sans futur.</summary>
    internal static async Task<(int Id, string Code)?> PasserEnSurvenuAsync(GesteEnCours geste, int idEvenement, int idInstance, string codeEve,
                                                                           string numeroSource, DateTime date, bool creerFutur, CancellationToken ct)
    {
        var jour = date.Date;
        var code = await LireCodeAsync(geste, codeEve, creerFutur, ct);
        var colonnes = await EditionsV2.ColonnesAsync(geste, "pcol.Evenement", ct);
        var parametres = new List<SqlParameter> { new("@id", idEvenement), new("@d", jour) };
        var champs = new List<string> { "EstSurvenu = 1", "DateEvenement = @d", "DateMaximale = NULL", "DateMinimale = NULL", "DateFixe = NULL" };
        if (colonnes.Contains("Texte"))
        {
            champs.Add("Texte = @texte");
            parametres.Add(new SqlParameter("@texte", System.Data.SqlDbType.VarChar, -1)
                { Value = await DeveloppeAsync(geste, codeEve, ct) is { } developpe ? DepotsPcV2.TexteSurvenu(jour, developpe) : DBNull.Value });
        }
        // La convocation du survenu nouveau (Sauve, :2227-2234) : meme regle qu'a la creation (ConvocationAsync).
        if (await ConvocationAsync(geste, codeEve, ct) is { } convocation)
        {
            champs.Add("TexteConvocation = @convoc");
            parametres.Add(new SqlParameter("@convoc", convocation));
        }
        // GererPiecesNum (:2120-2149) : rien sans le code ; la piece seulement si le code la demande ; nature, type et nom du deposant
        // GED repris du code dans tous les cas.
        if (code is not null)
        {
            if (code.Piece) champs.Add("APieceNumerisee = 1");
            champs.Add("NaturePiece = @nature");
            champs.Add("TypeDeposant = @deposant");
            parametres.Add(new SqlParameter("@nature", (object?)code.Nature ?? DBNull.Value));
            parametres.Add(new SqlParameter("@deposant", (object?)code.Deposant ?? DBNull.Value));
            if (colonnes.Contains("NomDeposant"))
            {
                champs.Add("NomDeposant = @nom");
                parametres.Add(new SqlParameter("@nom", (object?)await NomDeposantAsync(geste, codeEve, ct) ?? DBNull.Value));
            }
        }
        await geste.EcrireAsync($"UPDATE pcol.Evenement SET {string.Join(", ", champs)} WHERE Id = @id", ct, [.. parametres]);
        if (!creerFutur) return null;
        return await FuturLieAsync(geste, idInstance, code, jour, numeroSource, ct) is { } futur ? (futur.Id, futur.Evenement.Code) : null;
    }

    /// <summary>
    /// L'evenement FUTUR LIE que le code <paramref name="code"/> d'un survenu porte (creationEvenementFutur, en-tete) : ses dates
    /// depuis <paramref name="depuis"/>, lie au numero source du survenu ; null si le code n'en porte pas ou qu'aucune date ne se calcule.
    /// </summary>
    private static async Task<(int Id, EditionsEvenementV2.Evenement Evenement)?> FuturLieAsync(GesteEnCours geste, int idInstance, Code? code,
                                                                                                DateTime depuis, string numeroSource, CancellationToken ct)
    {
        if (code?.CodeFutur is not { } codeFutur || DatesFutur(code, depuis) is not { } dates) return null;
        var (fixe, maxi, mini) = dates;
        var numeroFutur = Guid.NewGuid().ToString().ToUpperInvariant();
        var (idFutur, rangFutur, pieceFutur) = await InsererAsync(geste, idInstance, codeFutur, await LireCodeAsync(geste, codeFutur, false, ct),
            new Dictionary<string, object?>
            {
                ["EstSurvenu"] = false, ["NumeroSource"] = numeroFutur,
                ["DateFixe"] = fixe, ["DateMaximale"] = maxi, ["DateMinimale"] = mini, ["NumeroSourceLie"] = numeroSource,
            }, ct);
        // Le futur n'a pas de date (EVNPR_DATE) : son libelle source n'en porte pas (EditionLibelleSource, EvenementProcedure.cs:468-475).
        return (idFutur, new EditionsEvenementV2.Evenement(codeFutur, numeroFutur, null, rangFutur, pieceFutur));
    }

    /// <summary>Les dates du futur lie (AddEvenementProcedureFuturOuExpire) : aucune -> null (pas de futur) ; plusieurs -> la fixe,
    /// sinon la maxi, sinon la mini.</summary>
    private static (DateTime? Fixe, DateTime? Maxi, DateTime? Mini)? DatesFutur(Code code, DateTime depuis)
    {
        var fixe = Delai(depuis, code.MoisFixe, code.JoursFixe, code.SemainesFixe);
        var maxi = Delai(depuis, code.MoisMaxi, code.JoursMaxi, code.SemainesMaxi);
        var mini = Delai(depuis, code.MoisMini, code.JoursMini, code.SemainesMini);
        if (fixe is null && maxi is null && mini is null) return null;
        if (fixe is not null) (maxi, mini) = (null, null);
        else if (maxi is not null) mini = null;
        return (fixe, maxi, mini);
    }

    // fix-ok: objection du juge (lot 16 du plan-0b5d53ce, 04/12/2026), mesuree -- le renvoi lisait les articles et calculait les editions
    // des evenements APRES les avoir ecrits, donc apres sa premiere ecriture : un « Vérifier » passait, l'envoi etait refuse ensuite
    // (PROC_RETAUD.gestes, blocs 27b, 34c et 34d : 6 echecs, code 1, avant ce changement). Les evenements se prevoient donc ici,
    // par la meme lecture du code et la meme regle des delais que leur ecriture (LireCodeAsync, DatesFutur).
    /// <summary>
    /// Les evenements que <see cref="SurvenuAsync"/> ECRIRA, prevus AVANT toute ecriture (rien n'est ecrit) : le survenu
    /// <paramref name="codeEve"/> a <paramref name="date"/>, puis, avec <paramref name="avecFutur"/> et une date, le futur lie que son code
    /// porte quand ses delais donnent une date. Chacun tel que ses editions le lisent, sans numero source ni rang (ils naissent a
    /// l'ecriture) : son code, sa date (aucune pour le futur), sa piece numerisee. Sert les controles d'un geste avant sa premiere
    /// ecriture -- les articles de sa facture (FacturationV2.ArticlesEvenementAsync), le calcul de ses editions (EditionsEvenementV2.
    /// CalculerAsync) : le renvoi du retour d'audience.
    /// </summary>
    internal static async Task<IReadOnlyList<EditionsEvenementV2.Evenement>> PrevusAsync(GesteEnCours geste, string codeEve, DateTime? date,
                                                                                         bool avecFutur, CancellationToken ct)
    {
        var jour = date?.Date;
        var code = await LireCodeAsync(geste, codeEve, avecFutur, ct);
        var survenu = new EditionsEvenementV2.Evenement(codeEve, "", jour, null, code?.Piece == true);
        if (!avecFutur || jour is not { } depuis || code?.CodeFutur is not { } codeFutur || DatesFutur(code, depuis) is null) return [survenu];
        return [survenu, new EditionsEvenementV2.Evenement(codeFutur, "", null, null, (await LireCodeAsync(geste, codeFutur, false, ct))?.Piece == true)];
    }

    /// <summary>
    /// Un evenement FUTUR <paramref name="codeFutur"/> de l'instance, a la date maximale <paramref name="dateMaxi"/>, lie au survenu de numero
    /// source <paramref name="numeroSourceLie"/> : IEntiteJudiciaireExtensions.AddEvenementProcedureFuturOuExpire appele avec sa seule date
    /// maxi (IEntiteJudiciaire.cs:159-197) (sans survenu lie : null, l'injonction elle-meme, PROC_ISURV.cs:423) -- le retour de notification d'une injonction des surveillances pose ainsi la date limite de depot
    /// a un mois (OPE_RETOURLRAR_SURVEILLANCES.cs:253). Type et piece numerisee lus sur le code futur, numero d'ordre suivant. Ajoute par le
    /// lot 14 du plan-0b5d53ce (04/12/2026). Rend son id.
    /// </summary>
    internal static async Task<int> FuturAsync(GesteEnCours geste, int idInstance, string codeFutur, string? numeroSourceLie, DateTime dateMaxi,
                                               CancellationToken ct)
    {
        var (id, _, _) = await InsererAsync(geste, idInstance, codeFutur, await LireCodeAsync(geste, codeFutur, false, ct), new Dictionary<string, object?>
        {
            ["EstSurvenu"] = false, ["NumeroSource"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            ["DateMaximale"] = dateMaxi.Date, ["NumeroSourceLie"] = numeroSourceLie,
        }, ct);
        return id;
    }

    /// <summary>Le nom de deposant GED du code (R_CODEEVEPRO_NOM_DEPOSANT_GED, GererPiecesNum :2147) ; null sans la colonne.</summary>
    private static async Task<string?> NomDeposantAsync(GesteEnCours geste, string codeEve, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "pcol.TypeEvenement", ct)).Contains("NomDeposant")) return null;
        await using var r = await geste.LireAsync("SELECT NomDeposant AS R_CODEEVEPRO_NOM_DEPOSANT_GED FROM pcol.TypeEvenement WHERE Code = @c", ct,
                                                  new SqlParameter("@c", codeEve));
        return await r.ReadAsync(ct) && FormeLigne.Texte(r, "R_CODEEVEPRO_NOM_DEPOSANT_GED") is { Length: > 0 } nom ? nom : null;
    }

    /// <summary>
    /// La CONVOCATION d'un evenement SURVENU d'instance, comme RIG v2 la pose a son enregistrement (EvenementProcedure.Sauve,
    /// RigMetier\JUDICIAIRE\EvenementProcedure.cs:2227-2234) : si le code porte la convocation (R_CODEEVEPRO_AVEC_CONVOC), son modele
    /// (R_CODEEVEPRO_TEXTE_CONVOC) est recopie tel quel, sans salle ajoutee (ConstructionTexteConvocation, :1401-1410) ; sinon le texte est
    /// vide. Null : code absent de la base, ou colonnes absentes (un schema qui n'a pas encore ces colonnes) ; un modele NULL donne NULL.
    /// </summary>
    private static async Task<string?> ConvocationAsync(GesteEnCours geste, string codeEve, CancellationToken ct)
    {
        var colonnesCode = await EditionsV2.ColonnesAsync(geste, "pcol.TypeEvenement", ct);
        var colonnesEvenement = await EditionsV2.ColonnesAsync(geste, "pcol.Evenement", ct);
        if (!colonnesCode.Contains("AConvocation") || !colonnesCode.Contains("TexteConvocation")
            || !colonnesEvenement.Contains("TexteConvocation")) return null;
        await using var r = await geste.LireAsync("SELECT AConvocation AS R_CODEEVEPRO_AVEC_CONVOC, TexteConvocation AS R_CODEEVEPRO_TEXTE_CONVOC FROM pcol.TypeEvenement WHERE Code = @c",
                                                  ct, new SqlParameter("@c", codeEve));
        if (!await r.ReadAsync(ct)) return null;
        if (r["R_CODEEVEPRO_AVEC_CONVOC"] is not true) return "";
        return r.IsDBNull(1) ? null : r.GetString(1);
    }

    /// <summary>Le developpe pour edition du code (R_CODEEVEPRO_DEVELOPPE_EDIT), dont le texte de l'evenement se construit ; null sans la colonne,
    /// sans le code, vide, ou pour une signification d'IP (en-tete, « NON REPRIS »).</summary>
    private static async Task<string?> DeveloppeAsync(GesteEnCours geste, string codeEve, CancellationToken ct)
    {
        if (codeEve is "ISIGNI" or "IPSIGNIF" || !(await EditionsV2.ColonnesAsync(geste, "pcol.TypeEvenement", ct)).Contains("LibelleDeveloppe")) return null;
        await using var r = await geste.LireAsync("SELECT LibelleDeveloppe AS R_CODEEVEPRO_DEVELOPPE_EDIT FROM pcol.TypeEvenement WHERE Code = @c", ct,
                                                  new SqlParameter("@c", codeEve));
        return await r.ReadAsync(ct) && FormeLigne.Texte(r, "R_CODEEVEPRO_DEVELOPPE_EDIT") is { Length: > 0 } developpe ? developpe : null;
    }

    /// <summary>Un delai du code (Outils.cs:495-566) : les mois, sinon les jours, sinon les semaines x 7 ; null sans aucun.</summary>
    internal static DateTime? Delai(DateTime depuis, int? mois, int? jours, int? semaines)
        => mois is { } m ? depuis.AddMonths(m) : jours is { } j ? depuis.AddDays(j) : semaines is { } s ? depuis.AddDays(s * 7) : null;

    /// <summary>Un code d'evenement : ce que CreateEvenementProcedure en lit, et, pour un survenu dont on calcule le futur, son code
    /// futur et ses delais.</summary>
    private sealed record Code(string? Type, bool Piece, string? Nature, string? Deposant, string? CodeFutur,
                               int? MoisFixe, int? JoursFixe, int? SemainesFixe, int? MoisMaxi, int? JoursMaxi, int? SemainesMaxi,
                               int? MoisMini, int? JoursMini, int? SemainesMini);

    /// <summary>Le code tel que RIG v2 le lit ; null s'il n'est pas dans la base (CreateEvenementProcedure laisse alors le type vide,
    /// et creationEvenementFutur ne cree rien, EvenementProcedure.cs:1770-1771). Les colonnes du futur ne se lisent que si
    /// <paramref name="avecFutur"/>.</summary>
    private static async Task<Code?> LireCodeAsync(GesteEnCours geste, string codeEve, bool avecFutur, CancellationToken ct)
    {
        var futur = avecFutur
            ? """
              , TypeEvenementFutur AS R_CODEEVEPRO_CODE_EVE_PRO_FUTUR, MoisDateFixe AS R_CODEEVEPRO_MOIS_DATE_FIXE, JoursDateFixe AS R_CODEEVEPRO_JOURS_DATE_FIXE, SemainesDateFixe AS R_CODEEVEPRO_SEMAINES_DATE_FIXE,
              MoisDateMaximale AS R_CODEEVEPRO_MOIS_DATE_MAXI, JoursDateMaximale AS R_CODEEVEPRO_JOURS_DATE_MAXI, SemainesDateMaximale AS R_CODEEVEPRO_SEMAINES_DATE_MAXI,
              MoisDateMinimale AS R_CODEEVEPRO_MOIS_DATE_MINI, JoursDateMinimale AS R_CODEEVEPRO_JOURS_DATE_MINI, SemainesDateMinimale AS R_CODEEVEPRO_SEMAINES_DATE_MINI
              """
            : "";
        await using var r = await geste.LireAsync($"""
            SELECT FamilleEvenement AS R_CODEEVEPRO_TYPE_EVE_PRO, CONVERT(bit, ISNULL(APieceNumeriseeInstance, 0)) AS Piece,
                   NaturePiece AS R_CODEEVEPRO_NATURE_DOC_GED, TypeDeposant AS R_CODEEVEPRO_TYPE_DEPOSANT_GED {futur}
            FROM pcol.TypeEvenement WHERE Code = @c
            """, ct, new SqlParameter("@c", codeEve));
        if (!await r.ReadAsync(ct)) return null;
        string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } s ? s : null;
        int? Nombre(string c) => avecFutur && r[c] is not DBNull ? Convert.ToInt32(r[c], CultureInfo.InvariantCulture) : null;
        return new Code(Texte("R_CODEEVEPRO_TYPE_EVE_PRO") is { } t ? t[..1] : null, r["Piece"] is true, Texte("R_CODEEVEPRO_NATURE_DOC_GED"),
            Texte("R_CODEEVEPRO_TYPE_DEPOSANT_GED"), avecFutur ? Texte("R_CODEEVEPRO_CODE_EVE_PRO_FUTUR") : null,
            Nombre("R_CODEEVEPRO_MOIS_DATE_FIXE"), Nombre("R_CODEEVEPRO_JOURS_DATE_FIXE"), Nombre("R_CODEEVEPRO_SEMAINES_DATE_FIXE"),
            Nombre("R_CODEEVEPRO_MOIS_DATE_MAXI"), Nombre("R_CODEEVEPRO_JOURS_DATE_MAXI"), Nombre("R_CODEEVEPRO_SEMAINES_DATE_MAXI"),
            Nombre("R_CODEEVEPRO_MOIS_DATE_MINI"), Nombre("R_CODEEVEPRO_JOURS_DATE_MINI"), Nombre("R_CODEEVEPRO_SEMAINES_DATE_MINI"));
    }

    /// <summary>La numerotation que RIG v2 refait a chaque lecture de la liste et garde en enregistrant l'instance (Instance.ListeEvenementsProcedures, Instance.cs:484-506) : les evenements
    /// dates par date puis par rang, ceux a venir ensuite, par leur date maxi, mini ou fixe.</summary>
    internal static async Task RenumeroterAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var rangs = new List<(int Id, int Ancien)>();
        await using (var r = await geste.LireAsync("""
            SELECT Id AS EVNPR_ID_EVNPR, CONVERT(int, ISNULL(NumeroOrdre, 0)) FROM pcol.Evenement WHERE IdInstance = @i
            ORDER BY CASE WHEN DateEvenement IS NULL THEN 1 ELSE 0 END, DateEvenement, COALESCE(DateMaximale, DateMinimale, DateFixe), NumeroOrdre, Id
            """, ct, new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct)) rangs.Add((r.GetInt32(0), r.GetInt32(1)));
        for (var n = 0; n < rangs.Count; n++)
            if (rangs[n].Ancien != n + 1)
                await geste.EcrireAsync("UPDATE pcol.Evenement SET NumeroOrdre = @n WHERE Id = @e", ct, new SqlParameter("@n", (short)(n + 1)), new SqlParameter("@e", rangs[n].Id));
    }

    /// <summary>Ajoute l'evenement a l'instance : non expire, numero d'ordre suivant, type et piece numerisee du code
    /// (CreateEvenementProcedure), plus <paramref name="valeurs"/> ; rend son id, son rang et sa piece numerisee.</summary>
    private static async Task<(int Id, short Rang, bool Piece)> InsererAsync(GesteEnCours geste, int idInstance, string codeEve, Code? code, Dictionary<string, object?> valeurs,
                                                CancellationToken ct)
    {
        int rang;
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM pcol.Evenement WHERE IdInstance = @i", ct, new SqlParameter("@i", idInstance)))
        {
            await r.ReadAsync(ct);
            rang = r.GetInt32(0) + 1;
        }
        var piece = code?.Piece == true;
        // Le texte (ConstructionTexte, en-tete) : d'un survenu date, ou d'un futur a ses dates.
        if ((await EditionsV2.ColonnesAsync(geste, "pcol.Evenement", ct)).Contains("Texte") && await DeveloppeAsync(geste, codeEve, ct) is { } developpe)
        {
            DateTime? D(string colonne) => valeurs.TryGetValue(colonne, out var v) ? v as DateTime? : null;
            valeurs["Texte"] = valeurs["EstSurvenu"] is true
                ? D("DateEvenement") is { } survenuLe ? DepotsPcV2.TexteSurvenu(survenuLe, developpe) : developpe
                : DepotsPcV2.TexteAVenir(D("DateMinimale"), D("DateMaximale"), D("DateFixe"), developpe);
        }
        valeurs["IdInstance"] = idInstance;
        valeurs["TypeEvenement"] = codeEve;
        valeurs["EstDelaiExpire"] = false;
        valeurs["FamilleEvenement"] = code?.Type;
        valeurs["NumeroOrdre"] = (short)rang;
        valeurs["APieceNumerisee"] = piece;
        valeurs["NaturePiece"] = piece ? code!.Nature : null;
        valeurs["TypeDeposant"] = piece ? code!.Deposant : null;
        // Le nom du deposant (GererPiecesNum, :2147 ; « Greffe » de 4PPO, evenement 1716864 de RIG_DEV).
        if (piece && await NomDeposantAsync(geste, codeEve, ct) is { } nom && (await EditionsV2.ColonnesAsync(geste, "pcol.Evenement", ct)).Contains("NomDeposant"))
            valeurs["NomDeposant"] = nom;
        return (await CreationV2.InsererAsync(geste, "pcol.Evenement", "Id", valeurs, ct), (short)rang, piece);
    }
}
