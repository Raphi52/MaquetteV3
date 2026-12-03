using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Comptes annuels » (PROC_DCA) : « Valider le dépôt » des comptes annuels d'UN exercice, au guichet (etat Validee). Mode d'emploi :
/// EcrivainEcran.cs ; la liste : LecteurComptesAnnuels.cs ; le depot commun : DepotsRcsV2.cs. Plan « RIG v3 100 % fonctionnel », lot 16,
/// 27/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_DCA (fiche : proc_dca.md, Detail OPE). Chemins relatifs a ce
/// dossier ; RigMetier = D:\RigApplication\Source\Outils\DLL\RigMetier.
///   SAISIES : « Dossier RCS › Numéro de gestion » (etape etpRcs : la DCA porte sur un dossier RCS, MetierBase DossierRCS,
///   PROC_DCA.cs:136-139) ; « Exercices › Date de clôture » (la grille des exercices : un exercice non depose de cette date, sinon la
///   ligne vide ajoutee en fin de grille, PROC_DCA.cs:837, qui devient un exercice neuf) ; « Exercices › Bilan confidentiel » et
///   « Résultat confidentiel » (cases de la grille, ExerciceDca.cs:50-55) ; « Exercices › Date d'arrivée » (ultDateArrivee de
///   OPE_ACTES, dans l'etape des exercices, MetierObligatoire, OPE_ACTES.Designer.cs:104). La date de depot est toujours celle du jour
///   (FT 14088, ultDateDepot = DateTime.Today, OPE_ACTES.cs:68-69).
///   CONTROLES, avant toute ecriture (un refus n'ecrit rien) :
///     0. « Valider le dépôt » n'ecrit qu'un depot accepte : l'etape « Réclamation ou refus » remplie (etpReclamRefus, visible en
///        reclamation seulement, proc_dca.md:250) ou l'etape « Pièces jointes » remplie (pieces du DCADEMAT, proc_dca.md:432) refuse,
///        ces deux suites n'etant pas reprises (plus bas) ; toute autre saisie remplie hors des cinq SAISIES lues refuse aussi
///        (SaisiesLues : jamais un depot valide qui ignore ce que l'agent a saisi) ;
///     1. le numero, la date de cloture et la date d'arrivee sont obligatoires (sans exercice coche : « Vous devez cocher la case « DCA »
///        ou « DCACO »... », ETP_EXERCICES.cs:274-277 ; la V3 n'a pas de case, la date de cloture la remplace) ; une date d'arrivee apres
///        le jour du geste refuse, au mot pres (OPE_ACTES.cs:153-157) ;
///     2. le dossier RCS existe (etpRcs) ; son type RCS a une serie de depot de comptes (ActionRcs.AddDepotRcs, RigMetier
///        ActionRcs\ActionRcs.cs:194-218 : B1..D2 → RDC / B, A1 A2 → RD5 / K, AC → RD6 / G (INPI), I1 I2 → RD7 / J (INPI)) ;
///     3. un exercice DEJA depose a la meme date de cloture refuse le depot, sauf si le dernier DCA de cette date etait confidentiel et
///        que le nouveau ne l'est pas, ou avait le resultat confidentiel et que le nouveau n'a ni bilan ni resultat confidentiel
///        (ETP_EXERCICES.cs:161-180), message au mot pres ;
///     4. un exercice sous injonction de deposer (relance IDCA de sa diligence, Exercice.Injonction, RigMetier Depot\Exercice.cs:268-274) :
///        RIG v2 y traite le retrait du role ou le depot hors delai et sa facture judiciaire (ETP_EXERCICES.cs:548-560, 578-586), que la V3
///        ne reprend pas : refuse, deposer dans RIG v2 ;
///     5. la facturation (FacturationV2.PreparerAsync) : le client saisi existe, est actif et a une adresse, sinon un client est
///        propose (dernier DCA facture, siege avec adresse) ; les articles saisis sont lisibles ; l'encaissement a son mode et un montant
///        non nul du signe du mode ;
///     6. les editions et l'annonce BODACC (EditionsRcsV2.cs, BodaccV2.cs) : le parametre d'edition de chaque edition retenue existe,
///        l'evenement DCA a son type BODACC de personne morale ; sinon refus nomme, rien d'ecrit ;
///     7. numerotation (RA1, puis la serie du depot, puis la facture) : un numero refuse, rien d'ecrit.
///   AVERTISSEMENTS (non bloquants dans RIG v2), au mot pres dans le message de reussite : un autre exercice non depose a +/- 2 mois
///   (ETP_EXERCICES.cs:187-195) ; une date d'arrivee de plus de trois mois (OPE_ACTES.cs:159-163).
///   CE QUI S'ECRIT (validation, ETP_EXERCICES.cs:365-399 et 517-615 ; DossierRCS.AddDCA, RigMetier _Dossier\DossierRCS.cs:205-258) :
///     - l'exercice : neuf (numero d'ordre 1, type « 1 » pour le premier exercice du dossier sinon « 2 » -- regle 01EREXE, compte des
///       exercices en base avant le geste --, etat DCA « 00 », etat info « 1 »), ou celui de la grille ; dans les deux cas dates limites
///       d'AGO (cloture + delai de tenue) et de depot (+ 2 mois) au dernier jour du mois, depose, plus de demande de reclamation. Delai de
///       tenue (InscritPM.GetDelaiTenueAgo, InscritPM.cs:537-539) : 6 mois pour une personne physique ; pour une personne morale,
///       INSPM_DELAI_TENUE_AGO si sa forme juridique a R_FORMEJURID_DELAI_TENUE_AGO_VARIABLE, sinon 6 ;
///     - le depot (DepotsRcsV2.EcrireAsync) : action du registre « DCA » (etat 2, etat info 2), depot numerote lie a l'exercice, saisie
///       simplifiee, etat VAX « 0101 », dates de mise a jour du jour, confidentialite (ActionRcs.cs:220-245) ; il ANNULE le dernier DCA de
///       l'exercice, qui le REMPLACE (DossierRCS.cs:232-236) ; les pieces BILA (1), CONFI (2) si bilan confidentiel, CONFI (2) et RESUL (3)
///       si resultat confidentiel -- deux CONFI quand les deux sont coches, comme RIG v2 (DossierRCS.cs:243-251) ; l'evenement RCS DCA ;
///       la demande DCA validee ;
///     - la diligence de l'exercice, s'il en a une, close regularisee : date de regularisation, etat « 9 » (ETP_EXERCICES.cs:563-567) ;
///     - LA FACTURE DU DEPOT (etpFactuGestcom et le tableau de facturation : FacturationV2.cs, lot 3 du plan-0b5d53ce, 03/12/2026) : les
///       articles du DCA (ArticlesAsync : PROC_DCA._ArticlesDepotDeComptes, PROC_DCA.cs:1393-1470) et les relances facturees de
///       l'exercice (RelancesAFacturerAsync : ETP_EXERCICES.cs:526-544, marquees facturees :481-515), tarifes a la date d'arrivee ;
///       « Ajout frais refus » coche, les refus non factures du dossier suivis de l'article de depot 26-50 ou 26-51 (PROC_DCA.cs:
///       1920-1936) ; ces refus portent le numero de la facture, case cochee ou non (ETP_EXERCICES.cs:684-697) ; le client (saisi,
///       celui du dernier DCA facture, sinon le siege), le client d'expedition, l'encaissement, la facture ; ses controles refusent AVANT
///       toute ecriture (controle 5, erreurs du champ de l'etape « Facturation »).
///     - LES EDITIONS du depot (EditionsRcsV2.cs, lot 4 du plan-0b5d53ce, 03/12/2026 ; PROC_DCA._DoGenererLesEditions, PROC_DCA.cs:1050-1165 :
///       Editions) dans la file des editions que le service d'edition de RIG v2 relit : lettre d'envoi, facture, certificat de depot, lettre
///       d'avertissement d'une cloture hors date statutaire, bordereaux de numerisation et du mandataire (reglage DCA_IMP_BNUM), KBis ; au
///       client d'expedition (la facture au client facture), dans la file differee du reglage DCA_EDITION ; chacune se decoche (« Éditions ›
///       Sans ... », le tableau des editions de RIG v2) ;
///     - la LETTRE D'AVERTISSEMENT d'une cloture hors date statutaire (Exercice.ErreurDateCloture) : son edition, et la diligence ADCA de
///       l'action avec sa relance du jour (DossierRCS.cs:298-303) ;
///     - L'ANNONCE BODACC d'une personne morale (BodaccV2.cs ; ActionRcs.AddBodaccDCA, ActionRcs.cs:257-333, appele par DossierRCS.cs:268-272) :
///       BODACC et BODACC_RCS_XML, a envoyer (en attente du SIREN sans SIREN), liee a l'action, pour le flux BODACC de RIG v2.
///   NON REPRIS (nommes ; le message le dit) : le depot consolide (DCACO) et la presentation simplifiee (pas de
///   case dans la saisie V3) ; le DCA dematerialise (DCADEMAT : il arrive avec son flux INPI ou CREFO) ; la reclamation et le refus
///   (RECLAMATION_REFUS_A_FACTURER : l'etape remplie refuse, controle 0) ; le pre-remplissage de la date d'arrivee
///   (Arrivee.GetDateArriveeForProcessusRCS, RigMetier Demande\Arrivee.cs:77-94 : la date saisie a l'ARRIVEE, sinon celle du dernier DCA
///   valide par l'agent dans la journee, lue dans LIGNE_RAPP_GENE, que la V3 n'ecrit pas) -- l'agent la saisit ; la grille des
///   exercices non deposes proposee, l'exercice coche d'office et la confidentialite reprise du dernier depot (PROC_DCA.cs:837-859 :
///   la saisie V3 n'a pas de grille, l'agent saisit la date de cloture et coche les confidentialites) ; la recherche du dossier par
///   SIREN (MetierTypeNumeros « Gestion=*;Siren=LAST », PROC_DCA.cs:601 : la saisie V3 n'a que le numero de gestion) ; le redepot d'un exercice deja depose depuis la grille des deposes ; l'avertissement « Affaire non
///   regularisee pour l'exercice » (PROC_DCA.cs:1975-1981), qui suppose l'injonction refusee au controle 4.
/// Traces : famille « dossier » -- le depot (« a cree ») et l'exercice (« a cree » ou « a modifie »).
/// </summary>
// fix-ok: mesure le 27/11/2026 (banc-r4-rouge.log, PROC_DCA.gestes blocs 6 a 9) -- la date d'arrivee etait celle du jour, sans
// source (RIG v2 la fait saisir), et les etapes « Réclamation ou refus » et « Pièces jointes », saisissables a l'ecran, n'etaient pas
// lues : un motif de refus donnait un depot valide. Une seule cause, des saisies non lues : les controles 0 et 1 les lisent.
// fix-ok: extension, pas un correctif (lot 3, plan-0b5d53ce, 03/12/2026) -- le depot etait valide sans facture (NON REPRIS mesure dans le
// message du bloc 11 de PROC_DCA.gestes) ; la facture s'ajoute par FacturationV2.cs (controle 5, puis ecriture apres le depot).
// fix-ok: extension, pas un correctif (lot 4, plan-0b5d53ce, 03/12/2026) -- le depot ne posait ni editions ni annonce BODACC (NON REPRIS,
// mesure rouge au banc : PROC_DCA.gestes blocs 11 a 23, 21 echecs avant ce lot) ; EditionsRcsV2.cs et BodaccV2.cs les ecrivent (controle 6).
internal sealed class EcrivainComptesAnnuels : IEcrivainEcran
{
    internal const string NomEcran = "Comptes annuels";

    /// <summary>Le code processus de la demande et de l'action du depot (DMND_CODE_PROSS, ActionRcs).</summary>
    internal const string CodeProcessus = "DCA";

    /// <summary>Les etapes et champs du descripteur PROC_DCA (FonctionsRetrouvees.cs), au mot pres.</summary>
    internal const string EtapeDossier = "Dossier RCS", EtapeExercices = "Exercices", EtapePieces = "Pièces jointes",
                          EtapeReclamation = "Réclamation ou refus";

    internal const string ChampNumero = "Numéro de gestion", ChampCloture = "Date de clôture", ChampBilanConfidentiel = "Bilan confidentiel",
                          ChampResultatConfidentiel = "Résultat confidentiel", ChampArrivee = "Date d'arrivée";

    /// <summary>Les cases de l'etape « Éditions » (EditionsRcsV2.Etape) : l'agent decoche une edition du tableau des editions de RIG v2.</summary>
    internal const string SansLettreEnvoi = "Sans lettre d'envoi", SansFacture = "Sans facture", SansCertificat = "Sans certificat de dépôt",
                          SansAvertissement = "Sans lettre d'avertissement", SansBordereau = "Sans bordereau de numérisation", SansKbis = "Sans Kbis";

    internal static readonly string[] CasesEditions = [SansLettreEnvoi, SansFacture, SansCertificat, SansAvertissement, SansBordereau, SansKbis];

    /// <summary>Les refus d'une etape remplie que « Valider le dépôt » n'ecrit pas (controle 0).</summary>
    internal const string ReclamationNonReprise = "« Réclamation ou refus » est rempli : la réclamation et le refus d'un dépôt de comptes ne sont " +
                                                  "pas repris par la V3, à faire dans RIG v2 ; « Valider le dépôt » n'enregistre qu'un dépôt accepté.",
                          PiecesNonReprises = "« Pièces jointes » est rempli : les pièces jointes ne servent qu'au dépôt dématérialisé (INPI, CREFO), " +
                                              "que la V3 ne reprend pas ; au guichet, les pièces déposées suivent les cases de confidentialité.";

    /// <summary>Un champ au moins de l'etape <paramref name="etape"/> est-il saisi ?</summary>
    private static bool Remplie(GesteEnCours geste, string etape) => geste.Demande.Valeurs.Any(v =>
        v.Key.StartsWith(GesteEcran.Cle(etape, ""), StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(v.Value));

    /// <summary>Les seules saisies que « Valider le dépôt » lit (controles 1 a 5). Toute autre saisie remplie refuse le geste (controle 0) :
    /// un champ de l'ecran que l'ecrivain ignorerait donnerait un depot valide qui ne dit pas ce que l'agent a saisi (le « SIREN », la
    /// « Dénomination » et l'« Exercice » de l'ecran, mesure le 27/11/2026 : PROC_DCA.gestes bloc 10, rouge avant ce controle).</summary>
    private static readonly HashSet<string> SaisiesLues =
    [
        GesteEcran.Cle(EtapeDossier, ChampNumero), GesteEcran.Cle(EtapeExercices, ChampCloture),
        GesteEcran.Cle(EtapeExercices, ChampBilanConfidentiel), GesteEcran.Cle(EtapeExercices, ChampResultatConfidentiel),
        GesteEcran.Cle(EtapeExercices, ChampArrivee), .. FacturationV2.Saisies, .. EditionsRcsV2.Saisies(CasesEditions),
    ];

    internal static string SaisieNonLue(string cle) =>
        $"« {cle} » n'est pas lu par « Valider le dépôt » de la V3 : le dépôt l'ignorerait, rien n'est enregistré.";

    public string Procedure => "PROC_DCA";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    /// <summary>Le refus de la meme date de cloture (ETP_EXERCICES.cs:176-177), au mot pres (sans le retour a la ligne final).</summary>
    internal static string MemeCloture(DateTime cloture) =>
        $"Il existe un exercice déposé à la même date de clôture que l'exercice non déposé clos le {cloture:dd/MM/yyyy}.";

    private sealed record ExerciceLu(int Id, DateTime Cloture, bool Depose, int? IdDiligence);

    private static bool Coche(string valeur) => valeur is "true" or "1" or "oui" or "Oui";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        // 0. Les etapes d'une reclamation, d'un refus ou d'un depot dematerialise : pas un depot accepte.
        if (Remplie(geste, EtapeReclamation)) return IssueGeste.Refuser(ReclamationNonReprise);
        if (Remplie(geste, EtapePieces)) return IssueGeste.Refuser(PiecesNonReprises);
        if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLues.Contains(v.Key)) is { Key: { } nonLue })
            return IssueGeste.Refuser(SaisieNonLue(nonLue));
        // 1. Les saisies obligatoires.
        if (S(EtapeDossier, ChampNumero).Length == 0) return IssueGeste.Refuser(Obligatoire($"{EtapeDossier} › {ChampNumero}"));
        if (S(EtapeExercices, ChampCloture).Length == 0) return IssueGeste.Refuser(Obligatoire($"{EtapeExercices} › {ChampCloture}"));
        if (Date(S(EtapeExercices, ChampCloture)) is not { } cloture)
            return IssueGeste.Refuser($"« {EtapeExercices} › {ChampCloture} » : date illisible ({S(EtapeExercices, ChampCloture)}).");
        if (S(EtapeExercices, ChampArrivee).Length == 0) return IssueGeste.Refuser(Obligatoire($"{EtapeExercices} › {ChampArrivee}"));
        if (Date(S(EtapeExercices, ChampArrivee)) is not { } arrivee)
            return IssueGeste.Refuser($"« {EtapeExercices} › {ChampArrivee} » : date illisible ({S(EtapeExercices, ChampArrivee)}).");
        if (arrivee.Date > geste.Maintenant.Date) return IssueGeste.Refuser("La date d'arrivée doit être antérieure ou égale à la date du jour.");
        var bilanConfidentiel = Coche(S(EtapeExercices, ChampBilanConfidentiel));
        var resultatConfidentiel = Coche(S(EtapeExercices, ChampResultatConfidentiel));

        // 2. Le dossier RCS et sa serie de depot de comptes.
        var numero = S(EtapeDossier, ChampNumero).Replace(" ", "", StringComparison.Ordinal);
        if (await DepotsRcsV2.TrouverAsync(geste, numero, ct) is not { EstDossier: true } dossier)
            return IssueGeste.Refuser($"Aucun dossier RCS ne porte le numéro « {numero} » dans la base du greffe.");
        // fix-ok: relu avant compilation -- « is not var (a, b, c) » ne refuse jamais (le motif var accepte tout, null compris) : le
        // type RCS sans serie aurait plante plus loin ; « is not { } » refuse bien le null de Numerotation.
        if (Numerotation(dossier.TypeRcs) is not { } numerotation)
            return IssueGeste.Refuser($"Le type RCS « {dossier.TypeRcs} » du dossier {dossier.Numero} n'a pas de numérotation de dépôt des comptes annuels dans RIG v2.");
        var (serie, categorie, inpi) = numerotation;

        // Les exercices du dossier, verrouilles pour le geste.
        var exercices = new List<ExerciceLu>();
        await using (var r = await geste.LireAsync("""
            SELECT e.EXRCC_ID_EXRCC, e.EXRCC_DATE_CLOTURE, CONVERT(bit, ISNULL(e.EXRCC_DEPOSE, 0)) AS Depose, e.EXRCC_ID_DLGRC
            FROM v2.EXERCICE AS e WITH (UPDLOCK) WHERE e.EXRCC_ID_DSRCS = @d ORDER BY e.EXRCC_ID_EXRCC
            """, ct, new SqlParameter("@d", dossier.Id)))
            while (await r.ReadAsync(ct))
                exercices.Add(new ExerciceLu(r.GetInt32(0), r.GetDateTime(1).Date, r["Depose"] is true, r["EXRCC_ID_DLGRC"] is DBNull ? null : Convert.ToInt32(r["EXRCC_ID_DLGRC"], CultureInfo.InvariantCulture)));
        var cible = exercices.FirstOrDefault(e => !e.Depose && e.Cloture == cloture.Date);

        // 3. Un exercice deja depose a la meme date (ETP_EXERCICES.cs:161-180).
        var deposes = exercices.Where(e => e.Depose && e.Cloture == cloture.Date).Select(e => e.Id).ToArray();
        if (deposes.Length > 0 && await DernierDcaAsync(geste, deposes, ct) is { } dernier
            && !((dernier.Confidentiel && !bilanConfidentiel) || (dernier.ResultatConfidentiel && !bilanConfidentiel && !resultatConfidentiel)))
            return IssueGeste.Refuser(MemeCloture(cloture));

        // 4. L'injonction de deposer.
        if (cible?.IdDiligence is { } diligence && await ExisteAsync(geste,
                "SELECT 1 FROM v2.RELANCE_RCS WHERE RLCRC_ID_DLGRC = @d AND RLCRC_TYPE_RELANCE = 'IDCA'", diligence, ct))
            return IssueGeste.Refuser($"L'exercice clos le {cloture:dd/MM/yyyy} est sous injonction de déposer : RIG v2 traite au dépôt le retrait du rôle " +
                                      "ou le dépôt hors délai et sa facture, que la V3 ne reprend pas ; déposer dans RIG v2.");

        // 5. La facturation (etpFactuGestcom, DoVerifier ; PROC_DCA.DoGenererLesArticles, PROC_DCA.cs:1968-1980, la date de reference des
        //    tarifs etant la date d'arrivee, :1972) : les articles du DCA et les relances facturees de l'exercice, le client, le client
        //    d'expedition, l'encaissement, TARIFES et controles par FacturationV2.cs -- avant toute ecriture.
        var articles = await ArticlesAsync(geste, dossier, cloture, bilanConfidentiel || resultatConfidentiel, arrivee.Date, inpiDemande: false, ct);
        var relances = cible?.IdDiligence is { } diligenceRelancee ? await RelancesAFacturerAsync(geste, diligenceRelancee, ct) : [];
        articles.AddRange(relances.Select(r => new FacturationV2.ArticleDemande($"21-RCSDCA{r.Ordre}", 1, $"le {r.Date:dd/MM/yyyy}")));
        // « Ajout frais refus » coché : RIG v2 joint aux frais des refus un article de dépôt par exercice, 26-51 si le bilan ou le resultat
        // est confidentiel, sinon 26-50 (PROC_DCA.cs:1927-1936 ; son 26-51-1 de la presentation simplifiee n'a pas lieu : elle n'est pas
        // reprise, voir NON REPRIS).
        var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, dossier, CodeProcessus, articles, arrivee.Date, inpi: false, ct,
            avecFraisRefus: [new FacturationV2.ArticleDemande(bilanConfidentiel || resultatConfidentiel ? "26-51" : "26-50", 1)]);
        if (facturation is null) return refusFacturation!;

        // 6. Les editions et l'annonce BODACC (lot 4 du plan-0b5d53ce : EditionsRcsV2.cs, BodaccV2.cs), lues avant toute ecriture : la lettre
        //    d'avertissement d'une cloture hors date statutaire, les parametres des editions retenues, l'annonce d'une personne morale.
        var avertissement = await LettreAvertissementAsync(geste, dossier, cible, exercices.Count == 0, cloture, ct);
        var reglageEdition = await FacturationV2.ReglageAsync(geste, "DCA_EDITION", ct);
        var reglageBordereau = await FacturationV2.ReglageAsync(geste, "DCA_IMP_BNUM", ct);
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste,
            EditionsRcsV2.Retenues(geste, Editions(0, cloture, avertissement, reglageBordereau, null, null)), ct);
        if (parametres is null) return refusEdition!;
        BodaccV2.Annonce? annonce = null;
        if (!dossier.PersonnePhysique)
        {
            var (lue, refusBodacc) = await BodaccV2.PreparerAsync(geste, dossier, "DCA", ct);
            if (lue is null) return IssueGeste.Refuser(refusBodacc!);
            annonce = lue;
        }

        // L'avertissement +/- 2 mois (ETP_EXERCICES.cs:187-195), au mot pres.
        var voisin = exercices.FirstOrDefault(e => !e.Depose && e != cible
            && ((e.Cloture < cloture && e.Cloture.AddDays(60) > cloture) || (e.Cloture > cloture && e.Cloture.AddDays(-60) < cloture)));

        // L'exercice : dates limites (DossierRCS.cs:212-216, ETP_EXERCICES.cs:390-393).
        var delai = await DelaiTenueAgoAsync(geste, dossier, ct);
        var limiteAgo = DernierJour(cloture.AddMonths(delai));
        var limiteDepot = DernierJour(cloture.AddMonths(delai + 2));
        int idExercice;
        if (cible is null)
            idExercice = await geste.InsererAsync("v2.EXERCICE", "EXRCC_ID_EXRCC", new Dictionary<string, object?>
            {
                ["EXRCC_ID_DSRCS"] = dossier.Id, ["EXRCC_NUM_ORDRE"] = (short)1, ["EXRCC_TYPE_EXERCICE"] = exercices.Count == 0 ? "1" : "2",
                ["EXRCC_DATE_CLOTURE"] = cloture, ["EXRCC_DATE_LIMITE_AGO"] = limiteAgo, ["EXRCC_LIMITE_DEPOT"] = limiteDepot,
                ["EXRCC_DEPOSE"] = true, ["EXRCC_ETAT_DCA"] = "00", ["EXRCC_ETAT_INFO"] = "1",
            }, ct);
        else
        {
            idExercice = cible.Id;
            await geste.EcrireAsync("""
                UPDATE v2.EXERCICE SET EXRCC_DATE_LIMITE_AGO = @ago, EXRCC_LIMITE_DEPOT = @depot, EXRCC_DEPOSE = 1, EXRCC_ID_DMND_RECLA = NULL
                WHERE EXRCC_ID_EXRCC = @id
                """, ct, new SqlParameter("@ago", limiteAgo), new SqlParameter("@depot", limiteDepot), new SqlParameter("@id", cible.Id));
        }

        // Le dernier DCA de l'exercice, que le nouveau annule (DossierRCS.cs:224-236).
        var precedent = cible is null ? null : await DernierDcaAsync(geste, [cible.Id], ct);
        var jour = geste.Maintenant.Date;
        var enPlus = new Dictionary<string, object?>
        {
            ["DPTRC_ID_EXRCC"] = idExercice, ["DPTRC_DATE_MAJ_INTERG"] = jour, ["DPTRC_DATE_MAJ_INFOG"] = jour,
            ["DPTRC_DATE_MODIF_FLAG_TRANS"] = geste.Maintenant, ["DPTRC_DIFFUSABILITE_CONFIDENTIELLE"] = bilanConfidentiel,
            ["DPTRC_RESULTAT_CONFIDENTIEL"] = resultatConfidentiel,
        };
        if (precedent is not null) enPlus["DPTRC_NUM_DEPOT_ANNULE"] = precedent.Numero;
        var pieces = new List<DepotsRcsV2.PieceDeposee> { new("BILA", 1, true) };
        if (bilanConfidentiel) pieces.Add(new("CONFI", 2, true));
        if (resultatConfidentiel) { pieces.Add(new("CONFI", 2, true)); pieces.Add(new("RESUL", 3, false)); }

        var (depot, refus) = await DepotsRcsV2.EcrireAsync(geste, new DepotsRcsV2.DepotSaisi(CodeProcessus, dossier, arrivee.Date, jour, categorie, serie, inpi,
            Gratuit: false, SaisieSimplifiee: true, EtatVax: "0101", "DCA", DateEffet: null, TexteEvenement: null, "BILA", DateActe: null,
            DescriptionActe: null) { DepotEnPlus = enPlus, Pieces = pieces }, ct);
        if (depot is null) return IssueGeste.Refuser(refus!);
        if (precedent is not null)
            await geste.EcrireAsync("UPDATE v2.DEPOT_RCS SET DPTRC_NUM_DEPOT_REMPLACE = @n WHERE DPTRC_ID_DPTRC = @id", ct,
                new SqlParameter("@n", depot.NumeroDepot), new SqlParameter("@id", precedent.Id));
        // La diligence close regularisee (ETP_EXERCICES.cs:563-567).
        if (cible?.IdDiligence is { } aRegulariser)
            await geste.EcrireAsync("UPDATE v2.DILIGENCE_RCS SET DLGRC_DATE_REGULARISATION = @m, DLGRC_ETAT_DILIGENCE = '9' WHERE DLGRC_ID_DLGRC = @id", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", aRegulariser));

        // La facture du depot, preparee au controle 5 : ses articles, la facture, l'encaissement (FacturationV2.EcrireAsync).
        string numeroDemande;
        int idAffaire, idAction;
        await using (var r = await geste.LireAsync("SELECT DMND_NUM_DEMANDE, DMND_ID_AFFRE, DMND_ID_ACTRC FROM v2.DEMANDE WHERE DMND_ID_DMND = @id", ct,
                         new SqlParameter("@id", depot.IdDemande)))
        {
            await r.ReadAsync(ct);
            numeroDemande = r.GetString(0).Trim();
            idAffaire = r.GetInt32(1);
            idAction = r.GetInt32(2);
        }
        var (facture, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
            new FacturationV2.DemandeAFacturer(depot.IdDemande, numeroDemande, idAffaire), ct);
        if (facture is null) return IssueGeste.Refuser(refusFacture!);
        // ETP_EXERCICES.cs:481-515 (ft 17596) : la demande facturee, les relances facturees sont marquees.
        foreach (var r in relances)
            await geste.EcrireAsync("UPDATE v2.RELANCE_RCS SET RLCRC_FACTURE = 1 WHERE RLCRC_ID_RLCRC = @id", ct, new SqlParameter("@id", r.Id));

        // Les editions (PROC_DCA._DoGenererLesEditions, PROC_DCA.cs:1050-1165) : la facture au client facture, le reste au client d'expedition
        // (le client facture s'il n'y en a pas, OPE_FACTU_CLIEXPE.cs:338), dans la file que le reglage DCA_EDITION donne a ce client.
        var clientFacture = await EditionsRcsV2.DestinataireAsync(geste, facture.Facture.Client, null, ct);
        var expedition = facturation.Expedition?.Id is { } idExpedition && idExpedition != facture.Facture.Client
            ? await EditionsRcsV2.DestinataireAsync(geste, idExpedition, null, ct) : clientFacture;
        var editions = await EditionsRcsV2.EcrireAsync(geste, dossier,
            [.. EditionsRcsV2.Retenues(geste, Editions(depot.IdDemande, cloture, avertissement, reglageBordereau, clientFacture, expedition))],
            parametres, EditionsRcsV2.FileDifferee(reglageEdition, expedition), ct);
        // L'annonce BODACC d'une personne morale (DossierRCS.cs:268-272) et la diligence de la lettre d'avertissement (:298-303).
        int? idAnnonce = annonce is null ? null
            : await BodaccV2.EcrireAsync(geste, annonce, idAction, cloture, BodaccV2.DescriptifDca(bilanConfidentiel, resultatConfidentiel), ct);
        int? idAvertissement = avertissement ? await DiligenceAvertissementAsync(geste, idAction, ct) : null;

        var objetExercice = $"l'exercice clos le {cloture:dd/MM/yyyy} du dossier {FormeLigne.NumeroGestion(dossier.Numero)}";
        var message = $"Dépôt des comptes annuels {depot.NumeroDepot} enregistré dans la base du greffe pour {dossier.Designation} " +
                      $"({FormeLigne.NumeroGestion(dossier.Numero)}), exercice clos le {cloture:dd/MM/yyyy}, arrivée {depot.NumeroArrivee} ; " +
                      $"{facture.Message()} ; {EditionsRcsV2.Message(editions)}" + (annonce is null ? "." : $" ; {BodaccV2.Message(annonce)}.");
        if (voisin is not null) message += $" Attention : Il existe un exercice non déposé à +/- 2 mois ({voisin.Cloture:dd/MM/yyyy})";
        if (arrivee.Date < geste.Maintenant.Date.AddMonths(-3)) message += " Attention : Veuillez contrôler la date d'arrivée qui semble erronée.";
        return IssueGeste.Ecrit(message, [depot.IdDemande.ToString(CultureInfo.InvariantCulture)],
        [
            DepotsRcsV2.Trace("dépôt des comptes annuels", depot, dossier, "DCA"),
            new TraceGeste("dossier", objetExercice, idExercice.ToString(CultureInfo.InvariantCulture), cible is null ? "a cree" : "a modifie",
                cible is null ? null : new Dictionary<string, string> { ["Déposé"] = "non" },
                new Dictionary<string, string>
                {
                    ["Déposé"] = "oui", ["Limite d'AGO"] = limiteAgo.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                    ["Limite de dépôt"] = limiteDepot.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                }),
            .. facture.Traces(idClientCree),
            .. EditionsRcsV2.Traces(editions),
            .. Traces(dossier, annonce, idAnnonce, idAvertissement),
        ]);
    }

    /// <summary>
    /// Les editions d'un DCA valide au guichet (PROC_DCA._DoGenererLesEditions, PROC_DCA.cs:1050-1165), dans l'ordre ou RIG v2 les genere :
    /// la lettre d'envoi LOT2_ENVOI_FORMA_RCS (differee, au client d'expedition, :1050-1066) ; la facture DCA_FACTURE_DCA (differee, au client
    /// facture, :1069-1083) ; le certificat LOT2_CDCA_CERTIF_DEP de l'exercice (differe, source « date de cloture », au destinataire de la
    /// lettre d'envoi, :1085-1101) ; la lettre d'avertissement LOT1_AMCLOT2_1_IMP (differee, meme destinataire, :1119-1135) si la cloture est
    /// hors date statutaire -- la case de RIG v2, cochee d'office (:831), est ici « Sans lettre d'avertissement » ; si DCA_IMP_BNUM vaut 1, le
    /// bordereau de numerisation LOT1_CDCA_2_IMP (immediat, DEPOT-ACTE, :1140-1150) et le bordereau du mandataire BDX_MANDA_DCA (source « »,
    /// DEPOT-MAND, :1152-1155) ; le KBis LOT1_KBISXML_1_PDF (sans impression, :1159-1163). Chaque edition a sa case « Sans ... ».
    /// <paramref name="idDemande"/> 0 et destinataires nuls : la liste des parametres a controler avant toute ecriture.
    /// </summary>
    internal static IEnumerable<EditionsRcsV2.EditionPrevue> Editions(int idDemande, DateTime cloture, bool avertissement, string? bordereau,
        EditionsRcsV2.Destinataire? clientFacture, EditionsRcsV2.Destinataire? expedition)
    {
        const string Envoi = "envoi";
        var dateCloture = cloture.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        yield return new(SansLettreEnvoi, "LOT2_ENVOI_FORMA_RCS", idDemande, EditionsRcsV2.TypeEdition.Differe, null, expedition) { Partage = Envoi };
        yield return new(SansFacture, "DCA_FACTURE_DCA", idDemande, EditionsRcsV2.TypeEdition.Differe, null, clientFacture);
        yield return new(SansCertificat, "LOT2_CDCA_CERTIF_DEP", idDemande, EditionsRcsV2.TypeEdition.Differe, dateCloture, expedition) { Partage = Envoi };
        if (avertissement)
            yield return new(SansAvertissement, "LOT1_AMCLOT2_1_IMP", idDemande, EditionsRcsV2.TypeEdition.Differe, null, expedition) { Partage = Envoi };
        if (bordereau == "1")
        {
            yield return new(SansBordereau, "LOT1_CDCA_2_IMP", idDemande, EditionsRcsV2.TypeEdition.Immediat, dateCloture, null) { TypeDocument = "DEPOT-ACTE" };
            yield return new(SansBordereau, "BDX_MANDA_DCA", idDemande, EditionsRcsV2.TypeEdition.Immediat, " ", null) { TypeDocument = "DEPOT-MAND" };
        }
        yield return new(SansKbis, "LOT1_KBISXML_1_PDF", idDemande, EditionsRcsV2.TypeEdition.Aucune, null, null);
    }

    /// <summary>
    /// La lettre d'avertissement (ExerciceDca.LettreAvertissement, PROC_DCA\Classes\ExerciceDca.cs:56 : un exercice non depose a la date
    /// de cloture EN ERREUR) -- Exercice.ErreurDateCloture (RigMetier Depot\Exercice.cs:481-509, regle UTL_9VERICLOT) : un dossier B1 ou D1
    /// dont la forme juridique de l'inscrit PM a le depot des comptes obligatoire (R_FORMEJURID_DCA_OBLIGATOIRE = 1), un exercice qui n'est
    /// pas le premier (type 1) ni en derogation de cloture, clos un autre jour que la cloture statutaire (INSPM_CLOTURE_STATUTAIRE, « jjmm »),
    /// sauf deux fins de fevrier. L'exercice neuf prend le type que la V3 lui ecrit (1 pour le premier du dossier, sinon 2).
    /// </summary>
    private static async Task<bool> LettreAvertissementAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, ExerciceLu? cible, bool premier,
        DateTime cloture, CancellationToken ct)
    {
        if (dossier.TypeRcs is not ("B1" or "D1")) return false;
        if (!await DemandeClotureeV2.ColonneAsync(geste, "v2.FORME_JURIDIQUE_UTI", "R_FORMEJURID_DCA_OBLIGATOIRE", ct)
            || !await DemandeClotureeV2.ColonneAsync(geste, "v2.INSCRIT_PM", "INSPM_CLOTURE_STATUTAIRE", ct))
            return false;
        string statutaire;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(pm.INSPM_CLOTURE_STATUTAIRE, '') AS Statutaire, ISNULL(fj.R_FORMEJURID_DCA_OBLIGATOIRE, '') AS Obligatoire
            FROM v2.INSCRIT_PM AS pm LEFT JOIN v2.FORME_JURIDIQUE_UTI AS fj ON fj.R_FORMEJURID_VALEUR = pm.INSPM_FORME_JURIDIQUE_UTI
            WHERE pm.INSPM_ID_DSRCS = @d ORDER BY pm.INSPM_ID_INSPM
            """, ct, new SqlParameter("@d", dossier.Id)))
        {
            if (!await r.ReadAsync(ct) || r.GetString(1).Trim() != "1") return false;
            statutaire = r.GetString(0).Trim();
        }
        var type = premier ? "1" : "2";
        var derogation = false;
        if (cible is not null)
        {
            var avecDerogation = await DemandeClotureeV2.ColonneAsync(geste, "v2.EXERCICE", "EXRCC_DEROGATION_CLOTURE", ct);
            await using var r = await geste.LireAsync($"""
                SELECT ISNULL(EXRCC_TYPE_EXERCICE, ''), {(avecDerogation ? "CONVERT(bit, ISNULL(EXRCC_DEROGATION_CLOTURE, 0))" : "CONVERT(bit, 0)")}
                FROM v2.EXERCICE WHERE EXRCC_ID_EXRCC = @e
                """, ct, new SqlParameter("@e", cible.Id));
            if (await r.ReadAsync(ct)) { type = r.GetString(0).Trim(); derogation = r.GetBoolean(1); }
        }
        var jjmm = cloture.ToString("ddMM", CultureInfo.InvariantCulture);
        return type != "1" && !derogation && jjmm != statutaire
               && ((jjmm != "2802" && jjmm != "2902") || (statutaire != "2802" && statutaire != "2902"));
    }

    /// <summary>
    /// La diligence de la lettre d'avertissement (DossierRCS.AddDCA, RigMetier _Dossier\DossierRCS.cs:298-303), liee a l'ACTION et pas a
    /// l'exercice : origine G (greffe), nature ADCA, motif NP (non pertinent), en cours (1), premiere relance faite (2) -- ActionRcs.
    /// AddDiligenceRcs, ActionRcs.cs:384-399 ; sa relance : ordre 1, auteur 3 (greffe), intervenant 1 (inscrit RCS), lettre simple S, du
    /// jour (DiligenceRcs.AddRelanceRcs, Surveillances\DiligenceRcs.cs:33-37 ; RelanceRcs.cs:35-43). RIG_DEV (03/12/2026) : 1 749 diligences
    /// ADCA « GADCANP12 » et leur relance « 1 3 1 S » du jour. Rend la diligence.
    /// </summary>
    private static async Task<int> DiligenceAvertissementAsync(GesteEnCours geste, int idAction, CancellationToken ct)
    {
        var diligences = await EditionsV2.ColonnesAsync(geste, "v2.DILIGENCE_RCS", ct);
        var diligence = await geste.InsererAsync("v2.DILIGENCE_RCS", "DLGRC_ID_DLGRC", new Dictionary<string, object?>
        {
            ["DLGRC_ID_ACTRC"] = idAction, ["DLGRC_ORIGINE_INFO"] = "G", ["DLGRC_NATURE_DILIGENCE"] = "ADCA", ["DLGRC_MOTIF_DILIGENCE"] = "NP",
            ["DLGRC_ETAT_DILIGENCE"] = "1", ["DLGRC_ETAT_RELANCE"] = "2",
        }.Where(v => diligences.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        var relances = await EditionsV2.ColonnesAsync(geste, "v2.RELANCE_RCS", ct);
        await geste.InsererAsync("v2.RELANCE_RCS", "RLCRC_ID_RLCRC", new Dictionary<string, object?>
        {
            ["RLCRC_ID_DLGRC"] = diligence, ["RLCRC_NUM_ORDRE"] = (short)1, ["RLCRC_AUTEUR"] = "3", ["RLCRC_INTERVENANT"] = "1",
            ["RLCRC_TYPE_RELANCE"] = "S", ["RLCRC_DATE_RELANCE"] = geste.Maintenant.Date, ["RLCRC_FACTURE"] = false,
        }.Where(v => relances.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        return diligence;
    }

    /// <summary>Les lignes du journal de l'annonce BODACC et de la diligence de la lettre d'avertissement (famille « dossier »).</summary>
    private static IEnumerable<TraceGeste> Traces(DepotsRcsV2.EntiteRcs dossier, BodaccV2.Annonce? annonce, int? idAnnonce, int? idAvertissement)
    {
        var numero = FormeLigne.NumeroGestion(dossier.Numero);
        if (annonce is not null && idAnnonce is { } id)
            yield return new TraceGeste("dossier", $"l'annonce BODACC {annonce.Type} du dossier {numero}", id.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new Dictionary<string, string> { ["Type"] = annonce.Type, ["État"] = annonce.Etat });
        if (idAvertissement is { } diligence)
            yield return new TraceGeste("dossier", $"la diligence ADCA du dossier {numero}", diligence.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new Dictionary<string, string> { ["Nature"] = "ADCA", ["Relance"] = "lettre simple du jour" });
    }

    /// <summary>
    /// Les articles d'un DCA (PROC_DCA._ArticlesDepotDeComptes, PROC_DCA.cs:1393-1470 ; ExerciceDca.GetArticlesDepotsEtRelances,
    /// ExerciceDca.cs:232-253), avant correspondance tarifaire : le titre 21-DCA (commentaire « designation - date de cloture »), 21-51 si
    /// le bilan ou le resultat est confidentiel sinon 21-50 (hors types A1, A2, AC, I1, I2), le certificat 21-2, 21-67 (A1), 21-75 (AC),
    /// 21-81 (I1), la redaction de l'avis BODACC 21-141 (personne morale hors Papeete, sauf EIRL de type A), la taxe INPI 821 (hors
    /// Papeete, hors AC, I1, A1, A2, hors demande venue de l'INPI), la taxe BODACC de l'evenement DCA (personne morale :
    /// CODE_EVENEMENT_RCS.TypeBodaccPM1.CodeTarifBodacc.CodeArticle, TYPE_BODACC.cs:37-41, CODE_TARIF_BODACC.cs:43-58) et la lettre 801
    /// (demande venue de l'INPI : seulement si DCA_DEMAT_EDITER_COURRIER_VALIDATION vaut 1 ; le 902 du DCA dematerialise n'est pas repris).
    /// </summary>
    internal static async Task<List<FacturationV2.ArticleDemande>> ArticlesAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, DateTime cloture,
        bool confidentiel, DateTime arrivee, bool inpiDemande, CancellationToken ct)
    {
        var type = dossier.TypeRcs;
        var papeete = await FacturationV2.PapeeteAsync(geste, ct);
        var pm = !dossier.PersonnePhysique;
        var codes = new List<string> { "21-DCA" };
        if (type is not ("A1" or "A2" or "AC" or "I1" or "I2")) codes.Add(confidentiel ? "21-51" : "21-50");
        codes.Add("21-2");
        if (type == "A1") codes.Add("21-67");
        if (type == "AC") codes.Add("21-75");
        if (type == "I1") codes.Add("21-81");
        if (!(dossier.Eirl && type.StartsWith('A')) && !papeete && pm) codes.Add("21-141");
        if (!papeete && type is not ("AC" or "I1" or "A1" or "A2") && !inpiDemande) codes.Add("821");
        if (pm && await TaxeBodaccAsync(geste, "DCA", ct) is { } bodacc) codes.Add(bodacc);
        if (!inpiDemande || await FacturationV2.ReglageAsync(geste, "DCA_DEMAT_EDITER_COURRIER_VALIDATION", ct) == "1") codes.Add("801");
        return [.. codes.Select(c => new FacturationV2.ArticleDemande(c, 1, c == "21-DCA" ? $"{dossier.Designation} - {cloture:dd/MM/yyyy}" : null))];
    }

    /// <summary>L'article de la taxe BODACC d'un evenement RCS : son type BODACC de personne morale, le tarif en cours de ce type et, si son
    /// montant est positif, l'article du tarif (CODE_TARIF_BODACC.CodeArticle : 2 → 832, 3 → 833, 4 → 834, 5 → 830, 6 → 835).</summary>
    private static async Task<string?> TaxeBodaccAsync(GesteEnCours geste, string evenement, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "v2.CODE_EVENEMENT_RCS", "R_CODEEVENEM_BODACC_PM1", ct)
            || !await DemandeClotureeV2.ColonneAsync(geste, "v2.TYPE_BODACC", "R_TYPEBODACC_TARIF_EN_COURS", ct)
            || !await DemandeClotureeV2.TableAsync(geste, "v2.CODE_TARIF_BODACC", ct))
            return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) RTRIM(t.R_CODETARIFB_VALEUR), ISNULL(t.R_CODETARIFB_MONTANT, 0)
            FROM v2.CODE_EVENEMENT_RCS AS e JOIN v2.TYPE_BODACC AS b ON b.R_TYPEBODACC_VALEUR = e.R_CODEEVENEM_BODACC_PM1
            JOIN v2.CODE_TARIF_BODACC AS t ON t.R_CODETARIFB_VALEUR = b.R_TYPEBODACC_TARIF_EN_COURS
            WHERE e.R_CODEEVENEM_VALEUR = @e
            """, ct, new SqlParameter("@e", evenement));
        if (!await r.ReadAsync(ct) || r.GetDecimal(1) <= 0) return null;
        return r.GetString(0) switch { "2" => "832", "3" => "833", "4" => "834", "5" => "830", "6" => "835", _ => null };
    }

    private sealed record RelanceFacturee(int Id, int Ordre, DateTime Date);

    /// <summary>
    /// Les relances de l'exercice a facturer avec son depot (ExerciceDca.LoadExercicesDca, ExerciceDca.cs:174-186, et
    /// GetArticlesDepotsEtRelances, :269-305 ; ETP_EXERCICES.cs:526-544) : si le greffe facture les relances (SDCA_FACTURER_RELANCE = 1),
    /// la derniere relance d'ordre 1, 2 et 3 (hors injonction IDCA pour 2 et 3) de la diligence SDCA de l'exercice, non encore facturee
    /// (RLCRC_FACTURE a 0) : articles 21-RCSDCA1, 2, 3, « le <date de la relance> ».
    /// </summary>
    private static async Task<List<RelanceFacturee>> RelancesAFacturerAsync(GesteEnCours geste, int diligence, CancellationToken ct)
    {
        var relances = new List<RelanceFacturee>();
        if (await FacturationV2.ReglageAsync(geste, "SDCA_FACTURER_RELANCE", ct) != "1"
            || !await DemandeClotureeV2.ColonneAsync(geste, "v2.RELANCE_RCS", "RLCRC_FACTURE", ct))
            return relances;
        await using var r = await geste.LireAsync("""
            SELECT x.RLCRC_ID_RLCRC, x.RLCRC_NUM_ORDRE, x.RLCRC_DATE_RELANCE
            FROM (VALUES (1), (2), (3)) AS o (Ordre)
            CROSS APPLY (SELECT TOP (1) rr.RLCRC_ID_RLCRC, rr.RLCRC_NUM_ORDRE, rr.RLCRC_DATE_RELANCE, rr.RLCRC_FACTURE FROM v2.RELANCE_RCS AS rr
                         JOIN v2.DILIGENCE_RCS AS dl ON dl.DLGRC_ID_DLGRC = rr.RLCRC_ID_DLGRC AND dl.DLGRC_NATURE_DILIGENCE = 'SDCA'
                         WHERE rr.RLCRC_ID_DLGRC = @d AND rr.RLCRC_NUM_ORDRE = o.Ordre AND (o.Ordre = 1 OR ISNULL(rr.RLCRC_TYPE_RELANCE, '') <> 'IDCA')
                         ORDER BY rr.RLCRC_DATE_RELANCE DESC) AS x
            WHERE x.RLCRC_FACTURE = 0
            ORDER BY x.RLCRC_NUM_ORDRE
            """, ct, new SqlParameter("@d", diligence));
        while (await r.ReadAsync(ct))
            relances.Add(new RelanceFacturee(r.GetInt32(0), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), r.GetDateTime(2)));
        return relances;
    }

    /// <summary>La serie, la categorie et l'envoi INPI d'un depot de comptes (ActionRcs.cs:194-218) ; null pour un autre type RCS.</summary>
    internal static (string Serie, string Categorie, bool Inpi)? Numerotation(string typeRcs) => typeRcs switch
    {
        "B1" or "C1" or "D1" or "B2" or "C2" or "D2" => ("RDC", "B", false),
        "A1" or "A2" => ("RD5", "K", false),
        "AC" => ("RD6", "G", true),
        "I1" or "I2" => ("RD7", "J", true),
        _ => null,
    };

    private sealed record DepotLu(int Id, string Numero, bool Confidentiel, bool ResultatConfidentiel);

    /// <summary>Le dernier DCA des exercices <paramref name="ids"/> (Exercice.DernierDepotEvenement, Exercice.cs:429-438) : par date de
    /// depot puis identifiant decroissants.</summary>
    private static async Task<DepotLu?> DernierDcaAsync(GesteEnCours geste, int[] ids, CancellationToken ct)
    {
        var parametres = ids.Select((id, i) => new SqlParameter($"@e{i}", id)).ToArray();
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) p.DPTRC_ID_DPTRC, p.DPTRC_NUM_DEPOT,
                   CONVERT(bit, ISNULL(p.DPTRC_DIFFUSABILITE_CONFIDENTIELLE, 0)) AS Confidentiel,
                   CONVERT(bit, ISNULL(p.DPTRC_RESULTAT_CONFIDENTIEL, 0)) AS Resultat
            FROM v2.DEPOT_RCS AS p
            JOIN rec.ActionRegistre AS a ON a.IdDepot = p.DPTRC_ID_DPTRC
            JOIN v2.EVENEMENT_RCS AS ev ON ev.EVNRC_ID_ACTRC = a.Id AND ev.EVNRC_CODE_EVENEMENT_RCS = 'DCA'
            WHERE p.DPTRC_ID_EXRCC IN ({string.Join(", ", parametres.Select(p => p.ParameterName))})
            ORDER BY p.DPTRC_DATE DESC, p.DPTRC_ID_DPTRC DESC
            """, ct, parametres);
        return await r.ReadAsync(ct)
            ? new DepotLu(r.GetInt32(0), FormeLigne.Texte(r, "DPTRC_NUM_DEPOT"), r["Confidentiel"] is true, r["Resultat"] is true)
            : null;
    }

    /// <summary>Le delai de tenue de l'AGO en mois (InscritPM.GetDelaiTenueAgo, InscritPM.cs:537-539 ; 6 pour une personne physique,
    /// AddDCA, DossierRCS.cs:206).</summary>
    private static async Task<int> DelaiTenueAgoAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, CancellationToken ct)
    {
        if (dossier.PersonnePhysique) return 6;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) pm.INSPM_DELAI_TENUE_AGO, CONVERT(bit, ISNULL(fj.R_FORMEJURID_DELAI_TENUE_AGO_VARIABLE, 0)) AS Variable
            FROM v2.INSCRIT_PM AS pm LEFT JOIN v2.FORME_JURIDIQUE_UTI AS fj ON fj.R_FORMEJURID_VALEUR = pm.INSPM_FORME_JURIDIQUE_UTI
            WHERE pm.INSPM_ID_DSRCS = @d ORDER BY pm.INSPM_ID_INSPM
            """, ct, new SqlParameter("@d", dossier.Id));
        return await r.ReadAsync(ct) && r["Variable"] is true && r["INSPM_DELAI_TENUE_AGO"] is not DBNull
            ? Convert.ToInt32(r["INSPM_DELAI_TENUE_AGO"], CultureInfo.InvariantCulture)
            : 6;
    }

    private static async Task<bool> ExisteAsync(GesteEnCours geste, string sql, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@d", id));
        return await r.ReadAsync(ct);
    }

    /// <summary>GetLastDayOfMonth de RIG v2 : le dernier jour du mois de <paramref name="d"/>.</summary>
    private static DateTime DernierJour(DateTime d) => new DateTime(d.Year, d.Month, 1).AddMonths(1).AddDays(-1);
}
