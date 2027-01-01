using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Factures » (PROC_FACTURE, écran fait main web/src/ecrans/EcranFactures.tsx) : le geste « Valider » de la facture que RIG v2 ouvre
/// sur la demande TARIFÉE d'un dossier (PROC_FACTURE.DoInitObject :393-397, Facture.CreateFactureFromTarification) -- la facture
/// numérotée, ses articles rattachés, ses montants. Joué par la route POST RoutesFactures.Facturer (ModuleFactures.cs) dans la transaction
/// et le journal des gestes du socle (EcrivainsEcrans.JouerAsync) : écritures v2.* seulement. Plan « RIG v3 complet, mesuré par le banc du
/// parcours complet », lot 12, 28/11/2026 ; la lecture : LectureFactures.cs (mêmes règles pour le client et les articles).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - la facture de la demande (LectureFactures.cs) : le client du premier article tarifé de la demande (PROC_FACTURE.cs:393-397), et
///     TOUS les articles non facturés de l'affaire pour ce client (CreateFactureFromTarification, RigMetier\Facture\Facture.cs:154-158) ;
///     une demande qui a déjà sa facture n'en reçoit pas une seconde (Facture.GetFactureByNumDemande, :468-471 : RIG v2 la rouvre) ;
///   - Facture.Sauve (:744-815), une facture neuve non tarifée : son numéro, l'utilisateur, la désignation et l'adresse du client
///     (_setAdresseFacture, :826-848 : « civilité nom prénom », l'adresse par défaut), les articles rattachés à la facture
///     (SaveArticleUtilise : ARTUT_NUMERO_FACTURE, ARTUT_NUM_DEMANDE s'il manque), puis FACTU_MONTANT_TVA = somme arrondie au centime de
///     prix HT x taux x quantité, FACTU_MONTANT_TTC = TVA + somme (prix HT x quantité + BODACC + INPI + autres débours), la TVA mise à
///     0 quand le TTC est nul (:776-788) ; la date de création = maintenant (CreateFacture, :157) ; FACTU_NIVEAU_RELANCE 0 (son DEFAULT,
///     FACTURE.sql:13) ; la demande marquée facturée (Demande.cs:2611, DMND_FACTURE) ;
///   - le NUMÉRO : RIG v2 tire la série FACTU (Numerotation.Generer, :763) ; la V3 tient SA série de factures, FACV3, au préfixe propre
///     (NUM-020 CA02, Base\migrations\NUM-005_reprise.sql:559-560 et :856-858) -- num.Attribuer dans la transaction : un refus ne consomme
///     aucun numéro.
/// LE FLUX XML de la facture, rangé dans la GED (GenererFluxXML / SetFluxXML, :790-800, FACTU_NUMERO_GED_DONNEES_XML) : RangerFluxAsync, lot 35 du plan-9ec7f16d.
/// L'ÉDITION LOT2_FACTURE (DoGenererLesDemandesEditions, PROC_FACTURE.cs:463-516) : avec la facture d'une affaire neuve, la « Nouvelle facture » et la
/// refacturation (GestesGestionCommerciale.DemanderEditionFactureAsync, lot 24 du plan-30d57fd7). NON REPRIS : la ligne d'adresse recomposée d'AdresseBase (type de voie en libellé, BP, CEDEX) -- la V3 recopie les colonnes de
/// l'adresse par défaut du client (fac.AdresseDeClient) ; les
/// encaissements saisis sur la facture (OPE_FACTU_ENCAISS : l'écran Encaissements).
/// ADRESSE DE BASE (lot 47 du plan-0b5d53ce, 11/12/2026) : FACTU_ID_ADRBS = l'adresse de base de la première adresse par défaut du client
/// (Facture.UpdateInfoClient, RigMetier\Facture\Facture.cs:754-764, et :621-625 ; CLIAD_ID_ADRBS = fac.AdresseDeClient.IdAdresse). Mesuré le
/// 11/12/2026 sur la copie de dev : 399 des 400 dernières factures RIG v2 la portent égale à celle du client ; vide quand la ligne n'en a pas
/// (un client recopié par la V3 sans adresse de base).
/// NF525 (lot 22 du plan-0b5d53ce, 09/12/2026) : la facture écrite avec ses articles entre dans la file FILE_TRAITEMENT, comme la pose le
/// déclencheur trg_AfterInsertFacture de RIG v2, que son service de certification signe (SignatureNf525V2.cs).
/// TRACE : famille « facture », « a cree ».
/// </summary>
public static class EcritureFactures
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Factures";

    /// <summary>La série des factures de la V3 (NUM-020 CA02).</summary>
    public const string Serie = "FACV3";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Creer];

    private sealed record Article(int Id, decimal PrixUht, decimal Taux, int Quantite, decimal Bodacc, decimal Inpi, decimal Autre);

    /// <summary>La facture écrite par <see cref="FacturerDemandeAsync"/> : son numéro, ses montants, son client, ses articles.</summary>
    internal sealed record FactureEcrite(string Numero, string Demande, int Client, string Abrege, decimal Ttc, decimal Tva, int[] Articles,
                                         int? Payeur = null);

    /// <summary>Facture la demande tarifée dont le numéro est la Valeur <see cref="RoutesFactures.ChampDemande"/>.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var numeroDemande = DemandeClotureeV2.Saisi(geste, RoutesFactures.ChampDemande) ?? "";
        foreach (var zone in new[] { RoutesFactures.ChampReferences, RoutesFactures.ChampAttention })
            if (DemandeClotureeV2.Saisi(geste, zone) is { Length: > 100 } trop)
                return IssueGeste.Refuser($"« {zone} » : 100 caractères au plus ({trop.Length} saisis).");
        // Ouverte depuis l'accueil, sans dossier : la facture d'une affaire neuve (GestesGestionCommerciale.FactureNouvelleAffaireAsync).
        if (numeroDemande.Length == 0 && geste.Demande.Valeurs.ContainsKey(RoutesFactures.ChampClient))
            return await GestesGestionCommerciale.FactureNouvelleAffaireAsync(geste, ct);
        if (numeroDemande.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(RoutesFactures.ChampDemande));
        var (f, refus) = await FacturerDemandeAsync(geste, numeroDemande, ct, zones: ZonesSaisies(geste));
        if (f is null) return IssueGeste.Refuser(refus!);
        return IssueGeste.Ecrit($"Facture n°{f.Numero} de {CriteresConsultation.Euros(f.Ttc)} TTC (dont TVA {CriteresConsultation.Euros(f.Tva)}) enregistrée pour {f.Abrege}, " +
                                $"{f.Articles.Length} article(s) de la demande {f.Demande}.", [f.Numero], Trace(f));
    }

    /// <summary>« Références client » et « À l'attention de » saisies à l'écran, null laissée vide.</summary>
    internal static (string? References, string? Attention) ZonesSaisies(GesteEnCours geste)
        => (DemandeClotureeV2.Saisi(geste, RoutesFactures.ChampReferences), DemandeClotureeV2.Saisi(geste, RoutesFactures.ChampAttention));

    /// <summary>La ligne du journal des gestes d'une facture écrite (famille « facture », « a cree »).</summary>
    internal static TraceGeste Trace(FactureEcrite f)
        => new("facture", $"la facture n°{f.Numero}", f.Numero, "a cree", null,
               new { f.Numero, f.Demande, Client = f.Abrege, MontantTtc = f.Ttc, MontantTva = f.Tva, f.Articles, TiersPayeur = f.Payeur });

    /// <summary>
    /// LA FACTURE D'UNE DEMANDE TARIFÉE (Facture.Sauve, règles en tête de ce fichier) : la route « Valider » de l'écran Factures, et la
    /// facture d'un dépôt (FacturationV2.cs, PROC_FACTURE appelé par le moteur de RIG v2 : Processus.TableauFacture.cs, _TableauFacture.Valider)
    /// -- les mêmes règles, une seule écriture. Rien n'est écrit si la demande est refusée (refus : son motif).
    /// </summary>
    // fix-ok: extraction, pas un correctif (lot 3, plan-0b5d53ce, 03/12/2026) -- le corps de JouerAsync et le calcul des montants sortis tels
    // quels pour la facture d'un dépôt ; mêmes refus, mêmes colonnes, mêmes arrondis (Sondes/Factures.cs et PROC_DCA.gestes, verts).
    // payeurChoisi (lot 30, plan-0b5d53ce, 07/12/2026) : le tiers payeur saisi à l'étape Facturation (RIG v2 : combo « Tiers-payeur »,
    // OPE_FACTURE_INFOS.cs:53-70). Absent : celui de la PC (TiersPayeurPcAsync). 0 : débiteur, la facture n'a pas de payeur (RIG_DEV n'a jamais 0).
    // Ne compte que pour un client en compte, comme la liste de RIG v2 (ult_combo_payeur.Visible = CLIEN_IS_COMPTE_PC).
    // seulementLaDemande (lot 22 du plan-0b5d53ce, 09/12/2026) : la facture de Facture.CreateFacture(liste d'articles) -- l'avoir total
    // (Facture._CreateAndSauveAvoir, Facture.cs:149-200) et la refacturation (Facture.Refacturer, :548-584) facturent LEURS articles, pas tous
    // les articles non facturés de l'affaire pour le client (CreateFactureFromTarification, la règle par défaut ci-dessus).
    // marquerFacturee (lot 22, 10/12/2026) : faux pour la demande FACT qu'ouvre l'éditeur de facture de RIG v2 (PROC_FACTURE, CallByMoteur faux --
    // la nouvelle facture d'une affaire, la refacturation) : le moteur n'y passe pas Demande.SetFacture, DMND_FACTURE reste 0 (RIG_DEV : D2632700090,
    // D2632600005, la refacturation D2004100795).
    internal static async Task<(FactureEcrite? Facture, string? Refus)> FacturerDemandeAsync(GesteEnCours geste, string numeroDemande, CancellationToken ct,
        int? payeurChoisi = null, bool seulementLaDemande = false, bool marquerFacturee = true, bool rangerFlux = true,
        (string? References, string? Attention) zones = default)
    {
        int idDemande;
        int? affaire;
        string? facture;
        await using (var r = await geste.LireAsync("""
            SELECT d.Id AS DMND_ID_DMND, d.IdAffaire AS DMND_ID_AFFRE,
                   (SELECT TOP (1) f.FACTU_NUMERO_FACTURE FROM v2.FACTURE AS f WHERE f.FACTU_NUM_DEMANDE = d.NumeroDemande ORDER BY f.FACTU_NUMERO_FACTURE)
            FROM rcs.Demande AS d WITH (UPDLOCK) WHERE d.NumeroDemande = @demande
            """, ct, new SqlParameter("@demande", numeroDemande)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"La demande {numeroDemande} n'existe pas dans la base de ce greffe.");
            idDemande = r.GetInt32(0);
            affaire = r.IsDBNull(1) ? null : r.GetInt32(1);
            facture = r.IsDBNull(2) ? null : r.GetString(2).Trim();
        }
        if (facture is not null) return (null, $"La demande {numeroDemande} a déjà sa facture n°{facture} : RIG v2 la rouvre, il n'en crée pas une seconde.");
        if (affaire is null) return (null, $"La demande {numeroDemande} n'a pas d'affaire : rien n'est tarifé, la facture serait vide.");

        // Le client du premier article tarifé de la demande, puis tous les articles non facturés de l'affaire pour lui (LectureFactures.cs).
        int client;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ARTUT_ID_CLIEN FROM v2.ARTICLE_UTILISE
            WHERE ARTUT_ID_AFFRE = @affaire AND ARTUT_NUM_DEMANDE = @demande AND NULLIF(ARTUT_NUMERO_FACTURE, '') IS NULL AND ARTUT_ID_CLIEN IS NOT NULL
            ORDER BY ARTUT_ID_ARTUT
            """, ct, new SqlParameter("@affaire", affaire.Value), new SqlParameter("@demande", numeroDemande)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"La demande {numeroDemande} n'a aucun article tarifé à facturer.");
            client = r.GetInt32(0);
        }
        var articles = new List<Article>();
        await using (var r = await geste.LireAsync($"""
            SELECT ARTUT_ID_ARTUT, ISNULL(ARTUT_PRIX_UHT, 0), CAST(ROUND(ISNULL(ARTUT_TAUX_TVA, 0), 2) AS decimal(9, 2)), ISNULL(ARTUT_QUANTITE, 0),
                   ISNULL(ARTUT_MONTANT_BODACC, 0), ISNULL(ARTUT_MONTANT_INPI, 0), ISNULL(ARTUT_MONTANT_AUTRE, 0)
            FROM v2.ARTICLE_UTILISE WITH (UPDLOCK)
            WHERE ARTUT_ID_AFFRE = @affaire AND ARTUT_ID_CLIEN = @client AND NULLIF(ARTUT_NUMERO_FACTURE, '') IS NULL
                  {(seulementLaDemande ? "AND ARTUT_NUM_DEMANDE = @demande" : "")}
            ORDER BY ARTUT_NUM_DEMANDE, ARTUT_ID_ARTUT
            """, ct, new SqlParameter("@affaire", affaire.Value), new SqlParameter("@client", client), new SqlParameter("@demande", numeroDemande)))
            while (await r.ReadAsync(ct))
                articles.Add(new Article(r.GetInt32(0), r.GetDecimal(1), r.GetDecimal(2), Convert.ToInt32(r.GetValue(3), CultureInfo.InvariantCulture),
                    r.GetDecimal(4), r.GetDecimal(5), r.GetDecimal(6)));

        // Le client et son adresse par défaut (_setAdresseFacture) ; un compte PC a un tiers payeur, non repris.
        string designation, abrege;
        bool comptePc;
        await using (var r = await geste.LireAsync("""
            SELECT LTRIM(RTRIM(CONCAT(ISNULL(RTRIM(c.Civilite), ''), ' ', ISNULL(RTRIM(c.Nom), ''), ' ', ISNULL(RTRIM(c.Prenom), '')))), ISNULL(RTRIM(c.Abrege), ''), c.EstComptePc
            FROM fac.ClientNomme AS c WHERE c.Id = @client
            """, ct, new SqlParameter("@client", client)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"Le client n° {client} des articles tarifés n'existe pas dans la base de ce greffe.");
            designation = r.GetString(0);
            abrege = r.GetString(1);
            comptePc = r.GetBoolean(2);
        }
        int? payeur = null;
        if (comptePc && payeurChoisi is 0) payeur = null;
        else if (comptePc && payeurChoisi is { } choisi) payeur = choisi;
        else if (comptePc)
        {
            var (p, refusPayeur) = await TiersPayeurPcAsync(geste, client, ct);
            if (p is null) return (null, refusPayeur);
            payeur = p;
        }
        (string? Ligne, string? Suite, string? CodePostal, string? Localite, string? Pays, int? IdAdresse) adresse = (null, null, null, null, null, null);
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) CASE WHEN a.ComplementNumero > '' AND a.NumeroVoie > '' AND ca.LigneAdresse LIKE a.NumeroVoie + ' ' + a.ComplementNumero + '%'
                                THEN STUFF(ca.LigneAdresse, LEN(a.NumeroVoie) + 1, 1, '')
                                WHEN ca.LigneAdresse = '.' AND a.Id IS NOT NULL AND ISNULL(a.NomVoie, '') = '' THEN '' ELSE ca.LigneAdresse END,
                   ca.SuiteAdresse, ca.CodePostal, ca.Localite, ca.Pays, ca.IdAdresse
            FROM fac.AdresseDeClient AS ca LEFT JOIN rcs.Adresse AS a ON a.Id = ca.IdAdresse WHERE ca.IdClient = @client ORDER BY ca.ParDefaut DESC, ca.Id
            """, ct, new SqlParameter("@client", client)))
            // Facture._setAdresseFacture (Facture.cs:833-857) : le complement se colle au numero (« 570A », :842 : (" " + complement).Trim()) ; la ligne finit toujours par « " " + nom de voie » (:847), donc une voie saisie dans le complement
            // laisse un blanc, jamais le « . » de :849 qu'elle n'atteint pas ; un client sans adresse (:836) laisse l'adresse de la facture vide.
            // fix-ok: cause mesuree (lot 33 du plan-9ec7f16d) -- la V3 ecrivait ce « . », imprime sur 18 factures de 40.
            if (await r.ReadAsync(ct))
                adresse = (Texte(r, 0, 255) is { Length: > 0 } l ? l : " ", Texte(r, 1, 255), Texte(r, 2, 10), Texte(r, 3, 255), Texte(r, 4, 3), r.IsDBNull(5) ? null : r.GetInt32(5));

        var (tva, ttc) = Montants(articles.Select(a => (a.PrixUht, a.Taux, a.Quantite, a.Bodacc, a.Inpi, a.Autre)));

        var n = await geste.AttribuerNumeroAsync(new Contrats.Numerotation.DemandeNumero(Serie, geste.Maintenant.Year), ct);
        if (n.Code != Contrats.Numerotation.CodesNumerotation.Ok || string.IsNullOrEmpty(n.Numero))
            return (null, $"Numérotation {Serie} : {n.Message ?? "aucun numéro donné"} (code {n.Code}). La facture n'est pas enregistrée.");
        var numero = n.Numero;

        // FACTU_TYPE_PIECE : RIG_DEV la porte NOT NULL DEFAULT ('F') (sys.default_constraints de SQL-DEV\DEV, lu le 22/12/2026 ; ses 1 680 856
        // factures sont toutes 'F'), colonne arrivee apres la copie de dev du 04/12. La base V3 la recoit sans son DEFAULT (aucun DEFAULT sur v2.*,
        // CreationV2.DefautsRigDev) : sans elle, toute facture levait « Cannot insert the value NULL into column 'FACTU_TYPE_PIECE' » (lot 7 du
        // plan-2e5c5f29, « Facturer les ordonnances » sur une copie de RIG_DEV du 22/12/2026). Une base de banc peut ne pas porter la colonne.
        var typePiece = await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_TYPE_PIECE", ct);
        await geste.EcrireAsync($"""
            INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_MONTANT_TTC, FACTU_DATE_CREATION, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_ID_UTLST,
                FACTU_DESIGNATION_FACTURATION, FACTU_LIGNE_ADRESSE_FACTURATION, FACTU_SUITE_ADRESSE_FACTURATION, FACTU_CODE_POSTAL_FACTURATION,
                FACTU_LOCALITE_POSTALE_FACTURATION, FACTU_PAYS_FACTURATION, FACTU_MONTANT_TVA, FACTU_NIVEAU_RELANCE{(typePiece ? ", FACTU_TYPE_PIECE" : "")})
            VALUES (@numero, @ttc, @maintenant, @demande, @client, @utilisateur, @designation, @ligne, @suite, @cp, @localite, @pays, @tva, 0{(typePiece ? ", 'F'" : "")})
            """, ct, new SqlParameter("@numero", numero), new SqlParameter("@ttc", ttc), new SqlParameter("@maintenant", geste.Maintenant),
            new SqlParameter("@demande", numeroDemande), new SqlParameter("@client", client),
            new SqlParameter("@utilisateur", (object?)await DemandeClotureeV2.UtilisateurV2Async(geste, ct) ?? DBNull.Value),
            new SqlParameter("@designation", designation.Length > 255 ? designation[..255] : designation),
            new SqlParameter("@ligne", (object?)adresse.Ligne ?? DBNull.Value),
            new SqlParameter("@suite", (object?)adresse.Suite ?? DBNull.Value), new SqlParameter("@cp", (object?)adresse.CodePostal ?? DBNull.Value),
            new SqlParameter("@localite", (object?)adresse.Localite ?? DBNull.Value), new SqlParameter("@pays", (object?)adresse.Pays ?? DBNull.Value),
            new SqlParameter("@tva", tva));
        // Facture._ReprendreIdentiteClient (Facture.cs:1165-1178 du tag 2026.6.6, #2677) : SIREN, SIRET et TVA du client, avec sa désignation. Rien
        // chez le client : NULL (les factures de RIG_DEV sans eux). Un greffe dont la base n'a pas les trois colonnes : rien, comme RIG v2.
        if (await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_CLIEN_SIREN", ct)
            && await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_CLIEN_SIRET", ct)
            && await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_CLIEN_TVA_INTRA", ct))
            await geste.EcrireAsync("""
                UPDATE v2.FACTURE SET FACTU_CLIEN_SIREN = NULLIF(LEFT(LTRIM(RTRIM(c.Siren)), 9), ''), FACTU_CLIEN_SIRET = NULLIF(LEFT(LTRIM(RTRIM(c.Siret)), 14), ''),
                    FACTU_CLIEN_TVA_INTRA = NULLIF(LEFT(LTRIM(RTRIM(c.TvaIntracommunautaire)), 20), '')
                FROM fac.ClientNomme AS c WHERE c.Id = FACTU_ID_CLIEN AND FACTU_NUMERO_FACTURE = @numero
                """, ct, new SqlParameter("@numero", numero));
        // Facture.UpdateInfoClient (:754-764) : l'adresse de base de la facture. Une base de banc peut ne pas porter la colonne (RIG_DEV la porte).
        if (adresse.IdAdresse is { } idAdresseBase && await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_ID_ADRBS", ct))
            await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_ID_ADRBS = @a WHERE FACTU_NUMERO_FACTURE = @numero", ct,
                new SqlParameter("@a", idAdresseBase), new SqlParameter("@numero", numero));
        // Facture.Sauve (:753-771) : le tiers payeur d'une facture de compte PC.
        if (payeur is { } idPayeur)
            await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_ID_PYEUR = @p WHERE FACTU_NUMERO_FACTURE = @numero", ct,
                new SqlParameter("@p", idPayeur), new SqlParameter("@numero", numero));
        // « Références client », « À l'attention de » (OPE_FACTURE_INFOS.cs:54-57), avant le flux qui les porte. Une base de banc peut ne pas avoir les colonnes.
        foreach (var (colonne, valeur) in new[] { ("FACTU_REFERENCES_CLIENT", zones.References), ("FACTU_ALATTENTION", zones.Attention) })
            if (!string.IsNullOrWhiteSpace(valeur) && await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", colonne, ct))
                await geste.EcrireAsync($"UPDATE v2.FACTURE SET {colonne} = @v WHERE FACTU_NUMERO_FACTURE = @numero", ct,
                    new SqlParameter("@v", valeur.Trim()), new SqlParameter("@numero", numero));
        foreach (var a in articles)
            await geste.EcrireAsync("""
                UPDATE v2.ARTICLE_UTILISE SET ARTUT_NUMERO_FACTURE = @numero, ARTUT_NUM_DEMANDE = ISNULL(ARTUT_NUM_DEMANDE, @demande) WHERE ARTUT_ID_ARTUT = @id
                """, ct, new SqlParameter("@numero", numero), new SqlParameter("@demande", numeroDemande), new SqlParameter("@id", a.Id));
        // NF525 : la facture et ses articles écrits, elle entre dans la file de trg_AfterInsertFacture (Facture.cs:1115, SignatureNf525V2.cs).
        await SignatureNf525V2.NouvelleFactureAsync(geste, numero, articles.Count, ct);
        if (marquerFacturee) await MarquerFactureeAsync(geste, idDemande, ct);
        if (rangerFlux) await RangerFluxAsync(geste, numero, ct);

        return (new FactureEcrite(numero, numeroDemande, client, abrege, ttc, tva, [.. articles.Select(a => a.Id)], payeur), null);
    }

    // fix-ok: cause mesuree (lot 35 du plan-9ec7f16d, 24/12/2026, demandes 7010131 et 6997003) -- la V3 laissait FACTU_NUMERO_GED_DONNEES_XML vide ; RIG_DEV la porte sur toutes les
    // factures depuis le 11/03/2026 (3 192 sur 3 278 depuis le 10/03), aucune avant le 09/03.
    /// <summary>
    /// Range le flux XML de la facture dans la GED et pose son numéro sur elle (Facture.SetFluxXML, Facture.cs:790-800 et 822-828) : le même flux que l'édition
    /// (<see cref="Editions.Facture.FluxAsync"/>), relu dans la transaction, références et « à l'attention de » comprises -- à appeler quand la facture est complète. Une facture
    /// que RIG v2 ne saurait pas fusionner (client sans adresse, demande sans affaire) reste sans flux : « Visualiser » en dit la raison.
    /// </summary>
    internal static async Task RangerFluxAsync(GesteEnCours geste, string numeroFacture, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_NUMERO_GED_DONNEES_XML", ct) || !await DemandeClotureeV2.TableAsync(geste, "v2.GED_RIG", ct)) return;
        var flux = await Editions.Facture.FluxAsync(new Editions.Facture.Lecture(geste.Base, geste.Transaction), numeroFacture, null, geste.Maintenant, ct);
        if (flux.Document is null) return;
        var document = await EditionsV2.FluxAsync(geste, flux.Document.ToString(), ct, "FACTURE.FACTU_NUMERO_GED_DONNEES_XML", new System.Text.UTF8Encoding(false));
        await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_NUMERO_GED_DONNEES_XML = @d WHERE FACTU_NUMERO_FACTURE = @f", ct, new SqlParameter("@d", document), new SqlParameter("@f", numeroFacture));
    }

    /// <summary>
    /// La demande marquée facturée (Demande.SetFacture, Outils\DLL\RigMetier\Demande\Demande.cs:2609-2611 : DMND_FACTURE = la facture existe),
    /// facture numérotée OU tarification : RIG v2 l'appelle sur l'objet Facture tarifé aussi (PROC_FACTURE.DoValider, PROC_FACTURE.cs:490 ;
    /// Facture.CreateFactureSimpleFactureOuTarife, Facture.cs:190). Mesuré sur RIG_DEV le 04/12/2026, demandes validées depuis 2025 aux
    /// seuls articles tarifés : OPE 284 sur 285, MJUD 242 sur 242, MJUDS 114 sur 117, GCONV 22 sur 23 cochées.
    /// </summary>
    // fix-ok: la tarification de la V3 (FacturationV2.TarifierAsync, FacturerInstanceAsync tarifer) laissait la demande non facturée ; banc rouge
    // (5 échecs, Apres\PROC_MESIN, Apres\PROC_GCONV, PROC_RETAUD) avant que les deux chemins passent par ici.
    internal static Task<int> MarquerFactureeAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
        => geste.EcrireAsync("UPDATE rcs.Demande SET EstFacturee = 1 WHERE Id = @id", ct, new SqlParameter("@id", idDemande));

    /// <summary>
    /// LE TIERS PAYEUR D'UNE FACTURE DE COMPTE PC (Facture.Sauve, Outils\DLL\RigMetier\Facture\Facture.cs:753-771) : le payeur par défaut du
    /// client (Payeur.GetDefaultPayeur, Payeur.cs:102-128) -- celui de la PC dont c'est le client (PRCLL_ID_PYEUR ; GetProcedureCollectiveByIdClient,
    /// ProcedureCollective.cs:2713-2718), sinon de la prévention (PREVE_ID_PYEUR), sinon le payeur par défaut du greffe (GREFFE_PARAMETRE.
    /// GRPAR_ID_PAYEUR_DEFAUT, soc.ParametreGreffe en V3), sinon le « * DEBITEUR * » sans identifiant (GetPayeurDebiteur, :93-100). Sans
    /// identifiant, RIG v2 le crée à l'image de la PC (CreateAndSauveTiersPayeur_ForPC / _ForPRV, :191-238) : le payeur du client s'il en a un
    /// (PYEUR_ID_CLIEN), sinon un payeur « DEBITEUR » non principal, au nom du client (Client.GetDesignation, Client.cs:1165-1177 : civilité
    /// abrégée sauf PM, nom, prénom) et à sa première adresse -- sans adresse, l'erreur de RIG v2 (:200), au mot près. RIG v2 ne réécrit pas la
    /// PC (l'objet lu par Facture.Sauve n'est pas sauvé) : le payeur créé se retrouve ensuite par son client. Rend l'identifiant, ou le refus.
    /// </summary>
    // fix-ok: ajout, pas un correctif (lot 8, plan-0b5d53ce, 03/12/2026) -- mesuré sur RIG_DEV : 653 des 655 factures DEPPC, toutes les
    // DEPPCM et INTCREA sont au compte PC de la procédure avec un FACTU_ID_PYEUR ; le refus « tiers payeur non repris » empêchait toute
    // facture d'une PC. Trois éditions pour un seul ajout (refus retiré, colonne écrite, payeur calculé).
    internal static async Task<(int? Payeur, string? Refus)> TiersPayeurPcAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        int? pc = null, prevention = null, payeurPc = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id AS PRCLL_ID_PRCLL, IdPayeur AS PRCLL_ID_PYEUR FROM pcol.ProcedureCollective WHERE IdClient = @c ORDER BY Id
            """, ct, new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct)) { pc = r.GetInt32(0); payeurPc = r.IsDBNull(1) ? null : r.GetInt32(1); }
        if (pc is null && await DemandeClotureeV2.TableAsync(geste, "pcol.Prevention", ct))
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) Id AS PREVE_ID_PREVE, IdPayeur AS PREVE_ID_PYEUR FROM pcol.Prevention WHERE IdClient = @c ORDER BY Id
                """, ct, new SqlParameter("@c", client)))
                if (await r.ReadAsync(ct)) { prevention = r.GetInt32(0); payeurPc = r.IsDBNull(1) ? null : r.GetInt32(1); }

        async Task<int?> ExisteAsync(int? id)
        {
            if (id is not { } i) return null;
            await using var r = await geste.LireAsync("SELECT 1 FROM fac.PayeurNomme WHERE Id = @p", ct, new SqlParameter("@p", i));
            return await r.ReadAsync(ct) ? i : null;
        }
        var payeur = await ExisteAsync(payeurPc);
        if (payeur is null && await DemandeClotureeV2.TableAsync(geste, "soc.ParametreGreffe", ct))
        {
            int? defaut = null;
            await using (var r = await geste.LireAsync("SELECT CONVERT(nvarchar(50), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_ID_PAYEUR_DEFAUT'", ct))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)
                    && int.TryParse(r.GetString(0).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var d)) defaut = d;
            payeur = await ExisteAsync(defaut);
        }
        if (payeur is { } trouve && trouve != 0) return (trouve, null);

        // CreateAndSauveTiersPayeur_ForPC / _ForPRV : le payeur du client, sinon un « DEBITEUR » à son image.
        if (pc is null && prevention is null)
            return (null, $"Le client n° {client} est un compte de procédure collective sans procédure ni prévention : RIG v2 n'a pas de tiers payeur " +
                          "à lui donner (Facture.Sauve). Rien n'est facturé.");
        return await PayeurDuClientAsync(geste, client, ct);
    }

    /// <summary>
    /// Le nom d'un client tel que RIG v2 l'écrit sur la demande, l'édition de la facture et le payeur (Client.GetDesignation, RigMetier\Facture\Client.cs:1262-1274) : sa civilité abrégée
    /// (« Me »), jamais « PM », son nom, son prénom. FACTU_DESIGNATION_FACTURATION garde, elle, le code de la civilité (Facture._setAdresseFacture, Facture.cs:1139-1140 : « PM ROCGA »).
    /// </summary>
    internal static async Task<string> DesignationClientAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT LTRIM(CONCAT(CASE WHEN ISNULL(RTRIM(c.Civilite), '') IN ('', 'PM') THEN '' ELSE ISNULL(RTRIM(cv.LibelleAbrege), '') + ' ' END,
                                RTRIM(c.Nom), CASE WHEN c.Prenom IS NULL THEN '' ELSE ' ' + RTRIM(c.Prenom) END))
            FROM fac.ClientNomme AS c LEFT JOIN ref.Civilite AS cv ON cv.Code = c.Civilite WHERE c.Id = @c
            """, ct, new SqlParameter("@c", client));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : "";
    }

    /// <summary>
    /// CreateAndSauveTiersPayeur_ForPC / _ForPRV (Payeur.cs:191-238), sans la recherche du payeur par défaut : le payeur du client
    /// <paramref name="client"/> s'il en a un (PYEUR_ID_CLIEN), sinon un payeur « DEBITEUR » non principal à son nom et à sa première adresse.
    /// La création d'une prévention (PROC_NPC mode NPR) l'appelle directement (OPE_PREVENTION.cs:462-464, DoSauver).
    /// </summary>
    internal static async Task<(int? Payeur, string? Refus)> PayeurDuClientAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM fac.Payeur WHERE IdClient = @c ORDER BY Id", ct,
                         new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct)) return (r.GetInt32(0), null);
        var libelle = await DesignationClientAsync(geste, client, ct);
        (string? Ligne, string? Suite, string? CodePostal, string? Localite)? adresse = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) LigneAdresse, SuiteAdresse, CodePostal, Localite FROM fac.AdresseDeClient WHERE IdClient = @c ORDER BY Id", ct,
                         new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct)) adresse = (Texte(r, 0, 255), Texte(r, 1, 255), Texte(r, 2, 32), Texte(r, 3, 255));
        if (adresse is not { } a)
            return (null, "Erreur lors de la création du tiers payeur de la PC à partir de son client ! L'adresse du client n'a pas été trouvé !");
        var id = await ClientsFac.CreerPayeurAsync(geste, new Dictionary<string, object?>
        {
            ["IdClient"] = client, ["Abrege"] = "DEBITEUR", ["Libelle"] = libelle.Length > 100 ? libelle[..100] : libelle, ["EstPrincipal"] = false,
            ["LigneAdresse"] = a.Ligne, ["SuiteAdresse"] = a.Suite, ["CodePostal"] = a.CodePostal, ["Localite"] = a.Localite,
        }, ct);
        return (id, null);
    }

    /// <summary>
    /// Les montants d'une facture (Facture.Sauve, :776-788) : TVA = somme arrondie au centime de prix HT x taux x quantité, TTC = TVA +
    /// somme (prix HT x quantité + BODACC + INPI + autres débours), TVA à 0 quand le TTC est nul. Partagé avec la facture d'un dépôt
    /// (FacturationV2.cs : le montant encaissé par défaut, calculé avant toute écriture).
    /// </summary>
    internal static (decimal Tva, decimal Ttc) Montants(IEnumerable<(decimal PrixUht, decimal Taux, int Quantite, decimal Bodacc, decimal Inpi, decimal Autre)> lignes)
    {
        var l = lignes.ToList();
        // L'arrondi est celui de Math.Round(x, 2) (Facture.cs:786), AU PAIR : 20,125 donne 20,12. fix-ok: mesuré le 29/11/2026 au banc du
        // parcours (Sondes/Factures.cs, formalité 1,25 HT à 10 %) : l'arrondi « au-dessus » (AwayFromZero) écrivait TVA 20,13 / TTC 171,38
        // au lieu de 20,12 / 171,37.
        var tva = decimal.Round(l.Sum(a => a.PrixUht * (a.Taux / 100m) * a.Quantite), 2, MidpointRounding.ToEven);
        var ttc = tva + l.Sum(a => a.PrixUht * a.Quantite + a.Bodacc + a.Inpi + a.Autre);
        return (ttc == 0 ? 0 : tva, ttc);
    }

    private static string? Texte(SqlDataReader r, int i, int longueur)
        => r.IsDBNull(i) ? null : r.GetString(i).Trim() is { Length: > 0 } t ? (t.Length > longueur ? t[..longueur] : t) : null;
}
