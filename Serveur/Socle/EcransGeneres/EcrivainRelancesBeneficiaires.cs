using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurRelancesBeneficiaires;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Relances beneficiaires » (PROC_DBE_RELANCE) : « Générer les courriers de relance » fait la relance 1 des dossiers coches
/// (lignes « A relancer », Id « dossier:<id> »). Mode d'emploi : EcrivainEcran.cs ; la liste et la regle « A relancer » :
/// LecteurRelancesBeneficiaires.cs. Plan « RIG v3 100 % fonctionnel », lot 8, 26/11/2026.
///
/// SOURCE (ancien RIG) : le moteur de relance qui tourne, PROC_RSURV (SURVEILLANCES\PROC_RSURV\PROC_RSURV.cs), nature SDBE,
/// relance 1 : la branche des natures sans exercice de Sauvegarder (l. 159-166), les parametres de la demande (l. 197-209), ses
/// courriers (GenererLesEditionsRelance, l. 320-380), la demande du lot (l. 225-226) et la cloture des demandes a la validation
/// (l. 245-247) ; les reglages par numero de relance dans NATURE_DILIGENCE_PARAM (nature SDBE, processus RSURV). La classe de la
/// fiche proc_dbe_relance.md, PROC_RDBE, ne compile plus (LecteurRelancesBeneficiaires.cs, en tete).
///
/// CONTROLES, dans l'ordre, avant toute ecriture :
///   1. au plus 1500 relances a la fois (DoVerifier, PROC_RSURV.cs:53-57), au message de RIG v2 ;
///   2. chaque ligne cochee est un dossier A RELANCER (la regle du lecteur, relue dans la transaction) : RIG v2 ne propose
///      pas les autres (sa recherche ne les selectionne pas) ; une diligence deja relancee, ou un dossier qui ne l'est plus,
///      est refuse, sans rien ecrire.
///
/// CE QUI S'ECRIT, par dossier (la branche « else » de Sauvegarder, l. 159-166) :
///   - rec.ActionRegistre : une action du dossier (trt.Dmnd.AddActionRcs, Demande.cs:1149-1153 -> ActionRcs.CreateActionRcs,
///     ActionRcs.cs:45-54) : code processus = la nature « SDBE », arrivee du jour, numero d'arrivee RA1 de l'annee, etat info
///     « 1 » (etatInfo.processusRIG, Metier.cs:16), etat « 2 » (ActionValidee, ActionRcs.cs:18) ;
///   - v2.DILIGENCE_RCS : la diligence (action.AddDiligenceRcs("G", nature, "NP", etat, "2"), ActionRcs.cs:391-404) : origine
///     « G », nature SDBE, motif « NP », en cours « 1 » (ligne cochee), etat relance « 2 » ; etat EDI « 1 » (eEtatRelance.AEnvoyer)
///     seulement si le reglage EnvoiEdi de la nature vaut « 1 » (l. 193-195 ; SDBE : 0 dans RIG_DEV) ;
///   - v2.RELANCE_RCS : la relance 1 (dlg.AddRelanceRcs(NumRelance, "3", "1", type, aujourd'hui), l. 164) : auteur « 3 »
///     (greffe), intervenant « 1 », type = le reglage TypeRelance, « S » sans reglage (l. 334-335), date limite = aujourd'hui +
///     DelaiRelance (« Mois=1 » dans RIG_DEV ; RelancesRsurv.Limite), non facturee ;
///   - v2.DEMANDE : une demande RSURV validee du dossier, « Relance 1 SDBE : <designation> » (l. 344-345), numero indicatif =
///     numero de gestion, fille de la demande du lot, portant l'action (DMND_ID_ACTRC), parametres « NumRelance=1;
///     NatureDiligence=SDBE;IdDiligenceRcs=<id> » (l. 207-209) ; et UNE demande du lot, « Relances du groupe <groupe de la
///     nature> - n occurence(s) » (l. 225-226 ; le groupe : NATURE_DILIGENCE.R_NATUREDILI_ID_NDILGRP -> NATURE_DILIGENCE_GROUPE),
///     validee ;
///   - v2.DEMANDE_EDITION : le courrier, si le reglage CodeParamEdition de la relance 1 designe un parametre d'edition de la base
///     (RelancesRsurv.CourrierAsync ; sans lui, RIG v2 ne cree aucun courrier, l. 365 -- la V3 non plus, et le dit).
/// Traces : famille « dossier », « a cree », la relance 1 du dossier.
///
/// COMPLETE AU LOT 7 DU PLAN-0b5d53ce (03/12/2026) :
///   - LES LIGNES DECOCHEES : RIG v2 cree a une ligne de sa recherche que l'agent DECOCHE une diligence directement close « 8 » (clos non
///     regularise), avec sa relance et sa demande, SANS courrier ni envoi EDI (l. 159-166, 196-198 ; GenererLesEditionsRelance :366-369).
///     La liste de la V3 n'envoie que les lignes cochees : « Écarter sans courrier » joue cette branche sur les lignes cochees pour ce
///     geste -- memes ecritures, etat « 8 », aucun courrier ; et depuis RIG v2 du 02/12/2026 (relu au lot 49 du plan-0b5d53ce) : la demande
///     prefixee « Non relancé - » (PROC_RSURV.cs:38, :676) et TERMINEE, pas validee (_ValiderLesRelances, :340), hors de la liste Word des
///     dossiers relances (:700-702) ;
///   - LA VALEUR ATTENDUE (DLGRC_VALEUR_ATTENDUE = InfosCourrier, l. 189-191) : RIG v2 ne la calcule que pour les natures SADIRPM, SDENODI,
///     SFORMDIR et SPERT (NatureDiligenceRecherche, RigMetier Surveillances\NatureDiligence.cs:325-376) ; pour SDBE elle reste vide et
///     n'est pas ecrite -- la V3 n'ecrit rien non plus ;
///   - L'ADRESSE ET LE PREMIER DIRIGEANT du courrier (l. 383-405) : DestinataireDossierV2.cs (etablissement referent, premier dirigeant
///     personne physique a la meme adresse ; reglage DestinataireRelance « D » : au premier dirigeant), et le numero de gestion en
///     libelle source (l. 357) ;
///   - LA LISTE DES DOSSIERS RELANCES (_AjouterLigneListeEditee, CreateDemandeEditionListeDossierRcs, l. 289-318, 459-500) : si le reglage
///     EditionListAspose vaut « 1 », la demande d'edition Word du parametre CodeParamEditionListAspose (LRNRBE_1_LIST_IMP dans RIG_DEV) sur
///     la demande du lot, libelle source « SDBE. n occurence(s) », non imprimee (EditionsV2.DemandeEditionWordAsync) ; un parametre absent
///     de la base : pas de liste, comme RIG v2 (« if (paramEdition != null) »).
/// LA LISTE (lot 18 du plan-0b5d53ce, 04/12/2026) : le XML de la fusion Word (DossierRcsAspose : NumGestion, Denomination, DateImmat, une
/// ligne par dossier relance) est range dans la GED par RelancesRsurv.ListeDossiersAsync (EditionsV2.FluxAsync), comme la liste SDCA ; la
/// demande d'edition part phase I, FUSION_ASPOSE, non imprimee (CreateDemandeEditionListeDossierRcs, PROC_RSURV.cs:818-870).
/// L'ARRIVEE ET LA LIGNE DE RAPPORT de chaque demande (Demande.CreateDemande, Demande.cs:479-517) : RelancesRsurv.DemandeAsync les pose
/// (CreationV2.EnregistrerDemandeAsync : arrivee AUT au numero ARRD du jour, ligne 1 close a l'etat V) ; le banc les relit et les compare a RIG_DEV.
/// LES LIGNES (lot 18) : une ligne refusee passe en rouge (IssueGeste.Ligne) et n'empeche pas les autres ; les dossiers valides sont ecrits
/// dans la meme transaction, et le lot (« - n occurence(s) ») et la liste ne comptent que ceux-la.
/// HORS DE CE LOT (a reprendre au lot 31, « Surveillances 2/2 ») : la relance 2 des natures de divergence BE (PROC_RSURV, branche
/// IsSurveillanceDivergenceBe, PROC_RSURV.cs:150-203). Quand elle cree la divergence d'un BE a supprimer, RIG v2 pose une regeneration FORCEE
/// du Kbis (DossierRCS.GenererKBisXml, FORCE=1 et NumDemande, :2838-2852). Cette relance n'existe pas dans la V3 ; le message forcé n'est
/// pas encore fabrique (MessagesBatchV2.EnfilerKbisAsync ne pose que la forme sans forcage).
/// </summary>
internal sealed class EcrivainRelancesBeneficiaires : IEcrivainEcran
{
    public string Procedure => "PROC_DBE_RELANCE";
    public string Ecran => "Relances bénéficiaires";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur (Surveiller.cs), au mot pres.</summary>
    internal const string Generer = "Générer les courriers de relance", Ecarter = "Écarter sans courrier";

    private const string Nature = "SDBE";

    /// <summary>Le prefixe du nom de la demande d'une ligne decochee (PROC_RSURV._PREFIXE_NOM_RELANCE_ECARTEE, PROC_RSURV.cs:38 du 02/12/2026).</summary>
    internal const string PrefixeEcartee = "Non relancé - ";

    // Le dossier coche, s'il est encore a relancer (la regle du lecteur).
    private const string Dossier = $"""
        SELECT s.Id, s.NumeroGestion, s.Siren, s.DateImmatriculation, e.Civilite, e.Denomination,
               CASE WHEN {DossierARelancerSql} THEN 1 ELSE 0 END AS ARelancer
        FROM rec.DossierRcs AS s
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        WHERE s.Id = @id
        """;

    // La diligence d'une ligne qui n'est pas un dossier a relancer : son dossier, pour le message du refus.
    private const string Diligence = """
        SELECT s.NumeroGestion, s.Siren, e.Denomination
        FROM v2.DILIGENCE_RCS AS g
        JOIN rec.ActionRegistre AS a ON a.Id = g.DLGRC_ID_ACTRC
        JOIN rec.DossierRcs AS s ON s.Id = a.IdDossier
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        WHERE g.DLGRC_ID_DLGRC = @id AND g.DLGRC_NATURE_DILIGENCE = 'SDBE'
        """;

    /// <summary>Le dossier a relancer : son nom a l'ecran, et la designation de RIG v2 (civilite et denomination,
    /// DossierRCS.DesignationShortAvecCivilite) pour la demande et le courrier.</summary>
    private sealed record Ligne(int IdDossier, string NumeroGestion, string Nom, string Designation, DateTime? Immatriculation);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is { Length: > 0 } nom && nom != Generer && nom != Ecarter)
            return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ecarter = geste.Demande.Nom == Ecarter;
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune relance cochée : rien n'est relancé.");
        // 1. Le volume (DoVerifier).
        if (ids.Length > EcrivainRelancesComptesAnnuels.RelancesMax) return IssueGeste.Refuser(EcrivainRelancesComptesAnnuels.MessageVolume);
        var jour = geste.Maintenant.Date;

        // fix-ok: lot 18 (04/12/2026), cause mesuree en lisant l'ancien JouerAsync : « if (refus.Count > 0) return IssueGeste.Refuser(...) » rendait
        // le refus de TOUTE la liste des qu'une ligne etait refusee (rien d'ecrit pour les autres) ; PROC_DBE_RELANCE.gestes bloc 2 le fixait.
        // 2. Chaque ligne : un dossier encore a relancer. Une ligne refusee passe en rouge et n'empeche pas les autres (lot 18 du
        //    plan-0b5d53ce, comme la route /lots) : les dossiers valides s'ecrivent dans la meme transaction ; le lot n'en compte que ceux-la.
        var lignes = new List<Ligne>();
        var refus = new List<ChampEnErreur>();
        foreach (var id in ids)
        {
            var (ligne, motif) = await LigneAsync(geste, id, jour, ct);
            if (ligne is null) refus.Add(IssueGeste.Ligne(id, motif!));
            else lignes.Add(ligne);
        }
        if (lignes.Count == 0) return IssueGeste.Refuser([.. refus]);
        var ecrit = await EcrireAsync(geste, lignes, ecarter, jour, ct);
        return ecrit switch
        {
            IssueGeste.Fait fait when refus.Count > 0 => fait with { Erreurs = [.. refus], Message = $"{fait.Message} {Ecartees(refus.Count)}" },
            IssueGeste.Refus r => IssueGeste.Refuser(r.Motif, [.. refus, .. r.Erreurs]),
            _ => ecrit,
        };
    }

    /// <summary>Ce que l'ecran dit des lignes refusees, a cote de celles qui sont ecrites.</summary>
    private static string Ecartees(int n) => n > 1
        ? $"{n} lignes refusées en rouge : rien n'est écrit pour elles."
        : "1 ligne refusée en rouge : rien n'est écrit pour elle.";

    /// <summary>La ligne <paramref name="id"/> si elle est encore un dossier a relancer (la regle du lecteur), sinon le motif de son refus.</summary>
    private static async Task<(Ligne? Ligne, string? Motif)> LigneAsync(GesteEnCours geste, string id, DateTime jour, CancellationToken ct)
    {
        {
            if (!id.StartsWith(PrefixeDossier, StringComparison.Ordinal))
            {
                // Une diligence : deja relancee (ou en cours) -- RIG v2 n'a qu'une relance SDBE.
                if (int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var idDiligence))
                    await using (var r = await geste.LireAsync(Diligence, ct, new SqlParameter("@id", idDiligence)))
                        if (await r.ReadAsync(ct))
                            return (null, $"{FormeRelance.NomDossier(r)} : aucune relance n'est due (RIG v2 ne relance que les dossiers sans relance des bénéficiaires en cours).");
                return (null, $"Relance introuvable dans la base du greffe ({id}).");
            }
            if (!int.TryParse(id[PrefixeDossier.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var idDossier))
                return (null, $"Relance introuvable dans la base du greffe ({id}).");
            Ligne? l = null;
            var aRelancer = false;
            await using (var r = await geste.LireAsync(Dossier, ct, new SqlParameter("@id", idDossier), Jour(jour)))
                if (await r.ReadAsync(ct))
                {
                    // DossierRCS.DesignationShortAvecCivilite (DossierRCS.cs:628) : la designation de l'inscrit PM SANS civilite (InscritPM.Designation,
                    // la denomination d'usage) ; la civilite ne precede que le nom d'une personne physique -- lot 49 du plan-0b5d53ce : la V3
                    // ecrivait « PM <denomination> » (RIG_DEV : « Relance 1 SDBE : SCI LES CLEFS DE LA CROIX ROUSSE », D2406415759).
                    var civilite = FormeLigne.Texte(r, "Civilite") is var c && c != "PM" ? c : "";
                    l = new Ligne(idDossier, FormeLigne.Texte(r, "NumeroGestion"), FormeRelance.NomDossier(r),
                                  string.Join(' ', new[] { civilite, FormeLigne.Texte(r, "Denomination") }.Where(x => x.Length > 0)),
                                  r["DateImmatriculation"] is DateTime immatriculation ? immatriculation : null);
                    aRelancer = r["ARelancer"] is int a && a == 1;
                }
            if (l is null) return (null, $"Relance introuvable dans la base du greffe ({id}).");
            if (!aRelancer)
                return (null, $"{l.Nom} : aucune relance n'est due (le dossier n'est plus dans la recherche des bénéficiaires à relancer).");
            return (l, null);
        }
    }

    private async Task<IssueGeste> EcrireAsync(GesteEnCours geste, List<Ligne> lignes, bool ecarter, DateTime jour, CancellationToken ct)
    {
        // La demande du lot (PROC_RSURV.cs:225-226), validee avec ses filles (l. 245-247).
        var lot = await RelancesRsurv.DemandeAsync(geste, null, $"Relances du groupe {await RelancesRsurv.GroupeAsync(geste, Nature, ct)} - {lignes.Count} occurence(s)",
                                                   null, null, null, null, ct);
        if (lot.Refus is not null) return IssueGeste.Refuser(lot.Refus);

        var reglages = await RelancesRsurv.ReglagesAsync(geste, Nature, 1, ct);
        var limite = RelancesRsurv.Limite(reglages.Delai, jour);
        // Une ligne ecartee n'a ni courrier ni envoi EDI (l. 160-161, 196-198).
        var envoiEdi = !ecarter && await ParametreAsync(geste, "EnvoiEdi", ct) == "1";
        var auPremierDirigeant = await ParametreAsync(geste, "DestinataireRelance", ct, 1) == "D";
        var traces = new List<TraceGeste>();
        var courriers = new List<string>();
        var listees = 0;
        var listeLignes = new List<RelancesRsurv.LigneListe>();
        var diligences = new List<string>();
        foreach (var l in lignes)
        {
            var (arrivee, refusArrivee) = await CreationV2.NumeroAsync(geste, "RA1", jour.Year, ct);
            if (arrivee is null) return IssueGeste.Refuser(refusArrivee!);
            var action = await geste.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = l.IdDossier, ["NumeroArrivee"] = arrivee, ["DateArrivee"] = jour, ["CodeProcessus"] = Nature,
                ["EtatInfo"] = "1", ["EtatAction"] = "2", ["SurNotification"] = false,
            }, ct);
            var diligence = new Dictionary<string, object?>
            {
                ["DLGRC_ID_ACTRC"] = action, ["DLGRC_ORIGINE_INFO"] = "G", ["DLGRC_NATURE_DILIGENCE"] = Nature, ["DLGRC_MOTIF_DILIGENCE"] = "NP",
                ["DLGRC_ETAT_DILIGENCE"] = ecarter ? "8" : "1", ["DLGRC_ETAT_RELANCE"] = "2",
            };
            if (envoiEdi) diligence["DLGRC_ETAT_EDI"] = "1";
            var idDiligence = await geste.InsererAsync("v2.DILIGENCE_RCS", "DLGRC_ID_DLGRC", diligence, ct);
            await geste.InsererAsync("v2.RELANCE_RCS", "RLCRC_ID_RLCRC", new Dictionary<string, object?>
            {
                ["RLCRC_ID_DLGRC"] = idDiligence, ["RLCRC_NUM_ORDRE"] = (short)1, ["RLCRC_AUTEUR"] = "3", ["RLCRC_INTERVENANT"] = "1",
                ["RLCRC_DATE_RELANCE"] = jour, ["RLCRC_TYPE_RELANCE"] = reglages.Type, ["RLCRC_DATE_LIMITE"] = limite, ["RLCRC_FACTURE"] = false,
            }, ct);

            var parametres = $"NumRelance=1;NatureDiligence={Nature};IdDiligenceRcs={idDiligence}";
            // Une ligne ecartee garde sa demande, prefixee « Non relancé - » et terminee (T), pas validee (PROC_RSURV.cs:676, :340 du 02/12/2026).
            var fille = await RelancesRsurv.DemandeAsync(geste, l.IdDossier, $"{(ecarter ? PrefixeEcartee : "")}Relance 1 {Nature} : {l.Designation}",
                                                         l.NumeroGestion, lot.Id, parametres, action, ct, etat: ecarter ? "T" : "V");
            if (fille.Refus is not null) return IssueGeste.Refuser(fille.Refus);
            string? courrier = null;
            if (!ecarter)
            {
                // Le destinataire (l. 383-405) : designation, premier dirigeant et adresse de l'etablissement referent ; le numero de gestion
                // en libelle source (l. 357).
                var destinataire = await DestinataireDossierV2.DestinataireAsync(geste, l.IdDossier, l.Designation, auPremierDirigeant, ct);
                courrier = await RelancesRsurv.CourrierAsync(geste, fille.Id!.Value, l.IdDossier, destinataire.Designation, Nature, reglages, ct);
                if (courrier is not null)
                {
                    courriers.Add(courrier);
                    await DestinataireAsync(geste, fille.Id!.Value, destinataire, l.NumeroGestion, ct);
                }
            }
            // La liste ne porte que les dossiers dont le courrier est cree : une ligne decochee n'y est pas (PROC_RSURV.cs:700-702, :796-798 ; seule
            // la nature S123-125 liste toutes les lignes, :694-698).
            if (courrier is not null)
            {
                listees++;
                listeLignes.Add(new RelancesRsurv.LigneListe(l.NumeroGestion, l.Designation, null, null, l.Immatriculation));
            }
            diligences.Add(idDiligence.ToString(CultureInfo.InvariantCulture));
            traces.Add(new TraceGeste("dossier", $"le dossier {l.NumeroGestion}", l.IdDossier.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new Dictionary<string, string>
                {
                    ["Relance"] = $"relance 1 des bénéficiaires du {FormeLigne.Date(jour)}{(limite is { } d ? $", limite {FormeLigne.Date(d)}" : "")}",
                    ["Diligence"] = $"{idDiligence.ToString(CultureInfo.InvariantCulture)}{(ecarter ? " (close, écartée sans courrier)" : "")}",
                    ["Arrivee"] = arrivee, ["Demande"] = fille.Numero!,
                    ["Courrier"] = ecarter ? "aucun : ligne écartée" : courrier ?? "aucun : pas de paramètre d'édition",
                }));
        }

        // La liste des dossiers relances (l. 289-318, 459-500), sur la demande du lot : RelancesRsurv.ListeDossiersAsync compose le XML de la
        // fusion (une ligne par dossier ECRIT) et le range dans la GED ; sans parametre de liste, rien (RIG v2 : « if (paramEdition != null) »).
        var (liste, refusListe) = listeLignes.Count == 0 ? (null, null)
            : await RelancesRsurv.ListeDossiersAsync(geste, lot.Id!.Value, lot.Numero!, Nature, 1, listeLignes, ct);
        if (refusListe is not null) return IssueGeste.Refuser(refusListe);
        if (liste is not null)
            traces.Add(new TraceGeste("demande", $"la liste des {listees} dossier(s) relancé(s)", lot.Id!.Value.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Demande = lot.Numero, Liste = liste }));

        var message = ecarter
            ? $"{lignes.Count} dossier{(lignes.Count > 1 ? "s" : "")} écarté{(lignes.Count > 1 ? "s" : "")} sans courrier : diligence close (8), relance enregistrée, demande « {PrefixeEcartee}… » terminée."
            : EcrivainRelancesComptesAnnuels.Message(lignes.Select(_ => 1), courriers);
        if (liste is not null) message += $" Liste des dossiers relancés dans la file des éditions ({liste}).";
        return IssueGeste.Ecrit(message, [.. diligences], [.. traces]);
    }

    /// <summary>Le destinataire du courrier (l. 383-405) et le numero de gestion en libelle source (l. 357), sur la demande d'edition que
    /// RelancesRsurv.CourrierAsync vient d'ecrire pour la demande fille <paramref name="idFille"/>.</summary>
    private static async Task DestinataireAsync(GesteEnCours geste, int idFille, DestinataireDossierV2.Destinataire d, string numeroGestion, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        var affectations = new List<string>();
        if (colonnes.Contains("DMNED_DESIGNATION_DESTINATAIRE")) affectations.Add("DMNED_DESIGNATION_DESTINATAIRE = @designation");
        if (colonnes.Contains("DMNED_BLOC_ADRESSE_DESTINATAIRE")) affectations.Add("DMNED_BLOC_ADRESSE_DESTINATAIRE = @bloc");
        if (colonnes.Contains("DMNED_LIBELLE_SOURCE")) affectations.Add("DMNED_LIBELLE_SOURCE = @source");
        if (affectations.Count == 0) return;
        await geste.EcrireAsync($"UPDATE v2.DEMANDE_EDITION SET {string.Join(", ", affectations)} WHERE DMNED_ID_DMND = @fille", ct,
            new SqlParameter("@designation", d.Designation), new SqlParameter("@bloc", d.Bloc), new SqlParameter("@source", numeroGestion),
            new SqlParameter("@fille", idFille));
    }

    private static SqlParameter Jour(DateTime jour) => new("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = jour };

    /// <summary>Un reglage de la nature SDBE (NATURE_DILIGENCE_PARAM, processus RSURV ; <paramref name="relance"/> : celui de ce numero de
    /// relance, sinon celui sans numero) : EnvoiEdi (l. 193), DestinataireRelance (:398), EditionListAspose et CodeParamEditionListAspose
    /// (:290, :486). Null sans reglage.</summary>
    private static async Task<string?> ParametreAsync(GesteEnCours geste, string code, CancellationToken ct, int? relance = null)
        => await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.NATURE_DILIGENCE_PARAM')", ct) is not DBNull and not null
           && await RelancesRsurv.Scalaire(geste, $"""
               SELECT TOP (1) NADIP_VALEUR_PARAM FROM v2.NATURE_DILIGENCE_PARAM
               WHERE NADIP_NATURE_DILIGENCE = @nature AND NADIP_CODE_PROCESSUS = 'RSURV' AND NADIP_CODE_PARAM = @code
                     AND {(relance is null ? "NADIP_NUM_ORDRE IS NULL" : "(NADIP_NUM_ORDRE = @num OR NADIP_NUM_ORDRE IS NULL) ORDER BY CASE WHEN NADIP_NUM_ORDRE IS NULL THEN 1 ELSE 0 END")}
               """, ct, new SqlParameter("@nature", Nature), new SqlParameter("@code", code), new SqlParameter("@num", relance ?? 0)) is string v
            ? v.Trim() : null;
}
