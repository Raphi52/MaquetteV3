using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurMesuresProvisoires;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Mesure provisoire » (PROC_MESIN) : ENREGISTRER une mesure modifiee, ses evenements et sa facture. Mode d'emploi : EcrivainEcran.cs ;
/// la liste et la fiche : LecteurMesuresProvisoires.cs. Plan « RIG v3 100 % fonctionnel », lot 5, 26/11/2026 ; les evenements des dates,
/// la demande MESIN et la facture : lot 16 du plan-0b5d53ce, 04/12/2026.
///
/// SOURCE (ancien RIG) : PROC_MESIN ne surcharge ni DoVerifier ni DoSauve (proc_mesin.md, « Périmètre réel du PROC ») : la mesure
/// se sauve par le moteur, champs relies par OPE_MESURE.DoInitZoneSaisie (OPE_MESURE.cs:45-63) aux colonnes de MESURE
/// (RigBaseGreffe\GREFFE\MESURE.cs:249-287).
///
/// CONTROLES DE RIG v2, avant toute ecriture (un refus n'ecrit rien ; chaque champ fautif en rouge avec son message) :
///   1. la mesure tenue par une autre demande (sequenceur 2F, Mesure.Sequenceur, Mesure.cs:941) : RIG v2 ne l'ouvre qu'en lecture
///      (PROC_MESIN.cs:72-85) -- refus au message du verrou (VerrouDemandeV2) ;
///   2. un champ hors de ceux que la V3 enregistre (LecteurMesuresProvisoires.Modifiables, et l'etape Facturation) : numero et ouverture
///      sont en lecture dans RIG v2 (OPE_MESURE.Designer.cs:91, :112) ;
///   3. le type de mesure est obligatoire (ultComboTypeMesure.MetierObligatoire, OPE_MESURE.Designer.cs:100) et pris dans la liste
///      des types du greffe (TYPE_MESURE, Mesure.TypeMesure, Mesure.cs:824-835) ;
///   4. dates et montant lisibles (MSINS_COUT_PREV_EXPERTISE est un entier, MESURE.cs:280) ;
///   5. l'evenement d'une date de rapport ou de diligences (ci-dessous) : son code d'evenement doit etre parametre -- sans lui RIG v2
///      ajouterait un evenement sans code ; la V3 met la date en rouge ;
///   6. la facture (FacturationV2.PreparerAsync : client, articles, encaissement -- son champ en rouge) et son mode, Facturer ou Tarifer :
///      celui que l'agent choisit, sinon le reglage MESIN_TYPE_FACTURATION_CLIENT_EN_COMPTE ou _DIVERS du client (ResetModeFacturation
///      FromParametrage, OPE_FACTU_GESTCOM.cs:1882-1903 : F, T) ; vide ou « R » (RIG_DEV), l'erreur « Mode de Facturation » de RIG v2
///      (DoVerifier, :947-957) -- « Mode de facturation » en rouge.
///
/// LES EVENEMENTS DES DATES (OPE_MESURE.cs:95-212), dans l'ordre limite du rapport, depot du rapport, limite des diligences, depot des
/// diligences. Le code : GetCodeEvePro (:144-162) -- pour un type qui ne commence pas par EXP, le code de TYPE_OPERATION_MESURE (type de la
/// mesure, operation), sinon celui de TYPE_OPERATION (DEPOTRAP, DEPOTDIL, PROROMIS : EXDEPOTRAP, EXDEPOTDIL, EXPROROMIS dans RIG_DEV).
/// AddEvePro (:164-212) : l'evenement de la mesure a ce code encore futur (ou cree dans ce geste a cette date), sinon un nouveau -- futur a
/// la date maxi (une limite : Mesure.AddEvenementProcedureFuturOuExpire), survenu a la date (un depot : AddEvenementProcedureSurvenu) ;
/// une LIMITE changee alors qu'elle avait une valeur ajoute une PROROGATION survenue du jour (PROROMIS, :97-99 et :190-197) si la date
/// maxi de cet evenement change ; une limite avance la date maxi du futur ; un depot fait passer le futur en survenu a sa date
/// (PasserEnSurvenuEveProFutur : EvenementsProcedureV2.PasserEnSurvenuAsync, reutilise). Une date videe ne retire rien : RIG v2 ne
/// supprime que l'evenement cree dans la meme saisie (DeleteEveProIfNew, :214). L'evenement de mesure porte EVNPR_ID_MSINS, pas d'instance
/// (RIG_DEV : les 7 000 evenements de mesure, aucun EVNPR_ID_INSTN), son rang dans la mesure (1 a n), le type et la piece numerisee de son
/// code (CreateEvenementProcedure), un numero source GUID et son texte (EvenementProcedure.ConstructionTexte, EvenementProcedure.cs:
/// 1332-1372 : « Le jj/mm/aaaa, » ou « Au plus tard le jj/mm/aaaa, » puis le developpe pour edition du code). Lu dans RIG_DEV le 04/12/2026 :
/// mesure 2432, futur EXDEPOTRAP « Au plus tard le 30/06/2026, dépot du rapport de l'expert » (maxi 30/06/2026, date vide) et deux
/// EXPROROMIS « Le 19/01/2026, prorogation du délai de mission » ; mesure 2373, survenu « Le 26/02/2026, dépot du rapport de l'expert ».
///
/// LA DEMANDE MESIN (Mesure.Lock, PROC_MESIN.cs:72-76 ; validee par le moteur) : sur l'affaire de l'instance, au nom courant de l'instance,
/// le numero de la mesure en numero indicatif (Mesure.Demande_NumIndicatif, Mesure.cs:177-181), « mesure role repertoire » en numeros
/// (Demande_LesNumeros, :182-191 et Instance.cs:425-433), etat V, ses dossiers 2F (la mesure) et 2J (l'instance) -- RIG_DEV, D2605400322 :
/// 2F 2456, 2J 465233 (et 2V, l'evenement modifie dans la sous-liste, que la V3 ne modifie pas) ; l'arrivee, la categorie et la ligne du
/// rapport general (CreationV2.EnregistrerDemandeAsync). RIG v2 en cree une a chaque validation : 3 233 sans facture, 2 947 facturees.
///
/// LA FACTURE (EtapeFacturation, MetierCodeProcessusTypeFacturation « MESIN », PROC_MESIN.cs:143 ; OPE_FACTU_GESTCOM) : la mesure ne
/// calcule aucun article (pas de DoGenererLesArticles) et ses reglages MESIN_TYPE_FACTURATION_CLIENT_DIVERS / _EN_COMPTE valent « R »
/// (ne rien faire) dans RIG_DEV : l'agent facture en remplissant l'etape -- ses articles (RIG_DEV depuis 2023 : 121 demandes, toutes
/// EXORD, ordonnance juge aux expertises, titre suivi de sa composition 1, 23 et 9), le client (vide : celui que RIG v2 propose pour une
/// mesure, un demandeur, son avocat d'abord -- PositionnerCombo « D », OPE_FACTU_GESTCOM.cs:666-669 et :721-730 : FacturationV2.
/// ClientInstanceAsync), l'encaissement. Date de reference : la saisine de l'instance (Instance.DateReferenceFacturation, Instance.cs:
/// 408-415, prise par OPE_FACTU_GESTCOM.cs:1040-1047) -- D2604401290 (saisine 2021) facture 21-EXORD, D2605400322 (saisine 2024)
/// 24-EXORD. Les references client de la facture : le numero de la mesure (RefClient = NumeroRole, :1049-1050 ; FACTU_REFERENCES_CLIENT
/// « 2025E00012 » de la facture 26-011951). FacturationV2 tarife, ecrit les articles, la facture et l'encaissement, et marque la demande
/// facturee. En mode « Tarifer » (Facture.isTarife, PROC_FACTURE.cs:120 ; OPE_FACTU_GESTCOM.Designer.cs:157) : les memes articles, au
/// meme client, sans facture ni references, l'encaissement ventile sur l'affaire (FacturationV2.TarifierAsync) ; la demande est marquee
/// facturee comme pour une facture (Demande.SetFacture, appele par PROC_FACTURE.DoValider :490 sur la facture tarifee aussi ; RIG_DEV,
/// demandes validees depuis 2025 aux seuls articles tarifes : OPE 284 sur 285, MJUDS 114 sur 117, GCONV 22 sur 23 cochees). RIG_DEV n'a
/// aucune demande MESIN tarifee sans facture (121 facturees depuis 2023, compte du juge du 04/12/2026) : le reglage y vaut « R », l'agent
/// choisit, et il a toujours facture.
///
/// Trace : famille « affaire », « a modifie », avant / apres ; les evenements, la demande et la facture.
///
/// LES REFERENCES, L'« A L'ATTENTION DE » ET LE COURRIEL DU CLIENT (relu au lot 55 du plan-0b5d53ce, 12/12/2026) : RIG v2 ne les offre
/// PAS pour une mesure -- le tableau de facturation les masque des qu'une instance est dans ses entites (InitListeClients, OPE_FACTU_
/// GESTCOM.cs:368-374 ; listeEntitesJudiciaires porte l'instance liee de la mesure en MESIN, :111-131), et les references deviennent le
/// numero de la mesure (:1049-1050). L'etape « Facturation » de la V3 ne les a donc pas (LecteurMesuresProvisoires.ChampsFacturation) :
/// ce n'est pas un manque.
/// NON REPRIS (nommes) : l'EDITION de la facture (mode Facturer : GenererEditionFacture, OPE_FACTU_GESTCOM.cs:1438-1548, adressee au
/// client par defaut de la liste des destinataires ENREGISTREE de la mesure, DestinatairesEditionsLot2 de Mesure.cs:69-77 et :1047-1049,
/// que la V3 ne lit pas encore) -- dit au chef du plan-0b5d53ce au lot 55 ; le client de l'affaire et le
/// dernier client facture que PositionnerCombo essaie avant les parties (:700-719 : l'agent saisit l'abrege) ; les parties et les
/// evenements de la sous-liste, lus seulement ; le compte de la mesure (« Gérer le compte », OPE_MESURE.cs:310, programme VB6).
/// </summary>
internal sealed class EcrivainMesuresProvisoires : IEcrivainEcran
{
    internal const string NomEcran = "Mesure provisoire";

    public string Procedure => "PROC_MESIN";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    private const string CodeProcessus = "MESIN";

    private enum Sorte { Texte, Date, Entier }

    /// <summary>Les champs ecrits et leur colonne de v2.MESURE (OPE_MESURE.cs:45-63).</summary>
    private static readonly (string Champ, string Colonne, Sorte Sorte)[] Colonnes =
    [
        (ChampType, "MSINS_TYPE_MESURE", Sorte.Texte), (ChampSansSuite, "MSINS_DATE_SANS_SUITE", Sorte.Date),
        (ChampCaducite, "MSINS_DATE_CADUCITE", Sorte.Date), (ChampLimiteRapport, "MSINS_DATE_LIM_DEPOT_RAPPORT", Sorte.Date),
        (ChampDepotRapport, "MSINS_DATE_DEPOT_RAPPORT", Sorte.Date), (ChampPrevisionRapport, "MSINS_DATE_PREV_DEPOT_RAPPORT", Sorte.Date),
        (ChampCout, "MSINS_COUT_PREV_EXPERTISE", Sorte.Entier), (ChampLimiteDiligences, "MSINS_DATE_LIM_DEPOT_DILIGENCES", Sorte.Date),
        (ChampDepotDiligences, "MSINS_DATE_DEPOT_DILIGENCES", Sorte.Date), (ChampInformations, "MSINS_INFORMATIONS", Sorte.Texte),
    ];

    /// <summary>Les dates qui ajoutent un evenement (OPE_MESURE.cs:95-142) : l'operation de son code, survenu ou futur, et la prorogation
    /// d'une limite deja posee (:97-99).</summary>
    private static readonly (string Champ, string Operation, bool Survenu, bool Prorogation)[] DatesEvenement =
    [
        (ChampLimiteRapport, "DEPOTRAP", false, true), (ChampDepotRapport, "DEPOTRAP", true, false),
        (ChampLimiteDiligences, "DEPOTDIL", false, false), (ChampDepotDiligences, "DEPOTDIL", true, false),
    ];

    private const string OperationProrogation = "PROROMIS";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var id] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            || await LireMesureAsync(geste.Base, geste.Transaction, n, ct) is not { } m)
            return IssueGeste.Refuser($"Mesure introuvable dans la base du greffe ({string.Join(", ", geste.Demande.Ids)}).");
        if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Mesure", DemandesRcs.Mesure, id, ct) is { } verrou)
            return IssueGeste.Refuser(verrou);
        var nom = m.Numero.Length > 0 ? m.Numero : id;

        var prefixe = GesteEcran.Cle(SectionMesure, "");
        var clesFacturation = ChampsFacturation.Select(c => GesteEcran.Cle(FacturationV2.Etape, c)).ToHashSet(StringComparer.Ordinal);
        var saisis = new Dictionary<string, string>(StringComparer.Ordinal);
        var facturer = false;
        foreach (var (cle, valeur) in geste.Demande.Valeurs)
        {
            if (clesFacturation.Contains(cle)) { facturer |= valeur.Trim().Length > 0; continue; }
            var libelle = cle.StartsWith(prefixe, StringComparison.Ordinal) ? cle[prefixe.Length..] : null;
            if (libelle is null || !Modifiables.Contains(libelle))
                return IssueGeste.Refuser($"« {cle} » ne se modifie pas sur la mesure {nom} dans la V3.");
            saisis[libelle] = valeur.Trim();
        }
        foreach (var (champ, _, sorte) in Colonnes.Where(c => saisis.ContainsKey(c.Champ)))
        {
            var v = saisis[champ];
            if (sorte == Sorte.Date && v.Length > 0 && CreationV2.Date(v) is null) return Rouge(champ, $"« {champ} » : date illisible ({v}).");
            if (sorte == Sorte.Entier && v.Length > 0 && !int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                return Rouge(champ, $"« {champ} » : montant illisible ({v}).");
        }
        if (saisis.TryGetValue(ChampType, out var type))
        {
            if (type.Length == 0) return Rouge(ChampType, CreationV2.Obligatoire(ChampType));
            await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.TYPE_MESURE WHERE R_TYPEMESURE_VALEUR = @t", ct, new SqlParameter("@t", type));
            await r.ReadAsync(ct);
            if (r.GetInt32(0) == 0) return Rouge(ChampType, $"« {ChampType} » : « {type} » n'est pas un type de mesure de la table TYPE_MESURE.");
        }

        var avant = m.Valeurs;
        var changes = saisis.Where(s => avant[s.Key] != s.Value).ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        if (changes.Count == 0 && !facturer) return IssueGeste.Refuser($"Aucun champ n'est modifié : la mesure {nom} garde ses valeurs.");

        // 5. Les codes des evenements des dates changees (GetCodeEvePro), avec le type de la mesure tel qu'il sera enregistre.
        var typeMesure = changes.TryGetValue(ChampType, out var nouveauType) ? nouveauType : m.Type;
        var codes = new Dictionary<string, CodeEvenement?>(StringComparer.Ordinal);
        async Task<CodeEvenement?> CodeAsync(string operation)
        {
            if (!codes.TryGetValue(operation, out var code)) codes[operation] = code = await CodeEvenementAsync(geste, typeMesure, operation, ct);
            return code;
        }
        foreach (var (champ, operation, _, prorogation) in DatesEvenement.Where(d => changes.TryGetValue(d.Champ, out var v) && v.Length > 0))
        {
            if (await CodeAsync(operation) is not { } code)
                return Rouge(champ, $"Aucun événement de procédure n'est paramétré pour l'opération {operation} (TYPE_OPERATION) : RIG v2 en ajoute un à la mesure quand « {champ} » change.");
            if (code.Futur is not null)
                return Rouge(champ, $"L'événement {code.Valeur} porte un événement futur lié ({code.Futur}) : la V3 ne le crée pas sur une mesure, rien n'est enregistré.");
            if (prorogation && avant[champ].Length > 0) await CodeAsync(OperationProrogation);
        }

        // L'instance de la mesure : l'affaire et les numeros de la demande, la saisine de la facture.
        // Une mesure sans instance porte MSINS_ID_INSTN = 0 (colonne NOT NULL : la mesure 1500904 du banc) : seule une instance lue compte.
        var instance = m.IdInstance is { } idLu ? await InstanceAsync(geste, idLu, ct) : null;
        int? idInstance = instance is null ? null : m.IdInstance;

        // 6. La facture, preparee et controlee AVANT toute ecriture (FacturationV2.cs).
        FacturationV2.Preparation? preparation = null;
        var tarifer = false;
        if (facturer)
        {
            var modeSaisi = CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampModeFacturation);
            if (modeSaisi.Length > 0 && modeSaisi is not (FacturationV2.ModeFacturer or FacturationV2.ModeTarifer))
                return FacturationV2.Erreur(FacturationV2.ChampModeFacturation,
                    $"« {modeSaisi} » n'est pas un mode de facturation : « {FacturationV2.ModeFacturer} » ou « {FacturationV2.ModeTarifer} ».");
            if (CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length == 0)
                return FacturationV2.Erreur(FacturationV2.ChampArticles,
                    "une mesure ne calcule aucun article : saisissez ceux à facturer, un par ligne (« EXORD », l'ordonnance juge aux expertises, ou « code x quantité »).");
            // Sans rien ecrire ici (la partie se recopie dans son client a la facture, plus bas) : PreparerAsync controle encore.
            var propose = idInstance is { } i ? (await FacturationV2.ClientInstanceAsync(geste, i, ct, recopier: false)).Client : null;
            var (prep, refus) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, [], instance?.Saisine ?? geste.Maintenant.Date, inpi: false, ct,
                                                                  clientPropose: propose);
            if (prep is null) return refus!;
            preparation = prep;
            // Le mode : choisi, sinon le reglage du type de client (ResetModeFacturationFromParametrage, OPE_FACTU_GESTCOM.cs:1882-1903) ;
            // vide ou « R », RIG v2 refuse la validation (DoVerifier, :947-957).
            var mode = modeSaisi;
            if (mode.Length == 0)
            {
                var reglage = $"{CodeProcessus}_TYPE_FACTURATION_CLIENT_{(prep.Client.Type == "C" ? "EN_COMPTE" : "DIVERS")}";
                var valeur = await FacturationV2.ReglageAsync(geste, reglage, ct) ?? "";
                mode = valeur switch { "F" => FacturationV2.ModeFacturer, "T" => FacturationV2.ModeTarifer, _ => "" };
                if (mode.Length == 0)
                    return FacturationV2.Erreur(FacturationV2.ChampModeFacturation,
                        $"Le mode de facturation doit être sélectionné (« {FacturationV2.ModeFacturer} » ou « {FacturationV2.ModeTarifer} »), ou l'étape laissée vide pour " +
                        $"ne rien facturer : le réglage {reglage} vaut « {valeur} » (« F » ou « T » le choisit).");
            }
            tarifer = mode == FacturationV2.ModeTarifer;
            // Le « Vérifier » le dit : la preparation annonce la facture, le mode « Tarifer » n'en ecrit pas (Facture.isTarife).
            if (tarifer) geste.Calculer($"Mode « {FacturationV2.ModeTarifer} » : ces articles seront tarifés sans facture, facturés plus tard.");
        }

        // ECRITURES. La mesure.
        var traces = new List<TraceGeste>();
        if (changes.Count > 0)
        {
            var affectations = new List<string>();
            var parametres = new List<SqlParameter> { new("@id", n), new("@guid", Guid.NewGuid().ToString().ToUpperInvariant()) };
            foreach (var (champ, colonne, sorte) in Colonnes.Where(c => changes.ContainsKey(c.Champ)))
            {
                affectations.Add($"{colonne} = @{colonne}");
                var v = changes[champ];
                parametres.Add(new SqlParameter($"@{colonne}", v.Length == 0 ? DBNull.Value : sorte switch
                {
                    Sorte.Date => CreationV2.Date(v)!.Value,
                    Sorte.Entier => int.Parse(v, NumberStyles.Integer, CultureInfo.InvariantCulture),
                    _ => v,
                }));
            }
            affectations.Add("MSINS_NUMERO_SOURCE = ISNULL(MSINS_NUMERO_SOURCE, @guid)");
            var touchees = await geste.EcrireAsync($"UPDATE v2.MESURE SET {string.Join(", ", affectations)} WHERE MSINS_ID_MSINS = @id", ct, [.. parametres]);
            if (touchees != 1) throw new InvalidOperationException($"Mesure {n} : {touchees} ligne(s) mise(s) a jour au lieu d'une.");
            traces.Add(new TraceGeste("affaire", $"la mesure {nom}", id, "a modifie", changes.Keys.ToDictionary(c => c, c => avant[c]), changes));
        }

        // Les evenements des dates (AddEvePro).
        var evenements = new EvenementsMesure(geste, n, idInstance, await EvenementsAsync(geste, n, ct));
        foreach (var (champ, operation, survenu, prorogation) in DatesEvenement.Where(d => changes.TryGetValue(d.Champ, out var v) && v.Length > 0))
        {
            var date = CreationV2.Date(changes[champ])!.Value.Date;
            var codeProrogation = prorogation && avant[champ].Length > 0 && codes.GetValueOrDefault(OperationProrogation) is { } p ? p : null;
            await evenements.AjouterAsync(codes[operation]!, date, survenu, codeProrogation, ct);
        }
        traces.AddRange(evenements.Traces(nom));

        // La demande MESIN, validee, et sa facture.
        // L'ecriture commune d'une demande validee (SauvegardeInstanceV2 : date de validation, arrivee, categorie, ligne du rapport general).
        var idAffaire = instance?.IdAffaire ?? await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE",
            new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        var dossiers = new List<(string DemandesRcs.Mesure, int Valeur)> { (DemandesRcs.Mesure, n) };
        if (idInstance is { } instanceDossier) dossiers.Add((DemandesRcs.Instance, instanceDossier));
        var (demande, refusDemande) = await SauvegardeInstanceV2.EcrireDemandeAsync(geste, CodeProcessus, idAffaire,
            m.NomInstance.Length > 0 ? m.NomInstance : null, m.Numero,
            string.Join(" ", new[] { m.Numero, instance?.Role ?? "", instance?.Repertoire ?? "" }.Where(x => x.Length > 0)), dossiers, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        var (idDemande, numero) = (demande.Id, demande.Numero);

        string? facture = null;
        if (preparation is not null)
        {
            // La recopie de la partie dans son client existant (Client.CreateClientInstance, Client.cs:856-863), lue plus haut sans ecrire.
            if (idInstance is { } recopie) await FacturationV2.ClientInstanceAsync(geste, recopie, ct);
            var aFacturer = new FacturationV2.DemandeAFacturer(idDemande, numero, idAffaire);
            if (tarifer)
            {
                // Tarifer : les articles sans facture, donc sans references (Facture.isTarife).
                var (tarification, idClientTarife) = await FacturationV2.TarifierAsync(geste, preparation, aFacturer, ct);
                facture = tarification.Message();
                traces.AddRange(tarification.Traces(idClientTarife));
            }
            else
            {
                var (ecrite, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, preparation, aFacturer, ct);
                if (ecrite is null) return IssueGeste.Refuser(refusFacture!);
                // RefClient = le numero de la mesure (OPE_FACTU_GESTCOM.cs:1049-1050).
                if (await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", "FACTU_REFERENCES_CLIENT", ct))
                    await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_REFERENCES_CLIENT = @r WHERE FACTU_NUMERO_FACTURE = @f", ct,
                        new SqlParameter("@r", m.Numero), new SqlParameter("@f", ecrite.Facture.Numero));
                facture = ecrite.Message();
                traces.AddRange(ecrite.Traces(idClientCree));
            }
        }
        traces.Add(new TraceGeste("demande", $"la demande {numero}", idDemande.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Numero = numero, Processus = CodeProcessus, Etat = "V", Mesure = m.Numero }));

        var precisions = new List<string>();
        if (changes.Count > 0) precisions.Add(string.Join(", ", Colonnes.Where(c => changes.ContainsKey(c.Champ)).Select(c => $"« {c.Champ} »")));
        precisions.AddRange(evenements.Message());
        precisions.Add($"demande {numero} validée");
        if (facture is not null) precisions.Add(facture);
        return IssueGeste.Ecrit($"Mesure {nom} modifiée dans la base du greffe : {string.Join(" ; ", precisions)}.", [id], [.. traces]);
    }

    /// <summary>Le champ <paramref name="champ"/> de la mesure en rouge, son message pour motif.</summary>
    private static IssueGeste Rouge(string champ, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(SectionMesure, champ, message)]);

    /// <summary>L'instance de la mesure : son affaire, son role, son repertoire general, sa saisine.</summary>
    private sealed record InstanceMesure(int? IdAffaire, string Role, string Repertoire, DateTime? Saisine);

    private static async Task<InstanceMesure?> InstanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT INSTN_ID_AFFRE, INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL, INSTN_DATE_SAISINE_GREFFE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", idInstance));
        if (!await r.ReadAsync(ct)) return null;
        return new InstanceMesure(r["INSTN_ID_AFFRE"] is int a ? a : null, FormeLigne.Texte(r, "INSTN_NUM_ROLE"), FormeLigne.Texte(r, "INSTN_NUM_REP_GENERAL"),
                                  FormeLigne.DateDe(r, "INSTN_DATE_SAISINE_GREFFE"));
    }

    /// <summary>Un code d'evenement : sa valeur, son type (premiere lettre), sa piece numerisee, son developpe pour edition, son code futur.</summary>
    private sealed record CodeEvenement(string Valeur, string? Type, bool Piece, string? Nature, string? Deposant, string Developpe, string? Futur);

    /// <summary>GetCodeEvePro (OPE_MESURE.cs:144-162) : le code de l'operation <paramref name="operation"/> pour le type de mesure (hors
    /// EXP*), sinon celui de TYPE_OPERATION ; null s'il n'y en a pas.</summary>
    private static async Task<CodeEvenement?> CodeEvenementAsync(GesteEnCours geste, string typeMesure, string operation, CancellationToken ct)
    {
        string? valeur = null;
        if (!typeMesure.StartsWith("EXP", StringComparison.Ordinal) && await DemandeClotureeV2.ColonneAsync(geste, "v2.TYPE_OPERATION_MESURE", "TPEOM_CODE_EVE_PRO", ct))
        {
            await using var r = await geste.LireAsync("""
                SELECT TOP 1 TPEOM_CODE_EVE_PRO FROM v2.TYPE_OPERATION_MESURE WHERE TPEOM_TYPE_OPERATION_VALEUR = @o AND TPEOM_TYPE_MESURE = @t
                """, ct, new SqlParameter("@o", operation), new SqlParameter("@t", typeMesure));
            if (await r.ReadAsync(ct) && FormeLigne.Texte(r, "TPEOM_CODE_EVE_PRO") is { Length: > 0 } v) valeur = v;
        }
        if (valeur is null && await DemandeClotureeV2.ColonneAsync(geste, "v2.TYPE_OPERATION", "R_TYPEOPERAT_CODE_EVE_PRO", ct))
        {
            await using var r = await geste.LireAsync("SELECT R_TYPEOPERAT_CODE_EVE_PRO FROM v2.TYPE_OPERATION WHERE R_TYPEOPERAT_VALEUR = @o", ct,
                                                      new SqlParameter("@o", operation));
            if (await r.ReadAsync(ct) && FormeLigne.Texte(r, "R_TYPEOPERAT_CODE_EVE_PRO") is { Length: > 0 } v) valeur = v;
        }
        if (valeur is null) return null;
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        string Colonne(string c) => colonnes.Contains(c) ? c : $"NULL AS {c}";
        await using (var r = await geste.LireAsync($"""
            SELECT R_CODEEVEPRO_TYPE_EVE_PRO, CONVERT(bit, ISNULL(R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES, 0)) AS Piece, R_CODEEVEPRO_NATURE_DOC_GED,
                   R_CODEEVEPRO_TYPE_DEPOSANT_GED, {Colonne("R_CODEEVEPRO_DEVELOPPE_EDIT")}, {Colonne("R_CODEEVEPRO_CODE_EVE_PRO_FUTUR")}
            FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
            """, ct, new SqlParameter("@c", valeur)))
            if (await r.ReadAsync(ct))
            {
                string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } s ? s : null;
                return new CodeEvenement(valeur, Texte("R_CODEEVEPRO_TYPE_EVE_PRO") is { } t ? t[..1] : null, r["Piece"] is true,
                    Texte("R_CODEEVEPRO_NATURE_DOC_GED"), Texte("R_CODEEVEPRO_TYPE_DEPOSANT_GED"), FormeLigne.Texte(r, "R_CODEEVEPRO_DEVELOPPE_EDIT"),
                    Texte("R_CODEEVEPRO_CODE_EVE_PRO_FUTUR"));
            }
        // Un code absent de CODE_EVE_PRO : CreateEvenementProcedure laisse le type vide (EvenementProcedure.cs:1730), sans developpe.
        return new CodeEvenement(valeur, null, false, null, null, "", null);
    }

    /// <summary>Un evenement de la mesure, tel que AddEvePro le cherche ; <paramref name="Cree"/> : ajoute par ce geste.</summary>
    private sealed record EvenementLu(int Id, string Code, bool Survenu, DateTime? Date, DateTime? Maxi, string NumeroSource, bool Cree = false);

    private static async Task<List<EvenementLu>> EvenementsAsync(GesteEnCours geste, int idMesure, CancellationToken ct)
    {
        var lus = new List<EvenementLu>();
        await using var r = await geste.LireAsync("""
            SELECT EVNPR_ID_EVNPR, EVNPR_CODE_EVE_PRO, CONVERT(bit, ISNULL(EVNPR_SURVENU, 0)) AS Survenu, EVNPR_DATE, EVNPR_DATE_MAXI,
                   ISNULL(EVNPR_NUMERO_SOURCE, '') AS NumeroSource
            FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_MSINS = @m ORDER BY EVNPR_NUM_ORDRE, EVNPR_ID_EVNPR
            """, ct, new SqlParameter("@m", idMesure));
        while (await r.ReadAsync(ct))
            lus.Add(new EvenementLu(r.GetInt32(0), FormeLigne.Texte(r, "EVNPR_CODE_EVE_PRO"), r["Survenu"] is true, FormeLigne.DateDe(r, "EVNPR_DATE"),
                                    FormeLigne.DateDe(r, "EVNPR_DATE_MAXI"), FormeLigne.Texte(r, "NumeroSource")));
        return lus;
    }

    /// <summary>EvenementProcedure.ConstructionTexte (EvenementProcedure.cs:1332-1372) pour un evenement de mesure : survenu « Le jj/mm/aaaa, »,
    /// futur « Au plus tard le jj/mm/aaaa, » (la seule date que AddEvePro pose : la maxi), puis le developpe pour edition du code -- le texte
    /// commun des evenements, DepotsPcV2.TexteSurvenu / TexteAVenir (lot 8), une seule version (decision du chef, msg-1a0d17e2).
    /// fix-ok: pas un correctif -- reunion de main 9d4f646f (lot 8) : la meme ConstructionTexte existait en deux copies ; la commune garde le
    /// TrimEnd de RIG v2 (DepotsPcV2.cs:358-365), sans effet ici, tout code de mesure ayant son developpe (banc PROC_MESIN, textes relus).</summary>
    private static string Texte(bool survenu, DateTime date, string developpe)
        => survenu ? DepotsPcV2.TexteSurvenu(date, developpe) : DepotsPcV2.TexteAVenir(null, date, null, developpe);

    /// <summary>Les evenements de la mesure pendant le geste : AddEvePro (OPE_MESURE.cs:164-212), et ce qui en a ete ecrit.</summary>
    private sealed class EvenementsMesure(GesteEnCours geste, int idMesure, int? idInstance, List<EvenementLu> lus)
    {
        private readonly List<string> faits = [];
        private readonly List<TraceGeste> traces = [];

        public IEnumerable<string> Message() => faits.Count == 0 ? [] : [$"événement{(faits.Count > 1 ? "s" : "")} {string.Join(", ", faits)}"];

        public IEnumerable<TraceGeste> Traces(string nom) => traces.Select(t => t with { Objet = $"{t.Objet} de la mesure {nom}" });

        public async Task AjouterAsync(CodeEvenement code, DateTime date, bool survenu, CodeEvenement? prorogation, CancellationToken ct)
        {
            // L'evenement a ce code encore futur, ou cree dans ce geste a cette date (:167-169).
            var i = lus.FindIndex(e => e.Code == code.Valeur && (!e.Survenu || (e.Date == date && e.Cree)));
            DateTime? maxiInitial = i < 0 ? null : lus[i].Cree ? null : lus[i].Maxi;
            if (i < 0)
            {
                lus.Add(await InsererAsync(code, date, survenu, ct));
                i = lus.Count - 1;
            }
            else if (!survenu)
            {
                // La limite avance la date maxi du futur (:200-201) ; son texte suit (EVNPR_TEXTE.SetString(ConstructionTexte()), :2246).
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_DATE_MAXI = @d, EVNPR_TEXTE = @t WHERE EVNPR_ID_EVNPR = @id", ct,
                    new SqlParameter("@d", date), new SqlParameter("@t", Texte(false, date, code.Developpe)), new SqlParameter("@id", lus[i].Id));
                faits.Add($"{code.Valeur} au plus tard le {FormeLigne.Date(date)}");
                traces.Add(new TraceGeste("affaire", $"l'événement {code.Valeur}", lus[i].Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { DateMaxi = FormeLigne.Date(lus[i].Maxi) }, new { DateMaxi = FormeLigne.Date(date) }));
                lus[i] = lus[i] with { Maxi = date };
            }
            else if (!lus[i].Survenu)
            {
                // Le depot fait passer le futur en survenu a sa date (PasserEnSurvenuEveProFutur, :203-205).
                await EvenementsProcedureV2.PasserEnSurvenuAsync(geste, lus[i].Id, idInstance ?? 0, code.Valeur, lus[i].NumeroSource, date, creerFutur: false, ct);
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_TEXTE = @t WHERE EVNPR_ID_EVNPR = @id", ct,
                    new SqlParameter("@t", Texte(true, date, code.Developpe)), new SqlParameter("@id", lus[i].Id));
                faits.Add($"{code.Valeur} survenu le {FormeLigne.Date(date)}");
                traces.Add(new TraceGeste("affaire", $"l'événement {code.Valeur}", lus[i].Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { Survenu = false, DateMaxi = FormeLigne.Date(lus[i].Maxi) }, new { Survenu = true, Date = FormeLigne.Date(date) }));
                lus[i] = lus[i] with { Survenu = true, Date = date, Maxi = null };
            }
            // Une limite deja posee qui change : la prorogation survenue du jour si la date maxi change (:190-197).
            if (prorogation is not null && maxiInitial != date) await AjouterAsync(prorogation, geste.Maintenant.Date, true, null, ct);
        }

        /// <summary>Un evenement neuf de la mesure (CreateEvenementProcedure ; Mesure.AddEvenementProcedureSurvenu, AddEvenementProcedureFuturOuExpire).</summary>
        private async Task<EvenementLu> InsererAsync(CodeEvenement code, DateTime date, bool survenu, CancellationToken ct)
        {
            var numeroSource = Guid.NewGuid().ToString().ToUpperInvariant();
            int rang;
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_MSINS = @m", ct, new SqlParameter("@m", idMesure)))
            {
                await r.ReadAsync(ct);
                rang = r.GetInt32(0) + 1;
            }
            var id = await CreationV2.InsererAsync(geste, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", new Dictionary<string, object?>
            {
                ["EVNPR_ID_MSINS"] = idMesure, ["EVNPR_CODE_EVE_PRO"] = code.Valeur, ["EVNPR_NUM_ORDRE"] = (short)rang, ["EVNPR_SURVENU"] = survenu,
                ["EVNPR_DELAI_EXPIRE"] = false, ["EVNPR_DATE"] = survenu ? date : null, ["EVNPR_DATE_MAXI"] = survenu ? null : date,
                ["EVNPR_NUMERO_SOURCE"] = numeroSource, ["EVNPR_TYPE_EVE_PRO"] = code.Type, ["EVNPR_TEXTE"] = Texte(survenu, date, code.Developpe),
                ["EVNPR_AVEC_PIECE_NUMERISE"] = code.Piece, ["EVNPR_NATURE_DOC_GED"] = code.Piece ? code.Nature : null,
                ["EVNPR_TYPE_DEPOSANT_GED"] = code.Piece ? code.Deposant : null,
            }, ct);
            faits.Add(survenu ? $"{code.Valeur} survenu le {FormeLigne.Date(date)}" : $"{code.Valeur} au plus tard le {FormeLigne.Date(date)}");
            traces.Add(new TraceGeste("affaire", $"l'événement {code.Valeur}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Code = code.Valeur, Survenu = survenu, Date = FormeLigne.Date(date) }));
            return new EvenementLu(id, code.Valeur, survenu, survenu ? date : null, survenu ? null : date, numeroSource, Cree: true);
        }
    }
}
