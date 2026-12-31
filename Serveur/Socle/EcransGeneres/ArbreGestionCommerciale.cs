using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// L'ARBRE D'UNE AFFAIRE DE LA « GESTION COMMERCIALE » (PROC_GCOM), lot 22 du plan-0b5d53ce (« Expresso 3/6 », 09/12/2026). Lu par
// LecteurGestionCommerciale (LecteurEncaissementsExpresso.cs) ; les gestes de ses lignes : GestesGestionCommerciale.cs.
//
// SOURCE FAISANT FOI : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso\FrmGestionGene.frm, l'arbre d'une affaire (ExpandAffaire
// :1952-2232) et le libellé de son nœud (GenereLibelleNodeAffaire :1897-1940). RIG v2 montre, sous chaque affaire trouvée :
//   - l'AFFAIRE (nœud « AFFRE<id> ») : son numéro, le solde de son client (RetournerSoldeAffaire :1711-1743), le montant facturé par l'INPI,
//     sa note interne (« -- note ») ;
//   - chaque DEMANDE de l'affaire sauf « X » (nœud « DMND<id> », :2000-2021) : « Demande N° n, sur le processus : code », et son état
//     s'il n'est pas « V » ;
//   - sous la demande, sa FACTURE (nœud « FACT<numéro> », :2085-2096) ou son AVOIR quand le nom de la demande commence par « Avoir »
//     (nœud « AVOI<numéro> », :2112-2118) : « Facture N° n de m € du jj-mm-aa (client : abrégé / désignation), utilisateur : u - commentaire »,
//     rouge (comptabilisée) si FACTU_DATE_COMPTABILISATION est renseignée ; ou sa TARIFICATION non facturée (nœud « TARI<numéro de
//     demande> », :2069-2071) « Tarification simple de m € du jj-mm-aa (Client : abrégé / désignation) », ou déjà facturée par une autre
//     demande (:2052-2054) « Tarification effectuée le jj-mm-aa par u, MAIS facturée par la facture N° n. » ;
//   - les ENCAISSEMENTS ventilés sur l'affaire (nœud « ENCA<id>-<affaire> », :2140-2180 : les lignes d'encaissement de la V3, déjà lues par
//     LecteurGestionCommerciale) et leurs VENTILATIONS (nœud « VENT<id><affaire> », :2195-2215) « Ventilation de m € (Affaire : a, client :
//     abrégé / désignation) ».
// LES IDENTIFIANTS des lignes de la V3 reprennent la clé des nœuds de RIG v2 : « AFFRE<id> », « DMND<id> », « TARI<n° de demande> »,
// « FACT<n° de facture> », « AVOI<n° de facture> », « VENT<id> » ; un encaissement garde son numéro seul (les gestes d'encaissement).
// QUAND : RIG v2 cherche des AFFAIRES (m_ConstruireRequete2 :1364-1660) ; la V3 montre l'arbre des affaires que nomment les critères
// « N° d'affaire », « N° de facture » (numéro, ou référence client de l'avoir, :1446-1449) et « N° de demande » (:1471-1475), au plus
// <see cref="PlafondAffaires"/>. Les autres critères (payeur, chèque, montant, mode, période, client) ne montrent que les encaissements.
// REGLE D'ETAT : une facture ou un avoir comptabilisé, une tarification déjà facturée -> Validee « Comptabilisé » ; une ventilation, l'état
// de son encaissement ; le reste -> AFaire.
// NON REPRIS (nommés) : les articles sous une facture ou une tarification (nœuds « ARTI », aucun geste ne les vise : la fiche de la
// facture les donne) ; le nombre de ventilations coupé à dix (« Afficher toutes les ventilations », :2190-2196) : la V3 les montre toutes.
// ============================================================

/// <summary>Les lignes de l'arbre d'une affaire de la gestion commerciale (voir l'en-tête).</summary>
internal static class ArbreGestionCommerciale
{
    internal const string GroupeAffaires = "Affaires", GroupeDemandes = "Demandes", GroupeTarifications = "Tarifications",
                          GroupeFactures = "Factures", GroupeAvoirs = "Avoirs", GroupeVentilations = "Ventilations";

    /// <summary>Les préfixes des identifiants : la clé des nœuds de l'arbre de RIG v2.</summary>
    internal const string Affaire = "AFFRE", Demande = "DMND", Tarification = "TARI", Facture = "FACT", Avoir = "AVOI", Ventilation = "VENT";

    /// <summary>Au plus vingt affaires dépliées par recherche.</summary>
    internal const int PlafondAffaires = 20;

    /// <summary>Ce que désigne l'identifiant d'une ligne de la gestion commerciale.</summary>
    internal enum Noeud { Encaissement, Affaire, Demande, Tarification, Facture, Avoir, Ventilation, Inconnu }

    /// <summary>Le nœud d'un identifiant de ligne et sa clé (l'identifiant de l'objet, sans préfixe).</summary>
    internal static (Noeud Type, string Cle) Lire(string id)
    {
        id = id.Trim();
        if (id.Length > 0 && id.All(char.IsAsciiDigit)) return (Noeud.Encaissement, id);
        foreach (var (prefixe, type) in new[] { (Affaire, Noeud.Affaire), (Demande, Noeud.Demande), (Tarification, Noeud.Tarification),
                                                (Facture, Noeud.Facture), (Avoir, Noeud.Avoir), (Ventilation, Noeud.Ventilation) })
            if (id.StartsWith(prefixe, StringComparison.Ordinal) && id.Length > prefixe.Length) return (type, id[prefixe.Length..]);
        return (Noeud.Inconnu, id);
    }

    /// <summary>Le nom d'un nœud pour un refus (« Ce geste vise une facture »).</summary>
    internal static string Nom(Noeud type) => type switch
    {
        Noeud.Encaissement => "un encaissement", Noeud.Affaire => "une affaire", Noeud.Demande => "une demande", Noeud.Tarification => "une tarification",
        Noeud.Facture => "une facture", Noeud.Avoir => "un avoir", Noeud.Ventilation => "une ventilation", _ => "une ligne inconnue",
    };

    /// <summary>Les affaires que nomment les critères « N° d'affaire », « N° de facture », « N° de demande » et « N° d'instance » ; vide sans ces critères.</summary>
    internal static async Task<List<int>> AffairesAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (recherche.Critere(LecteurGestionCommerciale.CritereAffaire) is { } texteAffaire)
        {
            if (CriteresConsultation.Entier(texteAffaire) is { } affaire) f.Ajouter("a.Id = @affaire", ("@affaire", affaire));
            else f.Ajouter("1 = 0");
        }
        if (recherche.Critere(LecteurGestionCommerciale.CritereFacture) is { } facture)
            f.Ajouter("EXISTS (SELECT 1 FROM rcs.Demande AS d INNER JOIN v2.FACTURE AS fa ON fa.FACTU_NUM_DEMANDE = d.NumeroDemande " +
                      "WHERE d.IdAffaire = a.Id AND (fa.FACTU_NUMERO_FACTURE = @facture OR fa.FACTU_REFERENCES_CLIENT = @facture))",
                ("@facture", CompletionNumeroFacture.Completer(facture, aujourdhui.Year)));
        if (recherche.Critere(LecteurGestionCommerciale.CritereDemande) is { } demande)
            f.Ajouter("EXISTS (SELECT 1 FROM rcs.Demande AS d WHERE d.IdAffaire = a.Id AND d.NumeroDemande = @demande)", ("@demande", demande));
        if (recherche.Critere(LecteurGestionCommerciale.CritereInstance) is { } instance)
            f.Ajouter("EXISTS (SELECT 1 FROM pcol.Instance AS i WHERE i.IdAffaire = a.Id AND i.NumeroRole = @instance)", ("@instance", instance));
        var affaires = new List<int>();
        if (f.Vide) return affaires;
        await using var r = await LectureV2.LireAsync(baseGreffe,
            $"SELECT TOP ({PlafondAffaires}) a.Id FROM rcs.Affaire AS a WHERE 1 = 1 {f.EnSuite} ORDER BY a.Id", ct, f.Parametres());
        while (await r.ReadAsync(ct)) affaires.Add(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture));
        return affaires;
    }

    /// <summary>Les lignes de l'arbre des <paramref name="affaires"/> (l'affaire, ses demandes, tarifications, factures et avoirs), et les ventilations
    /// des <paramref name="encaissements"/> lus (ceux de ces affaires).</summary>
    internal static async Task<(List<LigneLue> Arbre, List<LigneLue> Ventilations)> LignesAsync(SqlConnection baseGreffe, IReadOnlyList<int> affaires,
        IReadOnlyDictionary<string, string> etatsEncaissements, CancellationToken ct)
    {
        var arbre = new List<LigneLue>();
        foreach (var affaire in affaires)
        {
            arbre.Add(await LigneAffaireAsync(baseGreffe, affaire, ct));
            arbre.AddRange(await DemandesAsync(baseGreffe, affaire, ct));
        }
        return (arbre, etatsEncaissements.Count > 0 ? await VentilationsAsync(baseGreffe, etatsEncaissements, ct) : []);
    }

    /// <summary>« Affaire N° x » et ses précisions (GenereLibelleNodeAffaire :1897-1940) : le solde de chaque client, l'INPI, la note interne.</summary>
    private static async Task<LigneLue> LigneAffaireAsync(SqlConnection baseGreffe, int affaire, CancellationToken ct)
    {
        string? libelle = null, note = null, tenue = null;
        decimal? inpi = null;
        await using (var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT a.Libelle, a.NoteInterne, a.MontantInpi, u.CompteWindows AS Tenue
            FROM rcs.Affaire AS a LEFT JOIN soc.Compte AS u ON u.Id = a.IdCompteEnCours
            WHERE a.Id = @a
            """, ct, new SqlParameter("@a", affaire)))
            if (await r.ReadAsync(ct))
            {
                libelle = FormeLigne.Texte(r, "Libelle");
                note = FormeLigne.Texte(r, "NoteInterne");
                inpi = CriteresConsultation.Decimal(r, "MontantInpi");
                tenue = FormeLigne.Texte(r, "Tenue");
            }
        var soldes = new List<string>();
        foreach (var (abrege, solde) in await SoldesAsync(baseGreffe, affaire, ct))
            soldes.Add($"client {abrege} : solde {CriteresConsultation.Euros(solde)}");
        var precisions = FormeLigne.Joindre(libelle, string.Join(", ", soldes), inpi is { } i ? $"facturé INPI : {CriteresConsultation.Euros(i)}" : null,
            tenue is { Length: > 0 } t ? $"tenue par {t}" : null, note is { Length: > 0 } n ? $"note : {n}" : null);
        return new LigneLue($"Affaire N° {affaire}", precisions, GroupeAffaires, "AFaire", []) { Id = Affaire + affaire.ToString(CultureInfo.InvariantCulture) };
    }

    /// <summary>Le solde de chaque client de l'affaire (RetournerSoldeAffaire :1711-1743, par client des articles et des ventilations de l'affaire).</summary>
    private static async Task<List<(string Abrege, decimal Solde)>> SoldesAsync(SqlConnection baseGreffe, int affaire, CancellationToken ct)
    {
        var soldes = new List<(string, decimal)>();
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT c.Abrege,
                   ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_AFFRE = @a AND v.VENTI_ID_CLIEN = c.Id), 0)
                 - ISNULL((SELECT SUM(x.Ttc) FROM (SELECT DISTINCT f.FACTU_NUMERO_FACTURE, ISNULL(f.FACTU_MONTANT_TTC, 0) AS Ttc FROM v2.FACTURE AS f
                           INNER JOIN v2.ARTICLE_UTILISE AS au ON au.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE
                           WHERE au.ARTUT_ID_AFFRE = @a AND f.FACTU_ID_CLIEN = c.Id) AS x), 0) AS Solde
            FROM fac.ClientNomme AS c
            WHERE c.Id IN (SELECT v.VENTI_ID_CLIEN FROM v2.VENTILATION AS v WHERE v.VENTI_ID_AFFRE = @a
                           UNION SELECT au.ARTUT_ID_CLIEN FROM v2.ARTICLE_UTILISE AS au WHERE au.ARTUT_ID_AFFRE = @a)
            ORDER BY c.Abrege, c.Id
            """, ct, new SqlParameter("@a", affaire));
        while (await r.ReadAsync(ct)) soldes.Add((FormeLigne.Texte(r, "Abrege"), CriteresConsultation.Decimal(r, "Solde") ?? 0m));
        return soldes;
    }

    /// <summary>Les demandes de l'affaire, et sous chacune sa facture, son avoir ou sa tarification (ExpandAffaire :2000-2120).</summary>
    private static async Task<List<LigneLue>> DemandesAsync(SqlConnection baseGreffe, int affaire, CancellationToken ct)
    {
        var lignes = new List<LigneLue>();
        await using var r = await LectureV2.LireAsync(baseGreffe, $"""
            SELECT d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS, d.Nom AS DMND_NOM, d.Etat AS DMND_ETAT_DEMANDE, e.Libelle AS Etat,
                   f.FACTU_NUMERO_FACTURE, f.FACTU_MONTANT_TTC, f.FACTU_DATE_CREATION, f.FACTU_DATE_COMPTABILISATION, f.FACTU_COMMENTAIRE,
                   cf.Abrege AS ClientFacture, LTRIM(RTRIM(CONCAT(cf.Civilite, ' ', cf.Nom))) AS DesignationFacture, uf.CompteWindows AS UtilisateurFacture,
                   (SELECT SUM(au.ARTUT_MONTANT_TTC) FROM v2.ARTICLE_UTILISE AS au WHERE au.ARTUT_NUM_DEMANDE = d.NumeroDemande AND au.ARTUT_NUMERO_FACTURE IS NULL) AS Tarif,
                   (SELECT MIN(au.ARTUT_DATE_CREATION) FROM v2.ARTICLE_UTILISE AS au WHERE au.ARTUT_NUM_DEMANDE = d.NumeroDemande AND au.ARTUT_NUMERO_FACTURE IS NULL) AS DateTarif,
                   (SELECT TOP (1) CONCAT(c.Abrege, ' / ', LTRIM(RTRIM(CONCAT(c.Civilite, ' ', c.Nom)))) FROM v2.ARTICLE_UTILISE AS au INNER JOIN fac.ClientNomme AS c ON c.Id = au.ARTUT_ID_CLIEN
                    WHERE au.ARTUT_NUM_DEMANDE = d.NumeroDemande AND au.ARTUT_NUMERO_FACTURE IS NULL ORDER BY au.ARTUT_DATE_CREATION) AS ClientTarif,
                   (SELECT TOP (1) au.ARTUT_NUMERO_FACTURE FROM v2.ARTICLE_UTILISE AS au WHERE au.ARTUT_NUM_DEMANDE = d.NumeroDemande AND au.ARTUT_NUMERO_FACTURE IS NOT NULL
                    ORDER BY au.ARTUT_DATE_CREATION) AS FactureAutre,
                   (SELECT TOP (1) au.ARTUT_DATE_CREATION FROM v2.ARTICLE_UTILISE AS au WHERE au.ARTUT_NUM_DEMANDE = d.NumeroDemande AND au.ARTUT_NUMERO_FACTURE IS NOT NULL
                    ORDER BY au.ARTUT_DATE_CREATION) AS DateTarifAutre
            FROM rcs.Demande AS d
            LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = d.Etat
            LEFT JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.NumeroDemande
            LEFT JOIN fac.ClientNomme AS cf ON cf.Id = f.FACTU_ID_CLIEN
            LEFT JOIN soc.Compte AS uf ON uf.IdV2 = f.FACTU_ID_UTLST
            WHERE d.IdAffaire = @a AND d.NumeroDemande <> 'X'
            ORDER BY d.NumeroDemande, f.FACTU_NUMERO_FACTURE
            """, ct, new SqlParameter("@a", affaire));
        var vues = new HashSet<int>();
        while (await r.ReadAsync(ct))
        {
            var idDemande = Convert.ToInt32(r["DMND_ID_DMND"], CultureInfo.InvariantCulture);
            var numero = FormeLigne.Texte(r, "DMND_NUM_DEMANDE");
            var etatDemande = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
            var dossier = $"affaire {affaire}";
            if (vues.Add(idDemande))
                lignes.Add(new LigneLue($"Demande N° {numero}", FormeLigne.Joindre($"sur le processus : {FormeLigne.Texte(r, "DMND_CODE_PROSS")}",
                        etatDemande != "V" && FormeLigne.Texte(r, "Etat") is { Length: > 0 } libelle ? libelle : null, FormeLigne.Texte(r, "DMND_NOM"), dossier),
                    GroupeDemandes, "AFaire", []) { Id = Demande + idDemande.ToString(CultureInfo.InvariantCulture) });
            if (FormeLigne.Texte(r, "FACTU_NUMERO_FACTURE") is { Length: > 0 } facture)
            {
                var avoir = FormeLigne.Texte(r, "DMND_NOM").StartsWith("Avoir", StringComparison.OrdinalIgnoreCase);
                var comptabilisee = FormeLigne.DateDe(r, "FACTU_DATE_COMPTABILISATION") is not null;
                var nom = $"{(avoir ? "Avoir" : "Facture")} N° {facture} · {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "FACTU_MONTANT_TTC"))}";
                var precisions = FormeLigne.Joindre($"du {FormeLigne.Date(FormeLigne.DateDe(r, "FACTU_DATE_CREATION"))}",
                    $"client {FormeLigne.Texte(r, "ClientFacture")} / {FormeLigne.Texte(r, "DesignationFacture")}",
                    FormeLigne.Texte(r, "UtilisateurFacture") is { Length: > 0 } u ? $"par {u}" : null, $"demande {numero}", dossier,
                    comptabilisee ? "comptabilisée" : "non comptabilisée", FormeLigne.Texte(r, "FACTU_COMMENTAIRE"));
                lignes.Add(new LigneLue(nom, precisions, avoir ? GroupeAvoirs : GroupeFactures, comptabilisee ? "Validee" : "AFaire", [])
                    { Id = (avoir ? Avoir : Facture) + facture });
            }
            else if (CriteresConsultation.Decimal(r, "Tarif") is { } tarif)
                lignes.Add(new LigneLue($"Tarification simple de {CriteresConsultation.Euros(tarif)}",
                    FormeLigne.Joindre($"du {FormeLigne.Date(FormeLigne.DateDe(r, "DateTarif"))}", $"client {FormeLigne.Texte(r, "ClientTarif")}", $"demande {numero}", dossier),
                    GroupeTarifications, "AFaire", []) { Id = Tarification + numero });
            else if (FormeLigne.Texte(r, "FactureAutre") is { Length: > 0 } autre)
                lignes.Add(new LigneLue($"Tarification effectuée le {FormeLigne.Date(FormeLigne.DateDe(r, "DateTarifAutre"))}",
                    FormeLigne.Joindre($"MAIS facturée par la facture N° {autre}", $"demande {numero}", dossier), GroupeTarifications, "Validee", [])
                    { Id = Tarification + numero });
        }
        return lignes;
    }

    /// <summary>Les ventilations des encaissements lus (:2195-2215), dans l'état de leur encaissement.</summary>
    private static async Task<List<LigneLue>> VentilationsAsync(SqlConnection baseGreffe, IReadOnlyDictionary<string, string> etatsEncaissements, CancellationToken ct)
    {
        var lignes = new List<LigneLue>();
        var ids = etatsEncaissements.Keys.Select(k => int.TryParse(k, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0).Where(n => n > 0).ToArray();
        if (ids.Length == 0) return lignes;
        var noms = ids.Select((_, k) => "@e" + k.ToString(CultureInfo.InvariantCulture)).ToArray();
        await using var r = await LectureV2.LireAsync(baseGreffe, $"""
            SELECT v.VENTI_ID_VENTI, v.VENTI_ID_ENCMT, v.VENTI_ID_AFFRE, v.VENTI_MONTANT, c.Abrege, LTRIM(RTRIM(CONCAT(c.Civilite, ' ', c.Nom))) AS Designation
            FROM v2.VENTILATION AS v LEFT JOIN fac.ClientNomme AS c ON c.Id = v.VENTI_ID_CLIEN
            WHERE v.VENTI_ID_ENCMT IN ({string.Join(", ", noms)})
            ORDER BY v.VENTI_ID_ENCMT, v.VENTI_ID_AFFRE, v.VENTI_ID_VENTI
            """, ct, [.. ids.Select((id, k) => new SqlParameter(noms[k], id))]);
        while (await r.ReadAsync(ct))
        {
            var encaissement = FormeLigne.Texte(r, "VENTI_ID_ENCMT");
            lignes.Add(new LigneLue($"Ventilation de {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "VENTI_MONTANT"))}",
                FormeLigne.Joindre($"affaire {FormeLigne.Texte(r, "VENTI_ID_AFFRE")}", $"client {FormeLigne.Texte(r, "Abrege")} / {FormeLigne.Texte(r, "Designation")}",
                    $"encaissement n° {encaissement}"),
                GroupeVentilations, etatsEncaissements.GetValueOrDefault(encaissement, "AFaire"), []) { Id = Ventilation + FormeLigne.Texte(r, "VENTI_ID_VENTI") });
        }
        return lignes;
    }
}
