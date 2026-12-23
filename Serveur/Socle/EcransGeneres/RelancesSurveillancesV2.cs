using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA RELANCE DES SURVEILLANCES (PROC_RSURV) : ce que le moteur ecrit pour les dossiers choisis, partage par l'ecran « Relances des surveillances »
/// (EcrivainRelancesSurveillances) et par la console (EcrivainConsoleSurveillances). Ecrit au lot 43 du plan-0b5d53ce dans la console ; sorti ici et complete au lot 10 du
/// plan-9ec7f16d (23/12/2026) : relance en recommande, relance sur la divergence, ligne ecartee. Les lignes de RIG v2 : PROC_RSURV.cs au 17/12/2026.
///
/// PAR LOT (un par groupe de surveillances) : la demande « Relances du groupe <libelle> - n occurence(s) » (Sauvegarder, fin). PAR DOSSIER ET SURVEILLANCE :
///   - SANS EXERCICE NI DIVERGENCE : l'action de la nature, la diligence (origine « G », motif « NP », en cours « 1 », etat relance « 2 », etat EDI « 1 » au reglage EnvoiEdi,
///     valeur attendue = InfosCourrier : SPERT et les surveillances d'Infogreffe), la relance N (auteur « 3 », intervenant « 1 », type et date limite des reglages) ;
///   - DIVERGENCE (SDIVBE47, SDIVBE47-1, SDIVBE48), la relance 2, la premiere ayant ete faite au signalement : la relance 2 s'ajoute a la diligence en cours -- celle de la
///     divergence, sinon la premiere de la nature --, SANS date limite (RIG v2 ne la calcule que dans la branche precedente), et l'etat relance passe a « 4 » ; aucune diligence en
///     cours : la ligne est ignoree et le message le dit ;
///   - la demande RSURV validee, fille du lot, « Relance N <nature> : <designation> », qui porte l'action et « NumRelance=N;NatureDiligence=...;IdDiligenceRcs=... » ;
///   - le courrier du reglage CodeParamEdition, au dossier ou a son premier dirigeant (DestinataireRelance « D ») ; pour une divergence, sa source est la DIVERGENCE ;
///   - EN RECOMMANDE (TypeRelance « A ») : le courrier part en recommande (DMNED_MODE_ENVOI 64). A la plieuse (file « AMI... », les 97 relances de 2026), il porte lui-meme son
///     numero « EDT... » ; imprime au greffe, l'imprime de La Poste (JLRAR, « Imprimé LR La Poste - Dossier ..., surveillance ... ») recoit le numero de recommande (LRAR_INFOS) ;
///   - UNE LIGNE ECARTEE (S123-125 seulement, _GetLignesDecochees) : la diligence est close (« 8 »), la demande « Non relancé - Relance ... » est terminee (« T »), sans courrier.
/// Et la liste Word des dossiers relances de chaque nature, sur la demande du lot (RelancesRsurv.ListeDossiersAsync).
/// </summary>
internal static class RelancesSurveillancesV2
{
    /// <summary>Les dossiers a relancer d'une surveillance ; <paramref name="Ecartes"/> : ses lignes ecartees, tracees sans courrier.</summary>
    internal sealed record ParNature(RechercheSurveillancesV2.Nature Nature, int Relance, IReadOnlyList<RechercheSurveillancesV2.Trouve> Dossiers,
                                     IReadOnlyList<RechercheSurveillancesV2.Trouve>? Ecartes = null);

    /// <summary>La seule surveillance dont RIG v2 trace les lignes decochees (_GetLignesDecochees : S123_125).</summary>
    internal static bool TraceLesEcartes(string nature) => nature == "S123-125";

    /// <summary>La relance SDEADBE cree en plus une divergence, son detail et un evenement DBEN (Sauvegarder) : aucune depuis 2025 dans RIG_DEV, non reprise.</summary>
    internal static string? NonReprise(string nature) => nature == "SDEADBE"
        ? "La relance SDEADBE crée une divergence sur le bénéficiaire décédé : elle n'est pas encore reprise dans RIG v3 (aucune depuis 2025). Rien n'est écrit pour elle : décochez la ligne." : null;

    /// <summary>Les relances d'un groupe de surveillances (en tete), dans la transaction du geste.</summary>
    internal static async Task<IssueGeste> RelancerAsync(GesteEnCours geste, string libelleGroupe, IReadOnlyList<ParNature> natures, CancellationToken ct)
    {
        var jour = geste.Maintenant.Date;
        // Avant toute ecriture : la diligence de chaque divergence relancee ; un dossier qui n'en a pas est ignore, et dit.
        var avertissements = new List<string>();
        var aRelancer = new List<(ParNature N, List<(RechercheSurveillancesV2.Trouve D, Divergence? Div, bool Coche)> Dossiers)>();
        foreach (var n in natures)
        {
            var dossiers = new List<(RechercheSurveillancesV2.Trouve, Divergence?, bool)>();
            foreach (var d in n.Dossiers)
            {
                if (!n.Nature.DivergenceBe) { dossiers.Add((d, null, true)); continue; }
                var (divergence, motif) = await DivergenceAsync(geste, d, n.Nature.Code, ct);
                if (divergence is null) avertissements.Add(motif!);
                else dossiers.Add((d, divergence, true));
            }
            dossiers.AddRange((n.Ecartes ?? []).Select(d => (d, (Divergence?)null, false)));
            aRelancer.Add((n, dossiers));
        }
        var occurences = aRelancer.Sum(t => t.Dossiers.Count);
        if (occurences == 0) return IssueGeste.Refuser(string.Join(" ", avertissements.DefaultIfEmpty("Aucun dossier à relancer.")) + " Rien n'est enregistré.");
        var lot = await RelancesRsurv.DemandeAsync(geste, null, $"Relances du groupe {libelleGroupe} - {occurences} occurence(s)", null, null, null, null, ct);
        if (lot.Refus is not null) return IssueGeste.Refuser(lot.Refus);

        var traces = new List<TraceGeste>();
        var parNature = new List<string>();
        foreach (var (n, dossiers) in aRelancer)
        {
            var (nature, relance) = (n.Nature.Code, n.Relance);
            var reglages = await RelancesRsurv.ReglagesAsync(geste, nature, relance, ct);
            var limite = n.Nature.DivergenceBe ? null : RelancesRsurv.Limite(reglages.Delai, jour);
            var envoiEdi = n.Nature.ParProcessus("EnvoiEdi", RechercheSurveillancesV2.Relance)?.Trim() == "1";
            var courriers = new List<string>();
            var lignesListe = new List<RelancesRsurv.LigneListe>();
            foreach (var (d, divergence, coche) in dossiers)
            {
                // Le dossier : sa designation (DesignationShortAvecCivilite, demande et courrier) et son immatriculation (liste).
                var fiche = await FormaliteOfficeV2.DossierAsync(geste, d.IdDossier, ct);
                string numero = fiche?.Numero ?? d.NumeroGestion, designation = fiche?.AvecCivilite ?? "";
                var immatriculation = await ImmatriculationAsync(geste, d.IdDossier, ct);
                int action, idDiligence;
                string? arrivee = null, valeurAttendue = null;
                if (divergence is not null)
                {
                    (action, idDiligence) = (divergence.IdAction, divergence.IdDiligence);
                    await geste.EcrireAsync($"UPDATE rcs.Diligence SET EtatRelance = '4'{(envoiEdi ? ", EtatEdi = '1'" : "")} WHERE Id = @g", ct, new SqlParameter("@g", idDiligence));
                }
                else
                {
                    var (attribuee, refusArrivee) = await CreationV2.NumeroAsync(geste, "RA1", jour.Year, ct);
                    if (attribuee is null) return IssueGeste.Refuser(refusArrivee!);
                    arrivee = attribuee;
                    action = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
                    {
                        ["IdDossier"] = d.IdDossier, ["NumeroArrivee"] = arrivee, ["DateArrivee"] = jour, ["CodeProcessus"] = nature, ["EtatAction"] = "2",
                    }, ct);
                    var valeurs = new Dictionary<string, object?>
                    {
                        ["IdActionRcs"] = action, ["OrigineInformation"] = "G", ["NatureDiligence"] = nature, ["MotifDiligence"] = "NP",
                        ["EtatDiligence"] = coche ? "1" : "8", ["EtatRelance"] = "2",
                    };
                    if (envoiEdi && coche) valeurs["EtatEdi"] = "1";
                    if (nature == "SPERT" && d.IdExercice1 is { } n1 && d.IdExercice2 is { } n2)
                        valeurs["ValeurAttendue"] = valeurAttendue = await RechercheSurveillancesV2.InfosCourrierSpertAsync(geste, n1, n2, ct);
                    else if (d.InfosCourrier.Length > 0) valeurs["ValeurAttendue"] = valeurAttendue = d.InfosCourrier;
                    idDiligence = await geste.InsererAsync("rcs.Diligence", "Id", valeurs, ct);
                }
                await geste.InsererAsync("rcs.Relance", "Id", new Dictionary<string, object?>
                {
                    ["IdDiligence"] = idDiligence, ["NumeroOrdre"] = (short)relance, ["Auteur"] = "3", ["Intervenant"] = "1",
                    ["DateRelance"] = jour, ["TypeRelance"] = reglages.Type, ["DateLimite"] = limite, ["EstFacturee"] = false,
                }, ct);

                // La demande du dossier, et son courrier.
                var fille = await RelancesRsurv.DemandeAsync(geste, d.IdDossier, $"{(coche ? "" : "Non relancé - ")}Relance {relance} {nature} : {designation}", numero, lot.Id,
                    $"NumRelance={relance};NatureDiligence={nature};IdDiligenceRcs={idDiligence}", action, ct, etat: coche ? "V" : "T");
                if (fille.Refus is not null) return IssueGeste.Refuser(fille.Refus);
                string? courrier = null, recommande = null;
                if (coche)
                {
                    var destinataire = await DestinataireDossierV2.DestinataireAsync(geste, d.IdDossier, designation, reglages.Destinataire == "D", ct);
                    courrier = await RelancesRsurv.CourrierAsync(geste, fille.Id!.Value, d.IdDossier, destinataire.Designation, nature, reglages, ct);
                    if (courrier is not null)
                    {
                        courriers.Add(courrier);
                        var plieuse = reglages.File?.StartsWith("AMI", StringComparison.OrdinalIgnoreCase) == true;
                        await CompleterCourrierAsync(geste, fille.Id!.Value, destinataire, divergence?.IdDivergence, reglages.Type == "A", ct);
                        if (reglages.Type == "A") recommande = plieuse ? await RecommandeDePlieuseAsync(geste, fille.Id!.Value, ct) : await ImprimeRecommandeAsync(geste, fille.Id!.Value, d.IdDossier, destinataire, numero, nature, reglages.File, divergence?.IdDivergence, ct);
                    }
                }
                if (courrier is not null || TraceLesEcartes(nature)) lignesListe.Add(new RelancesRsurv.LigneListe(numero, designation, null, null, immatriculation));
                var details = new Dictionary<string, string>
                {
                    ["Relance"] = $"relance {relance} {nature} du {FormeLigne.Date(jour)}{(limite is { } l ? $", limite {FormeLigne.Date(l)}" : "")}",
                    ["Diligence"] = idDiligence.ToString(CultureInfo.InvariantCulture), ["Arrivee"] = arrivee ?? "celle de la divergence", ["Demande"] = fille.Numero!,
                    ["Courrier"] = courrier ?? (coche ? "aucun : pas de paramètre d'édition" : "aucun : ligne écartée"),
                };
                if (recommande is not null) details["Recommande"] = recommande;
                if (valeurAttendue is not null) details["Valeur attendue"] = valeurAttendue;
                traces.Add(new TraceGeste("dossier", $"le dossier {numero}", d.IdDossier.ToString(CultureInfo.InvariantCulture), "a cree", null, details));
            }
            // La liste Word des dossiers relances de la nature, sur la demande du lot.
            var (liste, refusListe) = await RelancesRsurv.ListeDossiersAsync(geste, lot.Id!.Value, lot.Numero!, nature, relance, lignesListe, ct);
            if (refusListe is not null) return IssueGeste.Refuser(refusListe);
            if (liste is not null)
                traces.Add(new TraceGeste("demande", $"la liste des {lignesListe.Count} dossier(s) relancé(s) {nature}", lot.Id!.Value.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new { Demande = lot.Numero, Liste = liste }));
            var faits = dossiers.Count(x => x.Coche);
            var ecartes = dossiers.Count - faits;
            parNature.Add($"{nature} ({dossiers.Count} dossier{(dossiers.Count > 1 ? "s" : "")}) : "
                          + (faits > 0 ? EcrivainRelancesComptesAnnuels.Message(Enumerable.Repeat(relance, faits), courriers) : "")
                          + (ecartes > 0 ? $" {ecartes} écarté{(ecartes > 1 ? "s" : "")} sans courrier." : "")
                          + (limite is { } prochain && faits > 0 ? $" Prochain passage après le {FormeLigne.Date(prochain)}." : "")
                          + (liste is not null ? $" Liste des dossiers relancés dans la file des éditions ({liste})." : ""));
        }
        var issue = (IssueGeste.Fait)IssueGeste.Ecrit($"Lot {lot.Numero} « Relances du groupe {libelleGroupe} » : {string.Join(" ", parNature)}"
            + (avertissements.Count > 0 ? " Attention : " + string.Join(" ", avertissements) : ""), [.. natures.Select(t => t.Nature.Code)], [.. traces]);
        return issue with { Avertissement = avertissements.Count > 0 };
    }

    private sealed record Divergence(int IdDivergence, int IdDiligence, int IdAction);

    /// <summary>La diligence en cours que la relance 2 complete et la divergence que son courrier cite (Sauvegarder et GenererLesEditionsRelance) : celles de la divergence
    /// trouvee, sinon la premiere diligence en cours de la nature et la divergence de son action.</summary>
    private static async Task<(Divergence? Divergence, string? Motif)> DivergenceAsync(GesteEnCours geste, RechercheSurveillancesV2.Trouve d, string nature, CancellationToken ct)
    {
        int? divergence = null;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) g.Id, a.Id AS IdAction, v.DIVER_ID_DIVER
            FROM rcs.Diligence AS g JOIN rcs.Action AS a ON a.Id = g.IdActionRcs
            LEFT JOIN v2.DIVERGENCE AS v ON v.DIVER_ID_ACTRC = a.Id
            WHERE a.IdDossier = @d AND g.NatureDiligence = @n AND g.EtatDiligence = '1' {(d.IdDivergence is null ? "" : "AND v.DIVER_ID_DIVER = @v")}
            ORDER BY g.Id, v.DIVER_ID_DIVER
            """, ct, [new SqlParameter("@d", d.IdDossier), new SqlParameter("@n", nature), .. d.IdDivergence is { } v ? new[] { new SqlParameter("@v", v) } : []]))
        {
            if (!await r.ReadAsync(ct)) return (null, $"Erreur de création de relance sur le dossier {d.NumeroGestion} : aucune diligence {nature} en cours.");
            divergence = r.IsDBNull(2) ? null : r.GetInt32(2);
            if (divergence is { } trouvee) return (new Divergence(trouvee, r.GetInt32(0), r.GetInt32(1)), null);
        }
        return (null, $"Impossible de lier l'édition de la relance {nature} du dossier {d.NumeroGestion} à la divergence : il n'est pas relancé.");
    }

    /// <summary>Le destinataire du courrier, le numero de gestion en libelle source, la divergence citee et le mode d'envoi, sur la demande d'edition que
    /// RelancesRsurv.CourrierAsync vient d'ecrire pour la demande fille (GenererLesEditionsRelance).</summary>
    private static async Task CompleterCourrierAsync(GesteEnCours geste, int idFille, DestinataireDossierV2.Destinataire d, int? idDivergence, bool recommande, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        var affectations = new List<(string Colonne, object Valeur)>
        {
            ("DMNED_DESIGNATION_DESTINATAIRE", d.Designation), ("DMNED_BLOC_ADRESSE_DESTINATAIRE", d.Bloc),
        };
        if (idDivergence is { } divergence) affectations.AddRange([("DMNED_CODE_ENTITE_SOURCE", "DIVERGENCE"), ("DMNED_VALEUR_ID_SOURCE", divergence.ToString(CultureInfo.InvariantCulture)), ("DMNED_LES_NUMEROS", DBNull.Value)]);
        if (recommande) affectations.Add(("DMNED_MODE_ENVOI", 64));
        await AffecterAsync(geste, "DMNED_ID_DMND = @cle", idFille, affectations.Where(a => colonnes.Contains(a.Colonne)).ToList(), ct);
    }

    private static async Task AffecterAsync(GesteEnCours geste, string condition, int cle, IReadOnlyList<(string Colonne, object Valeur)> affectations, CancellationToken ct)
    {
        if (affectations.Count == 0) return;
        await geste.EcrireAsync($"UPDATE v2.DEMANDE_EDITION SET {string.Join(", ", affectations.Select((a, i) => $"{a.Colonne} = @v{i}"))} WHERE {condition}", ct,
            [new SqlParameter("@cle", cle), .. affectations.Select((a, i) => new SqlParameter($"@v{i}", a.Valeur))]);
    }

    /// <summary>Le numero de recommande d'une relance que la plieuse imprime (file « AMI... ») : « EDT » et le numero de la demande d'edition sur dix chiffres, de type CIPREMIUM_LRAR
    /// (OPE_TABLOT2._CreerLRARRig) ; l'imprime de La Poste, lui, n'est pas garde (« edition.IsImprimeLRAR && edition.IsFileAMI », OPE_TABLOT2.cs:422). LrarEnvoi reprend ce numero.</summary>
    private static async Task<string?> RecommandeDePlieuseAsync(GesteEnCours geste, int idFille, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.LRAR_INFOS", ct);
        if (colonnes.Count == 0) return null;
        var id = Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT MAX(DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @f", ct, new SqlParameter("@f", idFille)), CultureInfo.InvariantCulture);
        var numero = $"EDT{id:D10}";
        var citation = colonnes.Contains("LRARI_SLN_CITATION");
        await geste.EcrireAsync($"INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE{(citation ? ", LRARI_SLN_CITATION" : "")}) VALUES (@n, 'CIPREMIUM_LRAR'{(citation ? ", 0" : "")})", ct, new SqlParameter("@n", numero));
        await AffecterAsync(geste, "DMNED_ID_DMNED = @cle", id, [("DMNED_NUM_LRAR", numero)], ct);
        return numero;
    }

    /// <summary>L'imprime LR de La Poste d'une relance en recommande (parametre JLRAR) et son numero de recommande ; null si la base n'a pas ce parametre.</summary>
    private static async Task<string?> ImprimeRecommandeAsync(GesteEnCours geste, int idFille, int idDossier, DestinataireDossierV2.Destinataire d, string numero, string nature, string? file,
        int? idDivergence, CancellationToken ct)
    {
        var parametre = await EditionsV2.ParametreAsync(geste, "JLRAR", ct);
        if (parametre is null || await RelancesRsurv.EditionAsync(geste, idFille, "JLRAR", "", "DOSSIER_RCS", idDossier.ToString(CultureInfo.InvariantCulture), file, d.Designation, ct, d.Bloc) is null) return null;
        var id = Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT MAX(DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @f", ct, new SqlParameter("@f", idFille)), CultureInfo.InvariantCulture);
        var lrar = await EditionsRcsV2.NumeroLrarAsync(geste, ct);
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        var affectations = new List<(string Colonne, object Valeur)> { ("DMNED_LIBELLE_DOCUMENT", $"Imprimé LR La Poste - Dossier {numero}, surveillance {nature}") };
        if (await RelancesRsurv.Scalaire(geste, "SELECT PRMED_IMPRESSION FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = 'JLRAR'", ct) is bool impression) affectations.Add(("DMNED_IMPRESSION", impression));
        if (idDivergence is { } divergence) affectations.AddRange([("DMNED_CODE_ENTITE_SOURCE", "DIVERGENCE"), ("DMNED_VALEUR_ID_SOURCE", divergence.ToString(CultureInfo.InvariantCulture))]);
        if (lrar is not null) affectations.Add(("DMNED_NUM_LRAR", lrar));
        await AffecterAsync(geste, "DMNED_ID_DMNED = @cle", id, affectations.Where(a => colonnes.Contains(a.Colonne)).ToList(), ct);
        return lrar;
    }

    internal static async Task<DateTime?> ImmatriculationAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, "SELECT DateImmatriculation FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", idDossier)) as DateTime?;
}
