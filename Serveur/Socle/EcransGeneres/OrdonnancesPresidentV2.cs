using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// FACTURER EN SERIE LES ORDONNANCES DU PRESIDENT QUI CLOSENT UNE INJONCTION DE DEPOSER (lot 4 du plan-2e5c5f29, 21/12/2026). RIG v2 le fait une
/// instance a la fois, par une MJUD (PROC_MJUD, « Modifier les données d'une affaire ») avec la facturation cochee ; ici, l'agent coche les
/// instances a l'ecran des injonctions -- « Injonctions comptes annuels » (PROC_DCA_INJ, nature SDCA : LecteurInjonctionsComptesAnnuels) ou
/// « Injonctions bénéficiaires » (PROC_DBE_INJ, nature SDBE : LecteurInjonctionsBeneficiaires), groupe <see cref="GroupeAFacturer"/> -- et
/// le geste <see cref="Facturer"/> ecrit pour CHACUNE ce que la MJUD ecrit. La mesure, le tableau de couverture et ce qui reste :
/// docs/reconstruction/operations-terrain.md, « Ordonnances présidentielles (JROP) ».
///
/// CONSTATS (RIG_DEV en lecture seule : sqlcmd -S SQL-DEV\DEV -d RIG_DEV -E -C, le 21/12/2026 ; « m » = les 4 171 MJUD validees depuis 2025 sur
/// une instance JROP, la requete du plan : DEMANDE d JOIN DOSSIER_DEMANDE j ON j.DSSDM_ID_DMND = d.DMND_ID_DMND AND j.DSSDM_CODE_SEQUENCEUR = '2J'
/// JOIN INSTANCE i ON i.INSTN_ID_INSTN = TRY_CONVERT(int, j.DSSDM_VALEUR_SEQUENCEUR) JOIN CODE_AFFAIRE ca ON ca.R_CODEAFFAIR_VALEUR =
/// i.INSTN_CODE_AFFAIRE WHERE d.DMND_CODE_PROSS = 'MJUD' AND d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_DATE_VALIDATION >= '20250101' AND
/// ca.R_CODEAFFAIR_TYPE_NUM_ROLE = 'JROP') :
///   (a) 954 de ces MJUD n'ecrivent NI decision NI evenement : elles FACTURENT (914) l'ordonnance que le retour de cabinet (MJUDS) vient de
///       rendre -- astreinte liquidee OPDCAASTRE 365 et DCAASTR15 261, retrait du role NPAI 110, divers 91... ; et 905 reprennent l'ordonnance
///       de retrait du role que le DEPOT a ecrite (SURV_REGUL, 703) ou le retour NPAI (RETOURLRAR, 216) pour l'editer et la FACTURER (670).
///       Leurs factures : l'article titre que l'agent saisit selon l'ordonnance (24-DCAINJF_ASTR, _NPAI, _RET, _DEPO, DBE de meme ; un titre
///       par type, mesure : RETROLNPAI -> DCAINJF_NPAI 202 fois sur 202 ; aucun reglage de RIG v2 ne les lie, la ligne de l'ecran nomme
///       l'ordonnance), sa composition et 801 ; 942 des 954 sont faites en series de 10 et plus (agent, jour).
///   (b) LA FORME (les 2 255 factures de m, lues colonne a colonne) : la facture sur la demande MJUD, au client d'une partie de l'instance,
///       references client = le role (2 255/2 255), SANS commentaire ni « a l'attention de » (2 255/2 255) ; le commentaire « role nom
///       courant » (Instance.CommentaireFacturation) est porte par le PREMIER ARTICLE (2 260 articles commentes pour 2 255 factures) ; les
///       articles dans l'affaire de l'instance (10 133 sur 10 257). L'EDITION de la facture (FacturationV2.EditionFactureInstanceAsync, que la
///       fiche « Modifier une instance » pose aussi ; GenererEditionFacture, Rig_Etape_Facture\
///       OPE_FACTU_GESTCOM.cs:1555-1577, appelee :1546-1548 en mode « Facturer » hors PC et prevention) : reglage LOT2_FACTURE, RIG_LOT_UN,
///       « Facture », FACT_3_IMP, processus FACT, un exemplaire (1 658/1 658), source INSTANCE = son numero source, libelle source = le nom
///       de la demande (1 627), imprimee a la creation (ImpressionAuto vrai ; 762 restent a 1, la file la remet a 0), destinataire ENTITE le
///       client facture : son id (1 609), ses nom et prenom (1 619), son adresse ; numeros « role repertoire » (1 627).
///   (c) LA DEMANDE : MJUD validee comme toute MJUD (SauvegardeInstanceV2, au nom des parties ; PROC_MJUD.cs:125-133), cochee facturee.
///   (d) DBE (les 455 factures des MJUD validees depuis 2025 sur une instance INJRBE, lues le 22/12/2026) : la meme forme -- references = le
///       role (455/455), sans commentaire ni « a l'attention de » (455/455), le premier article porte « role nom courant » (453 ; 455 articles
///       commentes), tous les articles dans l'affaire de l'instance (2 520/2 520) ; les titres 24-DBEINJF_NPAI (OPNPAIDBE, 203), _DEPO
///       (OPRETDBE, 96), _ASTR (OPLIQDBE10, 24), 24-DBEINJF_NPAI compose de 24-23, 24-9, 24-902 (D2534501962 : 24-DBEINJF_NPAI, 24-23, 24-9,
///       24-902). L'edition FACT_3_IMP n'est que sur 157 des 455 : la facture dont la demande porte SES articles l'a toujours (155/155 ; POP5
///       1 465/1 465), celle qui ne reprend que des articles tarifes par une autre demande presque jamais (2/300 ; POP5 2/332) -- ni la date ni
///       l'agent n'en decident (lot 5 du plan-2e5c5f29, 22/12/2026). Le geste ecrit ses articles sur la MJUD : il pose l'edition.
/// LE DROIT : RIG v2 facture ces ordonnances dans la MJUD, que l'accueil n'ouvre qu'a l'agent qui a sa fonction (FormRigClientAccueil.cs:1925,
/// refus :1947) ; l'ecran des injonctions n'exige que la sienne (IDCA, IDBE : DroitsDesGestes). Le geste exige donc MJUD en plus, avant tout.
/// LA REGLE « ORDONNANCE A FACTURER » (<see cref="AFacturerSql"/>) : une instance d'INJONCTION (relance @relance de la diligence @nature : la
/// relance IDCA qui porte l'instance, InjonctionsIsurv), dont la DERNIERE decision n'est plus l'injonction (le type du reglage ISURV
/// TypeDecision de la nature) et que rien n'a facturee : aucune demande facturee, hors celle de l'injonction (OPE, InjonctionsIsurv), ni
/// liee a l'instance (2J) ni dans son affaire -- le depot qui regularise y passe et y paie la surveillance (FT 18040, RegularisationInjonctionV2),
/// un avoir aussi. Mesure sur les instances POP5 et INJRBE enrolees depuis 2024 (types de 10 instances et plus) : ces ordonnances finissent
/// facturees (DCAASTR15 435 sur 440, OPDCAASTRE 388/397, RETROLNPAI 331/351, OPNPAIDBE 220/221) ; par le seul lien 2J, 507 resteraient a
/// facturer, dont 102 payees au depot DCA et 131 soldees par un avoir dans leur affaire ; par les deux, 280 (OPRETDCA 103, RETROLEOP 129...).
/// FACTUREE = DMND_FACTURE a 1 OU une facture ecrite pour la demande (<see cref="Facturee"/>, lot 7 du plan-2e5c5f29, 22/12/2026). RIG_DEV
/// (lecture seule) : 45 des 2 305 MJUD validees depuis 2025 qui ont une FACTURE (type F) gardent DMND_FACTURE a 0 -- ainsi D2534501988,
/// facture 25-087435 du 11/12/2025, de l'instance 487548 ; par l'indicateur seul, 47 des 611 lignes de la regle (SDCA 46 sur 604, SDBE 1 sur
/// 7) etaient deja facturees et le geste les aurait facturees une seconde fois.
/// CONTROLES, avant toute ecriture : au moins une ligne ; les articles saisis lisibles (FacturationV2.ArticlesSaisis) ; puis par instance --
/// introuvable, hors de la regle (pas une injonction, encore a l'injonction, deja facturee), tenue par une autre demande (VerrouDemandeV2,
/// PROC_MJUD.cs:126-133), sans partie a facturer (FacturationV2.ClientInstanceAsync), une facture que RIG v2 ne creerait pas
/// (FacturationV2.MotifFactureInstanceAsync : article ni PR ni TI, aucun article dans les tarifs). Une instance refusee passe SEULE en rouge
/// (IssueGeste.Ligne), les autres sont facturees dans la meme transaction ; une saisie refusee sur TOUTES est le champ a corriger.
/// NON REPRIS (nomme) : l'encaissement a la facture (une serie n'en a pas : aucune des 2 255) ; le client saisi a la main (les parties le
/// donnent) ; l'ordonnance rendue DANS la MJUD (618 de m : la decision, son edition et sa facture), qui reste a « Modifier une instance ».
/// </summary>
internal static class OrdonnancesPresidentV2
{
    /// <summary>Le geste du descripteur, au mot pres.</summary>
    internal const string Facturer = "Facturer les ordonnances";

    /// <summary>La saisie de l'action : les articles, comme le champ « Articles » de la facturation d'une MJUD.</summary>
    internal const string ChampArticles = "Articles à facturer";

    /// <summary>Le groupe des lignes que le geste vise, et le prefixe de leur Id.</summary>
    internal const string GroupeAFacturer = "Ordonnance à facturer", PrefixeInstance = "instance:";

    /// <summary>Le processus de la demande ecrite : la MJUD (constat (c)).</summary>
    private const string CodeProcessus = "MJUD";

    /// <summary>
    /// Les instances d'injonction de la nature <paramref name="nature"/> (relance <paramref name="relance"/>) dont l'ordonnance est a facturer
    /// (voir l'en-tete), avec leur dossier et leur derniere ordonnance. Une table du greffe absente (base de banc partielle) : aucune ligne.
    /// LA REQUETE PART DES RELANCES (lot 6 du plan-2e5c5f29, 22/12/2026) : relance @relance ⋈ diligence @nature ⋈ action, la derniere relance
    /// par instance (ROW_NUMBER, Rang = 1, comme le TOP (1) ... ORDER BY r.Id DESC d'avant), puis l'instance et sa derniere decision. Partir de
    /// TOUTES les instances pour chercher leur relance faisait lire la table des instances entiere a chaque ouverture de l'ecran. Mesure sur
    /// RIG_DEV (lecture seule, la requete traduite en RELANCE_RCS, DILIGENCE_RCS, ACTION_RCS, NATURE_DILIGENCE_PARAM ; 4 passages de suite) :
    ///   SDCA/IDCA : avant 604 lignes en 10,4 s, 9,6 s, 7,6 s ; apres 604 lignes en 1,8 s puis 0,22 s, 0,13 s, 0,11 s ;
    ///   SDBE/IDBE : avant 7 lignes en 6,2 s, 6,4 s, 7,0 s ; apres 7 lignes en 0,33 s puis 0,04 s ;
    ///   resultat identique : (avant EXCEPT apres) et (apres EXCEPT avant) vides pour les deux natures. Le client abandonne a 30 s
    ///   (Pont/ClientServeur.cs).
    /// Le reglage TypeDecision de la nature se lit dans rcs.ReglageDiligence (niveau Nature), comme InjonctionsIsurv.PreparerAsync.
    /// fix-ok: cause mesuree le 22/12/2026 (lot 7) -- RCS-002 (main d224b6df) supprime rcs.ParametreNatureDiligence, que cette regle lisait encore :
    /// les deux ecrans d'injonctions et EcransGeneresBaseCheck s'arretaient sur « Invalid object name 'rcs.ParametreNatureDiligence' ».
    /// </summary>
    internal static string AFacturerSql(string nature, string relance) => $"""
        SELECT i.INSTN_ID_INSTN AS IdInstance, i.INSTN_NUM_ROLE AS Role, inj.IdDossier, od.DCJDC_TYPE_DECISION AS TypeOrdonnance,
               od.DCJDC_DATE_PREVUE AS DatePrevue
        FROM (SELECT r.IdInstance, a.IdDossier, ROW_NUMBER() OVER (PARTITION BY r.IdInstance ORDER BY r.Id DESC) AS Rang
              FROM rcs.Relance AS r
              JOIN rcs.Diligence AS g ON g.Id = r.IdDiligence AND g.NatureDiligence = '{nature}'
              JOIN rec.ActionRegistre AS a ON a.Id = g.IdActionRcs
              WHERE r.TypeRelance = '{relance}' AND r.IdInstance IS NOT NULL) AS inj
        JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = inj.IdInstance
        CROSS APPLY (SELECT TOP (1) d.DCJDC_TYPE_DECISION, d.DCJDC_DATE_PREVUE FROM v2.DECISION_JUDICIAIRE AS d
                     WHERE d.DCJDC_ID_INSTN = i.INSTN_ID_INSTN ORDER BY d.DCJDC_ID_DCJDC DESC) AS od
        WHERE inj.Rang = 1
          AND od.DCJDC_TYPE_DECISION <> (SELECT TOP (1) p.Valeur FROM rcs.ReglageDiligence AS p
                                         WHERE p.Niveau = 'Nature' AND p.NatureDiligence = '{nature}' AND p.CodeProcessus = 'ISURV' AND p.Ordre IS NULL
                                           AND p.TypeParametre = 'CritereMetier' AND p.Nom = 'TypeDecision' ORDER BY p.Id)
          AND NOT EXISTS (SELECT 1 FROM v2.DOSSIER_DEMANDE AS jf JOIN v2.DEMANDE AS df ON df.DMND_ID_DMND = jf.DSSDM_ID_DMND
                          WHERE jf.DSSDM_CODE_SEQUENCEUR = '2J' AND jf.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), i.INSTN_ID_INSTN)
                            AND {Facturee("df")} AND df.DMND_CODE_PROSS <> 'OPE')
          AND NOT EXISTS (SELECT 1 FROM v2.DEMANDE AS da WHERE da.DMND_ID_AFFRE = i.INSTN_ID_AFFRE AND {Facturee("da")} AND da.DMND_CODE_PROSS <> 'OPE')
        """;

    /// <summary>La demande d'alias <paramref name="d"/> est facturee : son indicateur, ou une facture ecrite pour elle (en-tete, FACTUREE).</summary>
    private static string Facturee(string d)
        => $"({d}.DMND_FACTURE = 1 OR EXISTS (SELECT 1 FROM v2.FACTURE AS f_{d} WHERE f_{d}.FACTU_NUM_DEMANDE = {d}.DMND_NUM_DEMANDE))";

    /// <summary>
    /// La ligne « Ordonnance à facturer » des deux ecrans d'injonctions (LecteurInjonctionsComptesAnnuels, LecteurInjonctionsBeneficiaires) :
    /// <paramref name="nom"/> (le dossier), l'ordonnance nommee -- son type dit l'article a saisir --, sa date prevue (colonne
    /// <paramref name="colonneDate"/>) et le role ; Id « instance:&lt;id&gt; » (colonne <paramref name="colonneInstance"/>), marches 0, 1, 2.
    /// </summary>
    internal static LigneLue LigneAFacturer(SqlDataReader r, string nom, string colonneDate, string colonneInstance, string etat)
    {
        var type = FormeLigne.Texte(r, "TypeOrdonnance").Trim();
        var libelle = FormeLigne.Texte(r, "LibelleOrdonnance").Trim();
        var prevue = FormeLigne.DateDe(r, colonneDate);
        var role = FormeLigne.Texte(r, "Role").Trim();
        return new LigneLue(nom, FormeLigne.Joindre(libelle.Length > 0 ? $"Ordonnance {type} « {libelle} »" : $"Ordonnance {type}",
                                                    prevue is null ? null : $"prévue le {FormeLigne.Date(prevue)}",
                                                    role.Length > 0 ? $"rôle {role}" : null, "à facturer"),
                            GroupeAFacturer, etat, [0, 1, 2])
            { Id = PrefixeInstance + Convert.ToString(r[colonneInstance], CultureInfo.InvariantCulture) };
    }

    /// <summary>Une instance retenue, lue avant toute ecriture.</summary>
    private sealed record Retenue(string Id, int IdInstance, string Role, string NomCourant, DateTime Saisine, int IdAffaire, string Ordonnance);

    /// <summary>
    /// Le geste <see cref="Facturer"/> sur les lignes cochees de l'ecran des injonctions de la nature <paramref name="nature"/> (voir l'en-tete).
    /// </summary>
    internal static async Task<IssueGeste> FacturerAsync(GesteEnCours geste, string nature, string relance, CancellationToken ct)
    {
        // Le droit MJUD (en-tete, LE DROIT) : sans lui, RIG v2 n'ouvre pas la MJUD qui facture ; rien n'est lu ni ecrit.
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, CodeProcessus, ct)) return IssueGeste.Refuser(EditionsEtatsV2.NonAutorise(CodeProcessus));
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune ordonnance cochée : rien n'est facturé.");
        var texte = geste.Demande.Valeurs.GetValueOrDefault(ChampArticles)?.Trim() ?? "";
        if (texte.Length == 0) return IssueGeste.Refuser(new ChampEnErreur(ChampArticles, CreationV2.Obligatoire(ChampArticles)));
        var (saisis, illisible) = FacturationV2.ArticlesSaisis(texte);
        if (saisis is null || saisis.Count == 0)
            return IssueGeste.Refuser(new ChampEnErreur(ChampArticles, illisible ?? CreationV2.Obligatoire(ChampArticles)));

        // 1. Chaque instance, controlee AVANT toute ecriture.
        var retenues = new List<(Retenue Instance, FacturationV2.ClientChoisi Client)>();
        var refus = new List<ChampEnErreur>();
        var controlees = 0;
        var motifsFacture = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!id.StartsWith(PrefixeInstance, StringComparison.Ordinal)
                || !int.TryParse(id[PrefixeInstance.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            {
                refus.Add(IssueGeste.Ligne(id, "Cette ligne n'est pas une ordonnance à facturer : seules les lignes « " + GroupeAFacturer + " » se facturent."));
                continue;
            }
            var (instance, pourquoi) = await LireAsync(geste, n, id, nature, relance, ct);
            if (instance is null) { refus.Add(IssueGeste.Ligne(id, pourquoi!)); continue; }
            if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Instance", VerrouDemandeV2.SequenceurInstance,
                    n.ToString(CultureInfo.InvariantCulture), ct) is { } verrou)
            {
                refus.Add(IssueGeste.Ligne(id, verrou));
                continue;
            }
            var (client, _) = await FacturationV2.ClientInstanceAsync(geste, n, ct, recopier: false);
            if (client is null)
            {
                refus.Add(IssueGeste.Ligne(id, $"Instance {instance.Role} : aucune partie n'a de client ni d'adresse à qui facturer ; elle se facture dans « Modifier une instance », client saisi."));
                continue;
            }
            controlees++;
            if (await FacturationV2.MotifFactureInstanceAsync(geste, saisis, client, instance.Saisine, ct) is { } motif)
            {
                motifsFacture[motif] = motifsFacture.GetValueOrDefault(motif) + 1;
                refus.Add(IssueGeste.Ligne(id, $"Instance {instance.Role} : {motif.TrimEnd('.')}."));
                continue;
            }
            retenues.Add((instance, client));
        }
        // Les articles refuses sur TOUTES les instances controlees : c'est la saisie qui est fausse, son champ en rouge ; rien n'est ecrit.
        if (controlees > 0 && motifsFacture.FirstOrDefault(m => m.Value == controlees) is { Key: { } commun })
            return IssueGeste.Refuser(new ChampEnErreur(ChampArticles, commun));
        if (retenues.Count == 0) return IssueGeste.Refuser([.. refus]);

        // 2. Pour chacune, ce qu'une MJUD facturee ecrit (constats (b) et (c)) : Instance.Sauve, la demande MJUD validee, la facture, son edition.
        var traces = new List<TraceGeste>();
        var parInstance = new List<string>();
        foreach (var (i, propose) in retenues)
        {
            var sauvegarde = await SauvegardeInstanceV2.SauverAsync(geste, i.IdInstance, [], [], ct);
            var (demande, refusDemande) = await SauvegardeInstanceV2.DemandeInstanceAsync(geste, CodeProcessus, i.IdInstance, numerosAvecProcedure: false,
                SauvegardeInstanceV2.NomDemande.Parties, ct); // MJUD : le nom des parties (ETP_INFO_DEMANDE.cs:42, :61)
            if (demande is null) return IssueGeste.Refuser(refusDemande!); // la numerotation : le socle annule toute la serie
            // La recopie de la partie dans son client (Client.CreateClientInstance, Client.cs:856-863), lue plus haut sans ecrire.
            var client = (await FacturationV2.ClientInstanceAsync(geste, i.IdInstance, ct)).Client ?? propose;
            // Le commentaire de facturation de l'instance sur le premier article (constat (b) ; Instance.CommentaireFacturation, :380-387).
            var commentaire = FacturationV2.CommentaireInstance(i.Role, sauvegarde.NomCourantRefait ?? i.NomCourant);
            var articles = saisis.Select((a, k) => k == 0 && a.Commentaire is null ? a with { Commentaire = commentaire } : a).ToList();
            var (facture, idClientCree, motif) = await FacturationV2.FacturerInstanceAsync(geste, tarifer: false, i.IdAffaire,
                new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, i.IdAffaire), articles, client, i.Saisine, i.Role, "", ct);
            if (facture?.Facture is not { } ecrite) return IssueGeste.Refuser(IssueGeste.Ligne(i.Id, $"Instance {i.Role} : {motif ?? "la facture n'a pas pu être créée"}."));
            traces.Add(new("demande", $"la demande {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Numero = demande.Numero, Processus = CodeProcessus, Etat = "V", Instance = i.Role, Facturee = true }));
            traces.AddRange(facture.Traces(idClientCree, demande.Numero));
            var edition = await FacturationV2.EditionFactureInstanceAsync(geste, i.IdInstance, demande.Id, demande.Numero, ecrite.Numero,
                idClientCree ?? client.Id, client, ct);
            parInstance.Add($"{i.Role}, ordonnance {i.Ordonnance} (demande {demande.Numero} validée, {facture.Message()}, {edition})");
        }
        var faites = retenues.Count;
        var message = $"{faites} ordonnance{(faites > 1 ? "s" : "")} facturée{(faites > 1 ? "s" : "")} dans la base du greffe : {string.Join(" ; ", parInstance)}.";
        if (refus.Count > 0)
            message += refus.Count > 1 ? $" {refus.Count} instances refusées en rouge : rien n'est écrit pour elles." : " 1 instance refusée en rouge : rien n'est écrit pour elle.";
        return new IssueGeste.Fait(message, [.. traces], [.. retenues.Select(r => r.Instance.Id)]) { Erreurs = [.. refus] };
    }

    /// <summary>L'instance <paramref name="n"/> si elle est dans la regle (relue dans la transaction), sinon pourquoi elle n'y est pas.</summary>
    private static async Task<(Retenue? Instance, string? Pourquoi)> LireAsync(GesteEnCours geste, int n, string id, string nature, string relance,
        CancellationToken ct)
    {
        string role, nomCourant;
        DateTime? saisine;
        int? affaire;
        await using (var r = await geste.LireAsync("""
            SELECT INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_DATE_SAISINE_GREFFE, INSTN_ID_AFFRE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", n)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"Instance introuvable dans la base du greffe ({id}).");
            role = FormeLigne.Texte(r, "INSTN_NUM_ROLE").Trim();
            nomCourant = FormeLigne.Texte(r, "INSTN_NOM_COURANT");
            saisine = FormeLigne.DateDe(r, "INSTN_DATE_SAISINE_GREFFE");
            affaire = r["INSTN_ID_AFFRE"] is DBNull ? null : Convert.ToInt32(r["INSTN_ID_AFFRE"], CultureInfo.InvariantCulture);
        }
        string? ordonnance = null;
        await using (var r = await geste.LireAsync($"SELECT TypeOrdonnance FROM ({AFacturerSql(nature, relance)}) AS o WHERE o.IdInstance = @i", ct,
                         new SqlParameter("@i", n)))
            if (await r.ReadAsync(ct)) ordonnance = FormeLigne.Texte(r, "TypeOrdonnance").Trim();
        if (ordonnance is null) return (null, $"Instance {role} : {await HorsDeLaRegleAsync(geste, n, nature, relance, ct)}");
        if (affaire is not { } idAffaire)
            return (null, $"Instance {role} : elle n'a pas d'affaire, la facture n'a nulle part où s'inscrire ; elle se facture dans « Modifier une instance ».");
        if (saisine is not { } dateSaisine)
            return (null, $"Instance {role} : sans date de saisine, ses articles ne se tarifent pas (Instance.DateReferenceFacturation).");
        return (new Retenue(id, n, role, nomCourant, dateSaisine, idAffaire, ordonnance), null);
    }

    /// <summary>Pourquoi une instance n'est pas une ordonnance a facturer (la regle, en-tete) : pas une injonction de la nature, encore a
    /// l'injonction, ou deja facturee (sa demande).</summary>
    private static async Task<string> HorsDeLaRegleAsync(GesteEnCours geste, int n, string nature, string relance, CancellationToken ct)
    {
        var injonction = await RelancesRsurv.Scalaire(geste, """
            SELECT COUNT(*) FROM rcs.Relance AS r JOIN rcs.Diligence AS g ON g.Id = r.IdDiligence AND g.NatureDiligence = @nature
            WHERE r.IdInstance = @i AND r.TypeRelance = @relance
            """, ct, new SqlParameter("@i", n), new SqlParameter("@nature", nature), new SqlParameter("@relance", relance)) is int k && k > 0;
        if (!injonction) return $"ce n'est pas une injonction de déposer ({nature}) : son ordonnance se facture dans « Modifier une instance ».";
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d
            WHERE {Facturee("d")} AND d.DMND_CODE_PROSS <> 'OPE'
              AND (d.DMND_ID_AFFRE = (SELECT i.INSTN_ID_AFFRE FROM v2.INSTANCE AS i WHERE i.INSTN_ID_INSTN = @i)
                   OR EXISTS (SELECT 1 FROM v2.DOSSIER_DEMANDE AS j WHERE j.DSSDM_ID_DMND = d.DMND_ID_DMND AND j.DSSDM_CODE_SEQUENCEUR = '2J'
                              AND j.DSSDM_VALEUR_SEQUENCEUR = @v))
            ORDER BY d.DMND_ID_DMND DESC
            """, ct, new SqlParameter("@v", n.ToString(CultureInfo.InvariantCulture)), new SqlParameter("@i", n)))
            if (await r.ReadAsync(ct))
                return $"son ordonnance est déjà facturée (demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}) : rien n'est facturé deux fois.";
        return "elle en est encore à l'injonction (ni retrait du rôle, ni astreinte rendus) : il n'y a pas d'ordonnance à facturer.";
    }
}
