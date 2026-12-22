using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurInjonctionsBeneficiaires;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Injonctions beneficiaires » (PROC_DBE_INJ) : « Générer les injonctions » enjoint les entreprises cochees (lignes « A enjoindre »
/// du groupe « Relance restee sans effet », Id = la diligence SDBE), avec le cabinet et la decision saisis. Mode d'emploi :
/// EcrivainEcran.cs ; la liste : LecteurInjonctionsBeneficiaires.cs ; le moteur (ce qui s'ecrit, ce qui n'est pas repris) :
/// InjonctionsIsurv.cs. Plan « RIG v3 100 % fonctionnel », lot 8, 26/11/2026. « Facturer les ordonnances » (lot 4 du plan-2e5c5f29,
/// 22/12/2026) facture les lignes « Ordonnance à facturer » (Id « instance:<id> ») comme une MJUD facturee chacune : OrdonnancesPresidentV2.cs,
/// le geste de PROC_DCA_INJ pour la nature SDBE et sa relance d'injonction IDBE.
///
/// SOURCE (ancien RIG) : PROC_ISURV, nature SDBE -- une injonction par dossier ; la relance d'injonction IDBE s'ecrit sur la diligence
/// SDBE du dossier (CreerRelanceInjonctionDBE, DossierRCS.cs:1821-1838). La classe de la fiche proc_dbe_inj.md, PROC_IDBE, est masquee
/// du menu de RIG v2 (FORM_IDBE, PROCF_VISIBLE_DANS_MENU 0, RIG_DEV lu le 26/11/2026) et herite de PROC_SURVEILLANCE_INJ, absente des
/// sources : ISURV la remplace.
///
/// CONTROLES, dans l'ordre, avant toute ecriture (un refus n'ecrit rien) :
///   1. au moins une ligne cochee : « Aucun élément selectionné » (Verifier, PROC_ISURV.cs:221-223) ;
///   2. les reglages ISURV SDBE et l'etape « Cabinet et decision » (InjonctionsIsurv.PreparerAsync) ;
///   3. chaque ligne est une diligence SDBE dont la relance est restee sans effet, sur un dossier que la recherche ISURV retient
///      (ExclusionsIsurv : societe non cotee, forme a beneficiaires...) -- la regle du lecteur, RelanceSansEffet, relue dans
///      la transaction) : une injonction deja emise n'est pas renouvelee (le test des injonctions de la recherche ISURV,
///      NatureDiligence.parametre.cs:846-853) ;
///   4. chaque dossier a son intervenant (InjonctionsIsurv.DossierAsync).
/// IGNORER L'EXISTENCE D'UNE RELANCE (lot 7 du plan-0b5d53ce, 03/12/2026) : quand le reglage IgnorerExistenceRelance de SDBE / ISURV vaut
/// « 1 » (RIG_DEV : 1), la recherche d'injonction de RIG v2 ne demande pas de relance existante (NatureDiligence.parametre.cs:784-785 :
/// « à cause du vieux programme avant 2018 qui n'avait pas créé d'action -> diligence -> relance ») ; un dossier SANS diligence SDBE
/// (ligne « dossier:<id> » du lecteur, que la recherche ISURV retient) s'enjoint apres que RIG v2 lui a cree sa relance (PROC_ISURV.cs:670-
/// 699 ; DossierRCS.CreerRelanceDBE, RigMetier _Dossier\DossierRCS.cs:1798-1805) : une demande RDBE « Relance RBE <designation> », fille du
/// lot, sur une affaire neuve ; son action RDBE (arrivee RA1 a la date de la relance, etat info 1, etat 2) ; la diligence SDBE (G, NP, en
/// cours 1, relance 2) ; la relance 1 (auteur 3, intervenant 1, lettre simple S) datee de la validation du dernier rappel SRBE, SRBE_RAPPEL
/// ou SRBE_OLD du dossier, sinon d'un mois avant le jour, limite un mois apres ; la demande validee. Puis l'injonction, sur cette diligence.
/// Reglage absent ou autre que « 1 » : la ligne est refusee, comme la recherche de RIG v2 qui ne la proposerait pas.
/// Une ligne refusee passe en rouge (IssueGeste.Ligne, lot 1 du plan) ; rien n'est ecrit.
/// Traces : famille « affaire », « a cree », une par instance ; la relance creee, famille « dossier ».
/// </summary>
internal sealed class EcrivainInjonctionsBeneficiaires : IEcrivainEcran
{
    public string Procedure => "PROC_DBE_INJ";
    public string Ecran => "Injonctions bénéficiaires";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    private const string Nature = "SDBE";

    // La diligence cochee, son dossier, et si sa relance est restee sans effet.
    private const string Diligence = $"""
        SELECT s.Id, s.NumeroGestion, s.Siren, e.Denomination, CASE WHEN {RelanceSansEffet} THEN 1 ELSE 0 END AS AEnjoindre
        FROM rcs.Diligence AS g
        JOIN rec.ActionRegistre AS a ON a.Id = g.IdActionRcs
        JOIN rec.DossierRcs AS s ON s.Id = a.IdDossier
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        WHERE g.Id = @id AND g.NatureDiligence = 'SDBE'
        """;

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // « Facturer les ordonnances » (lot 4 du plan-2e5c5f29) : les lignes « Ordonnance à facturer », facturées comme une MJUD chacune.
        if (geste.Demande.Nom == OrdonnancesPresidentV2.Facturer) return await OrdonnancesPresidentV2.FacturerAsync(geste, Nature, "IDBE", ct);
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser(InjonctionsIsurv.AucunElement);
        var (contexte, refus) = await InjonctionsIsurv.PreparerAsync(geste, Nature, ct);
        if (contexte is null) return refus!;

        var lignes = new List<(InjonctionsIsurv.Dossier Dossier, int Diligence)>();
        var sansRelance = new List<InjonctionsIsurv.Dossier>();
        var fautives = new List<ChampEnErreur>();
        var ignorer = await IgnorerExistenceRelanceAsync(geste, ct);
        foreach (var id in ids)
        {
            if (id.StartsWith(LecteurRelancesBeneficiaires.PrefixeDossier, StringComparison.Ordinal))
            {
                var (sans, motif) = await DossierSansRelanceAsync(geste, id, ignorer, ct);
                if (sans is null) fautives.Add(IssueGeste.Ligne(id, motif!));
                else sansRelance.Add(sans);
                continue;
            }
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var idDiligence))
            {
                fautives.Add(IssueGeste.Ligne(id, $"Diligence introuvable dans la base du greffe ({id})."));
                continue;
            }
            int? idDossier = null;
            var nom = id;
            var aEnjoindre = false;
            await using (var r = await geste.LireAsync(Diligence, ct, new SqlParameter("@id", idDiligence),
                             new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = geste.Maintenant.Date }))
                if (await r.ReadAsync(ct))
                {
                    idDossier = Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture);
                    nom = FormeRelance.NomDossier(r);
                    aEnjoindre = r["AEnjoindre"] is int a && a == 1;
                }
            if (idDossier is null) { fautives.Add(IssueGeste.Ligne(id, $"Diligence introuvable dans la base du greffe ({id}).")); continue; }
            if (!aEnjoindre)
            {
                fautives.Add(IssueGeste.Ligne(id, $"{nom} : rien à enjoindre (seule une relance restée sans effet, sans injonction émise, sur un dossier que la recherche d'injonction de RIG v2 retient, s'enjoint)."));
                continue;
            }
            var (dossier, refusDossier) = await InjonctionsIsurv.DossierAsync(geste, idDossier.Value, ct);
            if (dossier is null) fautives.Add(IssueGeste.Ligne(id, refusDossier!));
            else lignes.Add((dossier, idDiligence));
        }
        if (fautives.Count > 0) return IssueGeste.Refuser([.. fautives]);

        var (lot, refusLot) = await InjonctionsIsurv.LotAsync(geste, Nature, lignes.Count + sansRelance.Count, ct);
        if (lot is null) return IssueGeste.Refuser(refusLot!);
        // La relance que RIG v2 cree d'abord au dossier sans diligence (PROC_ISURV.cs:670-699).
        var relancesCreees = new List<TraceGeste>();
        foreach (var d in sansRelance)
        {
            var (diligence, trace, refusRelance) = await CreerRelanceAsync(geste, d, lot.Value, ct);
            if (diligence is null) return IssueGeste.Refuser(refusRelance!);
            lignes.Add((d, diligence.Value));
            relancesCreees.Add(trace!);
        }
        var faites = new List<InjonctionsIsurv.Enjointe>();
        var recapitulatif = new List<string[]>();
        foreach (var (dossier, diligence) in lignes)
        {
            var (faite, refusInjonction) = await InjonctionsIsurv.EnjoindreAsync(geste, contexte, dossier, diligence, null, null, lot.Value, ct);
            if (faite is null) return IssueGeste.Refuser(refusInjonction!);
            faites.Add(faite);
            recapitulatif.Add([faite.Role, dossier.NumeroGestion, dossier.Siren ?? "", dossier.Designation, faite.NumeroFacture]);
        }
        // Le recapitulatif rendu au poste, comme SDCA (PROC_ISURV.cs:837-893 : pour les deux natures) : lot 18 du plan-0b5d53ce.
        return new IssueGeste.Fait(InjonctionsIsurv.Message(faites, lignes.Count, contexte.Saisie) +
                                   (relancesCreees.Count == 0 ? "" : $" Relance RBE créée d'abord pour {relancesCreees.Count} dossier(s) sans relance enregistrée.") +
                                   " Récapitulatif des injonctions enregistré sur le poste.",
                                   [.. relancesCreees, .. faites.Select(f => f.Trace)], [.. faites.Select(f => f.IdInstance.ToString(CultureInfo.InvariantCulture))])
        {
            Fichier = EcrivainInjonctionsComptesAnnuels.FichierRecapitulatif(geste, recapitulatif, EcrivainInjonctionsComptesAnnuels.ColonnesRecapitulatifBeneficiaires),
        };
    }

    /// <summary>Le reglage IgnorerExistenceRelance de la nature SDBE pour ISURV (NATURE_DILIGENCE_PARAM, sans numero) vaut « 1 ».</summary>
    private static async Task<bool> IgnorerExistenceRelanceAsync(GesteEnCours geste, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'rcs.ParametreNatureDiligence')", ct) is not DBNull and not null
           && await RelancesRsurv.Scalaire(geste, """
               SELECT TOP (1) Valeur FROM rcs.ParametreNatureDiligence
               WHERE NatureDiligence = 'SDBE' AND CodeProcessus = 'ISURV' AND NumeroOrdre IS NULL AND CodeParametre = 'IgnorerExistenceRelance'
               """, ct) is string v && v.Trim() == "1";

    /// <summary>La ligne « dossier:<id> » : un dossier sans diligence SDBE en cours, que la recherche ISURV retient (ExclusionsIsurv, non
    /// radie), quand le reglage le permet ; sinon le motif de son refus.</summary>
    private static async Task<(InjonctionsIsurv.Dossier? Dossier, string? Motif)> DossierSansRelanceAsync(GesteEnCours geste, string id, bool ignorer,
        CancellationToken ct)
    {
        if (!int.TryParse(id[LecteurRelancesBeneficiaires.PrefixeDossier.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var idDossier))
            return (null, $"Dossier introuvable dans la base du greffe ({id}).");
        if (!ignorer)
            return (null, "Ce dossier n'a pas de relance des bénéficiaires : le réglage IgnorerExistenceRelance de RIG v2 (SDBE, ISURV) n'autorise pas à l'enjoindre sans relance.");
        await using (var r = await geste.LireAsync($"""
            SELECT CASE WHEN s.DateRadiation IS NULL AND {LecteurInjonctionsBeneficiaires.SansDiligenceSdbe} AND {LecteurInjonctionsBeneficiaires.ExclusionsIsurv} THEN 1 ELSE 0 END
            FROM rec.DossierRcs AS s WHERE s.Id = @id
            """, ct, new SqlParameter("@id", idDossier)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"Dossier introuvable dans la base du greffe ({id}).");
            if (Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) != 1)
                return (null, "Ce dossier n'est plus à enjoindre sans relance : il a une relance des bénéficiaires en cours, une déclaration, ou la recherche d'injonction de RIG v2 l'écarte.");
        }
        var (dossier, refus) = await InjonctionsIsurv.DossierAsync(geste, idDossier, ct);
        return (dossier, refus);
    }

    /// <summary>DossierRCS.CreerRelanceDBE (DossierRCS.cs:1798-1805) par PROC_ISURV.cs:670-699 : la demande RDBE fille du lot, son action,
    /// la diligence SDBE et la relance 1 ; rend la diligence.</summary>
    private static async Task<(int? Diligence, TraceGeste? Trace, string? Refus)> CreerRelanceAsync(GesteEnCours geste, InjonctionsIsurv.Dossier d,
        int lot, CancellationToken ct)
    {
        // La date de la relance : la validation du dernier rappel SRBE (ancien traitement), sinon un mois avant le jour (:690-694).
        DateTime? rappel = null;
        await using (var r = await geste.LireAsync("""
            SELECT MAX(DMND_DATE_VALIDATION) FROM v2.DEMANDE WHERE DMND_ID_DSRCS = @d AND DMND_CODE_PROSS IN ('SRBE', 'SRBE_RAPPEL', 'SRBE_OLD')
            """, ct, new SqlParameter("@d", d.Id)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) rappel = r.GetDateTime(0);
        var date = (rappel ?? geste.Maintenant.Date.AddMonths(-1)).Date;
        var (arrivee, refusArrivee) = await CreationV2.NumeroAsync(geste, "RA1", date.Year, ct);
        if (arrivee is null) return (null, null, refusArrivee);
        var action = await geste.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
        {
            ["IdDossier"] = d.Id, ["NumeroArrivee"] = arrivee, ["DateArrivee"] = date, ["CodeProcessus"] = "RDBE",
            ["EtatInfo"] = "1", ["EtatAction"] = "2", ["SurNotification"] = false,
        }, ct);
        var diligence = await geste.InsererAsync("rcs.Diligence", "Id", new Dictionary<string, object?>
        {
            ["IdActionRcs"] = action, ["OrigineInformation"] = "G", ["NatureDiligence"] = "SDBE", ["MotifDiligence"] = "NP",
            ["EtatDiligence"] = "1", ["EtatRelance"] = "2",
        }, ct);
        await geste.InsererAsync("rcs.Relance", "Id", new Dictionary<string, object?>
        {
            ["IdDiligence"] = diligence, ["NumeroOrdre"] = (short)1, ["Auteur"] = "3", ["Intervenant"] = "1",
            ["TypeRelance"] = "S", ["DateRelance"] = date, ["DateLimite"] = date.AddMonths(1), ["EstFacturee"] = false,
        }, ct);
        var demande = await RelancesRsurv.DemandeAsync(geste, d.Id, $"Relance RBE {d.Designation}", d.NumeroGestion, lot, null, action, ct, "RDBE");
        if (demande.Refus is not null) return (null, null, demande.Refus);
        return (diligence, new TraceGeste("dossier", $"le dossier {d.NumeroGestion}", d.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new Dictionary<string, string>
            {
                ["Relance"] = $"relance 1 des bénéficiaires du {FormeLigne.Date(date)} (créée pour l'injonction)",
                ["Diligence"] = diligence.ToString(CultureInfo.InvariantCulture), ["Demande"] = demande.Numero!,
            }), null);
    }
}
