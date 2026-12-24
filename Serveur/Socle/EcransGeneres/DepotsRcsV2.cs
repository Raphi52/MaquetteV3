using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// DEPOSER AU REGISTRE COMME RIG v2 : ce que « Dépôts d'actes RCS » (PROC_DAS) et « Dépôts bénéficiaires » (PROC_DASBEN)
/// partagent (plan « RIG v3 100 % fonctionnel », lot 5, 26/11/2026) -- trouver le dossier RCS ou le non-inscrit, lire les
/// saisies de depot, et ecrire un depot VALIDE : l'action du registre, le depot numerote, son evenement RCS, son acte depose
/// et la demande. Lecteurs : LecteurDepotsActes.cs, LecteurDepotsBeneficiaires.cs ; ecrivains : EcrivainDepotsActes.cs,
/// EcrivainDepotsBeneficiaires.cs.
///
/// DANS LA BASE V3 : DOSSIER_RCS est rcs.Dossier, ENTREPRISE rcs.Identite, ACTION_RCS rcs.Action (fiches de
/// Serveur/Recopie/FichesV3.cs) ; NON_INSCRIT, DEPOT_RCS, EVENEMENT_RCS, ACTE_DEPOSE, CODE_EVENEMENT_RCS et ABREGE_PIECE sont
/// les tables V2 telles quelles (v2.*).
///
/// SOURCE (ancien RIG) : la validation ecrit le depot, jamais un brouillon (« Seule la validation génère un dépôt »,
/// PROC_DAS\ETP_DEPOT\ETP_DEPOT.cs:401-438) :
///   - l'action du registre : date d'arrivee, etat 2 (validee), etat info 2 (saisie reprise), code processus, numero
///     d'arrivee RA1 de l'annee d'arrivee (ETP_DEPOT.cs:343-349 ; ActionRcs.cs:32-43), rattachee au dossier ou au non-inscrit
///     (:350-354) ;
///   - le depot, numerote selon le type RCS (_GenererNumeroDepot, ETP_DEPOT.cs:524-573) -- ou dans la serie RDB, categorie N
///     pour un depot de beneficiaires (PROC_DASBEN.cs:1057-1077) ;
///   - l'evenement RCS du depot (EVNRC_OBJET_DEPOT, :407-414) et l'acte depose (ordre 1, :425-430) ;
///   - la demande : numeros = numero du depot, dossier ou non-inscrit, nom, indicatif, action, validee (:401-455).
/// </summary>
internal static class DepotsRcsV2
{
    // ------------------------------------------------------------ LE DOSSIER OU LE NON-INSCRIT

    /// <summary>Le dossier RCS (rcs.Dossier) ou le non-inscrit (rcs.NonInscrit) qui recoit le depot.</summary>
    internal sealed record EntiteRcs(bool EstDossier, int Id, string Numero, string TypeRcs, bool Eirl, bool PersonnePhysique,
                                     string Designation, DateTime? Immatriculation)
    {
        /// <summary>Sa ligne de rcs.Dossier : <see cref="Id"/> pour un dossier du registre ; un non-inscrit a la sienne, ses autres tables le visent encore par le
        /// numero de RIG v2 (rcs.NonInscrit.Id).</summary>
        public int IdDossier { get; init; } = Id;
    }

    /// <summary>
    /// L'entite de numero <paramref name="numero"/> : un dossier RCS par son numero de gestion, sinon un non-inscrit par son
    /// numero (l'etape de recherche de RIG v2 cherche l'un puis l'autre, OpeRechercheDossierRcs.SetNumMetier, PROC_DAS.cs:409-414).
    /// La designation est DesignationAvecCivilite (DossierRCS.cs:615, NonInscrit.cs:312) : la denomination d'une personne morale,
    /// sinon « civilite patronyme prenom ». Personne physique : un non-inscrit sans NINSC_PM (NonInscrit.cs:245) ; un dossier
    /// dont l'entreprise a un patronyme (lecture V3 de DossierRCS.IsPP, DossierRCS.cs:703 : l'inscrit PP n'est pas repris en V3).
    /// </summary>
    internal static async Task<EntiteRcs?> TrouverAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.Id, d.NumeroGestion, d.TypeRcs, CONVERT(bit, ISNULL(d.EstEirl, 0)) AS Eirl, d.DateImmatriculation,
                   d.DatePremiereImmatriculation, e.Civilite, e.Denomination, e.Patronyme, e.Prenom
            FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
            WHERE d.Genre = 'Rcs' AND d.NumeroGestion = @n ORDER BY d.Id
            """, ct, new SqlParameter("@n", numero)))
            if (await r.ReadAsync(ct))
            {
                var patronyme = FormeLigne.Texte(r, "Patronyme");
                return new EntiteRcs(true, Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "NumeroGestion"),
                    FormeLigne.Texte(r, "TypeRcs"), r["Eirl"] is true, patronyme.Length > 0,
                    Designation(patronyme.Length > 0 ? "" : FormeLigne.Texte(r, "Denomination"), FormeLigne.Texte(r, "Civilite"), patronyme,
                        FormeLigne.Texte(r, "Prenom")),
                    FormeLigne.DateDe(r, "DatePremiereImmatriculation") ?? FormeLigne.DateDe(r, "DateImmatriculation"));
            }
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) n.Id, n.IdDossier, n.Numero, n.TypeRcs, CONVERT(bit, ISNULL(n.EstMorale, 0)) AS Pm,
                   n.Denomination, n.Civilite, n.Patronyme
            FROM rcs.NonInscrit AS n WHERE n.Numero = @n ORDER BY n.Id
            """, ct, new SqlParameter("@n", numero)))
            if (await r.ReadAsync(ct))
            {
                var pm = r["Pm"] is true;
                return new EntiteRcs(false, Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture),
                    FormeLigne.Texte(r, "Numero"), FormeLigne.Texte(r, "TypeRcs"), false, !pm,
                    pm ? FormeLigne.Texte(r, "Denomination")
                       : Designation("", FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Patronyme"), ""),
                    null) { IdDossier = Convert.ToInt32(r["IdDossier"], CultureInfo.InvariantCulture) };
            }
        return null;
    }

    // fix-ok: mesure le 26/11/2026 (lot 5) -- rcs.Identite.Denomination est NOT NULL (REC-012_fiches-partagees.sql:66) : une
    // personne physique a donc toujours une denomination, et la V2 la designe par l'inscrit PP (« civilite patronyme prenom »),
    // pas par elle ; la famille de trace « registre » n'existe pas dans soc.FamilleJournal (migrations lues), « dossier » oui.
    internal static string Designation(string denomination, string civilite, string patronyme, string prenom)
        => denomination.Length > 0 ? denomination : string.Join(" ", new[] { civilite, patronyme, prenom }.Where(s => s.Length > 0));

    /// <summary>Le refus d'un numero qui ne designe rien dans la base du greffe.</summary>
    internal static string Introuvable(string numero)
        => $"Aucun dossier RCS ni non-inscrit ne porte le numéro « {numero} » dans la base du greffe.";

    // ------------------------------------------------------------ LE DEPOT

    /// <summary>
    /// La categorie et la serie du numero de depot d'un depot d'actes (_GenererNumeroDepot, ETP_DEPOT.cs:530-573) : B1 a D2 →
    /// A / RD1 ; A1, A2 → D / RD2 ; AC → F / RD3 (envoi INPI) ; I1, I2 → E / RD4 (envoi INPI) ; sinon EIRL → E / RD4, personne
    /// physique → D / RD2, autre → A / RD1. Le cas « BenX » (RDB) est celui de DASBEN, qui a sa propre serie.
    /// </summary>
    internal static (string Categorie, string Serie, bool EnvoiInpi) NumerotationDepotActes(EntiteRcs e) => e.TypeRcs switch
    {
        "B1" or "C1" or "D1" or "B2" or "C2" or "D2" => ("A", "RD1", false),
        "A1" or "A2" => ("D", "RD2", false),
        "AC" => ("F", "RD3", true),
        "I1" or "I2" => ("E", "RD4", true),
        _ when e.EstDossier && e.Eirl => ("E", "RD4", false),
        _ when e.PersonnePhysique => ("D", "RD2", false),
        _ => ("A", "RD1", false),
    };

    /// <summary>Ce qu'un depot valide ecrit (ETP_DEPOT.cs:343-455, PROC_DASBEN.cs:1034-1077).</summary>
    internal sealed record DepotSaisi(string CodeProcessus, EntiteRcs Entite, DateTime DateArrivee, DateTime DateDepot,
        string Categorie, string Serie, bool EnvoiInpi, bool Gratuit, bool SaisieSimplifiee,
        string CodeEvenement, DateTime? DateEffet, string? TexteEvenement, string Piece, DateTime? DateActe, string? DescriptionActe)
    {
        /// <summary>Les colonnes du depot qu'un depot de comptes annuels ecrit en plus (exercice, confidentialite :
        /// ActionRcs.AddDepotRcs, ActionRcs.cs:220-245 -- EcrivainComptesAnnuels.cs) ; aucune pour un depot d'actes.</summary>
        public IReadOnlyDictionary<string, object?>? DepotEnPlus { get; init; }

        /// <summary>Les pieces deposees, dans l'ordre, a la place de la seule <see cref="Piece"/> : celles d'un depot de comptes
        /// annuels (BILA, CONFI, RESUL : DossierRCS.AddDCA, DossierRCS.cs:243-258). Null : la piece saisie, ordre 1.</summary>
        public IReadOnlyList<PieceDeposee>? Pieces { get; init; }

        /// <summary>La demande DEJA creee que le depot valide, au lieu d'en creer une : celle qu'un flux dematerialise a posee
        /// (DEMAT_DAS de l'ACIS, qualifiee), que l'agent reprend (PROC_DASBEN._Chargement, :642-646 ; ETP_DEPOT.cs:106-121) --
        /// validee avec son action et son depot, le service MAJFO de RIG v2 la reprend (MajfoDasEdiSortant._DemandeDasAExtraire,
        /// Edi\DLL\EdiMetier\EdiFluxGenerique\Das\MajfoDasEdiSortant.cs:41-55) ; la demande d'un DAS dematerialise ou en reclamation
        /// (PROC_DAS.cs:476-496, :560-565) ; celle d'un DCA dematerialise (la demande DCADEMAT qualifiee, PROC_DCA.cs:463-466) ou d'un
        /// depot en reclamation, que RIG v2 valide a la reponse (etat N puis V, ETP_RECLAM_REFUS.cs:290-303 ; lot 5 du plan-0b5d53ce).
        /// Null : une demande neuve.</summary>
        public int? IdDemandeExistante { get; init; }

        // fix-ok: cause mesuree (lots 33 et 35 du plan-9ec7f16d, 24/12/2026) -- l'evenement d'un DCA partait « objet du dépôt » : 0 sur 30 123 dans RIG_DEV depuis 2025
        // (AddEvenementRcs, ActionRcs.cs:176-182, ne le pose pas), 1 970 depots d'actes sur 1 972 l'ont.
        /// <summary>L'evenement est l'objet du depot (EVNRC_OBJET_DEPOT) : vrai pour un depot d'actes, faux pour des comptes annuels.</summary>
        public bool ObjetDuDepot { get; init; } = true;

        /// <summary>DMND_NOM quand la procedure le compose (« SOCIÉTÉ (31/12/2024) » d'un DCA, ETP_EXERCICES.cs:114, :127) ; null : la designation.</summary>
        public string? NomDemande { get; init; }

        /// <summary>DMND_FOCUS de la demande d'un non-inscrit (ETP_DEPOT.cs:117).</summary>
        public bool Focus { get; init; }

        /// <summary>Les evenements du depot, dans l'ordre, a la place du seul <see cref="CodeEvenement"/> : un depot d'actes en porte
        /// jusqu'a 99 (OPE_EVENEMENT, MetierCardinaliteMaximum, PROC_DAS\ETP_DEPOT\OPE_EVENEMENT.cs:12 ; ETP_DEPOT.cs:415-420). Null : le
        /// code saisi, ordre 1.</summary>
        public IReadOnlyList<EvenementDepose>? Evenements { get; init; }

        /// <summary>Les actes deposes dates, dans l'ordre (ETP_DEPOT.cs:431-436, AddActeDepose(acte, ++ordre)), a la place de la seule
        /// <see cref="Piece"/>. Null : la piece saisie, ordre 1.</summary>
        public IReadOnlyList<ActeSaisi>? Actes { get; init; }
    }

    // fix-ok: extension, pas un correctif (lot 6 du plan-0b5d53ce, 03/12/2026) -- mesure : le depot d'actes de RIG v2 porte jusqu'a 99
    // evenements et 99 actes (OPE_EVENEMENT.cs:12, OPE_ACTE_DEPOSE.cs:9) et son refus ecrit une action sans depot (ETP_DEPOT.cs:343, :366-401) ;
    // DepotSaisi n'en ecrivait qu'un de chaque et aucun refus. DCA et DASBEN gardent leur ecriture (Evenements, Actes nuls).
    /// <summary>Un evenement RCS du depot (EVENEMENT_RCS : code, date d'effet, texte).</summary>
    internal sealed record EvenementDepose(string Code, DateTime? DateEffet, string? Texte);

    /// <summary>Un acte depose saisi (ACTE_DEPOSE : abrege de piece, date de l'acte, description).</summary>
    internal sealed record ActeSaisi(string Abrege, DateTime? Date, string? Description);

    // fix-ok: extension, pas un correctif -- le depot de comptes annuels de RIG v2 (DossierRCS.AddDCA, DossierRCS.cs:205-258 ;
    // ActionRcs.AddDepotRcs, ActionRcs.cs:189-245) lie le depot a l'exercice, porte sa confidentialite et 1 a 3 pieces sans date ;
    // DepotSaisi n'avait qu'une piece datee. Les depots d'actes (DAS, DASBEN) gardent exactement leur ecriture (Pieces et
    // DepotEnPlus nuls). Lot 16 du plan « RIG v3 100 % fonctionnel », 27/11/2026.
    /// <summary>Une piece deposee sans date ni description (DepotRcs.AddActeDepose, DepotRcs.cs:100-108) : abrege, ordre, commandable.</summary>
    internal sealed record PieceDeposee(string Abrege, int Ordre, bool Commandable);

    /// <summary>Le depot ecrit : ses numeros et sa demande.</summary>
    internal sealed record DepotEcrit(int IdDepot, string NumeroDepot, string NumeroArrivee, int IdDemande);

    /// <summary>
    /// ECRIT le depot valide <paramref name="s"/> : numero d'arrivee RA1 puis numero de depot (un numero refuse : rien
    /// d'ecrit, la transaction du geste annule tout), l'action, le depot, l'evenement RCS, l'acte depose, la demande validee.
    /// </summary>
    internal static async Task<(DepotEcrit? Depot, string? Refus)> EcrireAsync(GesteEnCours geste, DepotSaisi s, CancellationToken ct)
    {
        var (arrivee, refusArrivee) = await NumeroAsync(geste, "RA1", s.DateArrivee.Year, ct);
        if (arrivee is null) return (null, refusArrivee);
        var (numero, refusDepot) = await NumeroAsync(geste, s.Serie, s.DateDepot.Year, ct);
        if (numero is null) return (null, refusDepot);

        var (demande, refusDemande) = s.IdDemandeExistante is { } existante
            ? await ReprendreDemandeAsync(geste, existante, "V", ct)
            : await CreerDemandeAvecArriveeAsync(geste, s.CodeProcessus, "V", ct); // fix-ok: lot 18 (plan-0b5d53ce) -- creation sans arrivee ni ligne mesuree (CreationV2.cs:386) ; la reprise (ReprendreDemandeAsync) garde la sienne
        if (demande is null) return (null, refusDemande);
        var idDemande = demande.Id;
        // fix-ok: cause mesuree (lot 64 du plan-0b5d53ce, recette DCA du 12/12/2026) -- les DCA valides par la V3 (D2634600003, D2634699901)
        // n'avaient ni DMND_DATE_VALIDATION ni DMND_DATE_MODIFICATION, la demande d'un flux ni son agent : la liste affichait « déposé le » sa
        // date de reception. La demande validee date sa validation et sa modification, comme la sauvegarde de RIG v2 (copie de RIG_DEV du
        // 04/12 : les 723 DCA validees ont DMND_DATE_VALIDATION, les 74 refusees et 2 reclamees aucune ; D2633600138 : validation = modification).
        var modification = await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_DATE_MODIFICATION", ct)
            ? ", DMND_DATE_MODIFICATION = @m" : "";
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE SET DMND_DATE_VALIDATION = @m{modification}, DMND_NOM_UTILISATEUR = ISNULL(DMND_NOM_UTILISATEUR, @agent)
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@m", geste.Maintenant), new SqlParameter("@agent", geste.Agent.NomAffiche), new SqlParameter("@id", idDemande));

        // L'etat de transmission n'est pas pose ici : le DEFAULT de RIG_DEV (« M », CreationV2.DefautsRigDev) le donne, et la
        // recopie vers la V2 pose le sien a la creation (FichesV3.cs, ReglesObjetsDuRegistre : DPTRC_ETAT_TRANSMISSION 'N').
        var colonnesDepot = new Dictionary<string, object?>
        {
            ["NumeroDepot"] = numero, ["DateDepot"] = s.DateDepot, ["CategorieDepot"] = s.Categorie,
            ["EstEnvoyeInpi"] = s.EnvoiInpi, ["EstGratuit"] = s.Gratuit,
            ["EstSaisieSimplifiee"] = s.SaisieSimplifiee,
        };
        foreach (var (colonne, valeur) in s.DepotEnPlus ?? new Dictionary<string, object?>()) colonnesDepot[colonne] = valeur;
        var depot = await InsererAsync(geste, "rcs.Depot", "Id", colonnesDepot, ct);
        var action = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
        {
            ["IdDossier"] = s.Entite.EstDossier ? s.Entite.Id : null, ["IdNonInscrit"] = s.Entite.EstDossier ? null : s.Entite.IdDossier,
            ["IdDepot"] = depot, ["NumeroArrivee"] = arrivee, ["DateArrivee"] = s.DateArrivee, ["CodeProcessus"] = s.CodeProcessus,
            ["EtatAction"] = "2",
        }, ct);
        var evenements = s.Evenements ?? [new EvenementDepose(s.CodeEvenement, s.DateEffet, s.TexteEvenement)];
        for (var i = 0; i < evenements.Count; i++)
            await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdAction"] = action, ["Ordre"] = (short)(i + 1), ["TypeEvenement"] = evenements[i].Code,
                ["DateEffet"] = evenements[i].DateEffet, ["EstObjetDepot"] = s.ObjetDuDepot,
                ["Texte"] = string.IsNullOrWhiteSpace(evenements[i].Texte) ? null : evenements[i].Texte,
            }, ct);
        if (s.Actes is { } actes)
            for (var i = 0; i < actes.Count; i++)
                await InsererAsync(geste, "rcs.ActeDepose", "Id", new Dictionary<string, object?>
                {
                    ["IdDepot"] = depot, ["Ordre"] = i + 1, ["TypeActe"] = actes[i].Abrege, ["DateActe"] = actes[i].Date,
                    ["Description"] = string.IsNullOrWhiteSpace(actes[i].Description) ? null : actes[i].Description,
                }, ct);
        else if (s.Pieces is null)
            await InsererAsync(geste, "rcs.ActeDepose", "Id", new Dictionary<string, object?>
            {
                ["IdDepot"] = depot, ["Ordre"] = 1, ["TypeActe"] = s.Piece, ["DateActe"] = s.DateActe,
                ["Description"] = string.IsNullOrWhiteSpace(s.DescriptionActe) ? null : s.DescriptionActe,
            }, ct);
        else
            // AddActeDepose (DepotRcs.cs:100-108) : nombre « 1 », commandable selon l'abrege, etat INPI « 1 » (DEFAULT de CreationV2).
            foreach (var p in s.Pieces)
                await InsererAsync(geste, "rcs.ActeDepose", "Id", new Dictionary<string, object?>
                {
                    ["IdDepot"] = depot, ["Ordre"] = p.Ordre, ["TypeActe"] = p.Abrege, ["Nombre"] = "1",
                    ["EstCommandable"] = p.Commandable,
                }, ct);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_NUM_INDICATIF = LEFT(@indicatif, 14), DMND_LES_NUMEROS = @numero,
                   DMND_ID_ACTRC = @action, DMND_ID_DSRCS = @dossier, DMND_ID_AUTRE = @autre
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", s.NomDemande ?? s.Entite.Designation), new SqlParameter("@indicatif", s.Entite.Numero),
            new SqlParameter("@numero", numero), new SqlParameter("@action", action),
            new SqlParameter("@dossier", s.Entite.EstDossier ? s.Entite.Id : DBNull.Value),
            new SqlParameter("@autre", s.Entite.EstDossier ? DBNull.Value : s.Entite.Id), new SqlParameter("@id", idDemande));
        if (s.Focus && await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_FOCUS", ct)) await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_FOCUS = 1 WHERE DMND_ID_DMND = @id", ct, new SqlParameter("@id", idDemande));
        return (new DepotEcrit(depot, numero, arrivee, idDemande), null);
    }

    /// <summary>L'action d'une demande refusee ou en reclamation, sans depot (« Seule la validation génère un dépôt »).</summary>
    internal sealed record ActionSansDepot(int IdAction, string NumeroArrivee, int IdDemande, string NumeroDemande, int IdAffaire);

    /// <summary>
    /// ECRIT le refus (etat « O ») ou la reclamation (« N ») d'un depot (ETP_DEPOT.DoAfterSauveBeforeOperation, ETP_DEPOT.cs:343-354 et
    /// :437-455) : numero d'arrivee RA1 de l'annee d'arrivee, l'action du registre en etat 1 (ni validee ni reservee, :343), saisie reprise,
    /// SANS depot ; la demande cloturee dans l'etat <paramref name="etat"/>, rattachee a l'action et au dossier ou au non-inscrit (nom,
    /// indicatif), sans numeros (aucun depot). Un numero refuse : rien d'ecrit. <paramref name="idDemandeExistante"/> : la demande deja en
    /// base (flux dematerialise, depot en reclamation) que RIG v2 cloture au lieu d'en creer une (ETP_DEPOT.cs:357-362 : la demande a traiter
    /// est celle du processus, une NOUVELLE action RA1 la porte) ; null : une demande neuve.
    /// </summary>
    internal static async Task<(ActionSansDepot? Action, string? Refus)> EcrireSansDepotAsync(GesteEnCours geste, string codeProcessus, EntiteRcs e,
        DateTime dateArrivee, string etat, CancellationToken ct, int? idDemandeExistante = null)
    {
        var (arrivee, refusArrivee) = await NumeroAsync(geste, "RA1", dateArrivee.Year, ct);
        if (arrivee is null) return (null, refusArrivee);
        var (demande, refusDemande) = idDemandeExistante is { } existante
            ? await ReprendreDemandeAsync(geste, existante, etat, ct)
            : await CreerDemandeAvecArriveeAsync(geste, codeProcessus, etat, ct);
        if (demande is null) return (null, refusDemande);
        var action = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
        {
            ["IdDossier"] = e.EstDossier ? e.Id : null, ["IdNonInscrit"] = e.EstDossier ? null : e.IdDossier, ["IdDepot"] = null,
            ["NumeroArrivee"] = arrivee, ["DateArrivee"] = dateArrivee, ["CodeProcessus"] = codeProcessus,
            ["EtatAction"] = "1",
        }, ct);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_NUM_INDICATIF = LEFT(@indicatif, 14), DMND_ID_ACTRC = @action,
                   DMND_ID_DSRCS = @dossier, DMND_ID_AUTRE = @autre
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", e.Designation), new SqlParameter("@indicatif", e.Numero), new SqlParameter("@action", action),
            new SqlParameter("@dossier", e.EstDossier ? e.Id : DBNull.Value), new SqlParameter("@autre", e.EstDossier ? DBNull.Value : e.Id),
            new SqlParameter("@id", demande.Id));
        return (new ActionSansDepot(action, arrivee, demande.Id, demande.Numero, demande.IdAffaire), null);
    }

    /// <summary>
    /// La demande DEJA en base que le geste cloture dans l'etat <paramref name="etat"/> (V, N ou O), plus en cours, son numero et son affaire
    /// gardes. Une demande posee par un flux (Demande.CreateDemandeAutomate) n'a pas d'affaire : RIG v2 la cree a sa premiere lecture
    /// (Demande._loadAffaire, Demande.cs:1807-1813 : Affaire.CreateAffaire, puis DMND_ID_AFFRE), avant la facture qui la porte. Meme
    /// ecriture que le lot 5 (EcrireAsync, DCADEMAT et reponse a reclamation) et le lot 7 (DASBEN dematerialise) du plan-0b5d53ce.
    /// </summary>
    internal static async Task<(DemandeCreee? Demande, string? Refus)> ReprendreDemandeAsync(GesteEnCours geste, int existante, string etat, CancellationToken ct)
    {
        DemandeCreee? demande;
        await using (var r = await geste.LireAsync("SELECT DMND_NUM_DEMANDE, DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_ID_DMND = @id", ct,
                         new SqlParameter("@id", existante)))
            demande = await r.ReadAsync(ct) ? new DemandeCreee(existante, r.GetString(0).Trim(), r.IsDBNull(1) ? 0 : r.GetInt32(1)) : null;
        if (demande is null) return (null, $"La demande {existante} n'existe plus dans la base du greffe.");
        if (demande.IdAffaire == 0)
            demande = demande with { IdAffaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE",
                new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct) };
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = @etat, DMND_EN_COURS = 0, DMND_ID_AFFRE = @affaire WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@etat", etat), new SqlParameter("@affaire", demande.IdAffaire), new SqlParameter("@id", existante));
        await DaterValidationAsync(geste, existante, ct);
        return (demande, null);
    }

    /// <summary>Le code evenement RCS <paramref name="code"/> existe-t-il (rcs.TypeEvenementRegistre, la liste de l'etape) ?</summary>
    internal static async Task<bool> CodeEvenementExisteAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct);
    }

    /// <summary>L'abrege de piece <paramref name="piece"/> existe-t-il (rcs.TypeActe, combo de ultAbregePiece, proc_das.md:339) ?</summary>
    internal static async Task<bool> PieceExisteAsync(GesteEnCours geste, string piece, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT 1 FROM rcs.TypeActe WHERE Code = @p", ct, new SqlParameter("@p", piece));
        return await r.ReadAsync(ct);
    }

    /// <summary>La trace du depot ecrit (famille « dossier » du journal des gestes, soc.FamilleJournal : celle des dossiers du registre).</summary>
    internal static TraceGeste Trace(string objet, DepotEcrit d, EntiteRcs e, string code) =>
        new("dossier", $"{objet} {d.NumeroDepot}", d.IdDepot.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Depot = d.NumeroDepot, Arrivee = d.NumeroArrivee, Entite = e.Numero, e.Designation, CodeEvenement = code });

    // ------------------------------------------------------------ LA LISTE DES SAISIES

    /// <summary>
    /// Les saisies de depot de code processus <paramref name="code"/> : les demandes, la plus recente d'abord, avec leur action,
    /// leur depot, leur evenement et leur acte. Ecartees : supprimees (X) et terminees sans depot (T, le chemin d'echec
    /// d'une facture sans depot, OPE_ENTITE_JUD_RECHERCHE_DEPPCM.cs:421-427).
    /// </summary>
    internal static string Requete(string code) => $"""
        SELECT TOP (@plafond) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_ETAT_DEMANDE, CONVERT(bit, ISNULL(d.DMND_EN_COURS, 0)) AS EnCours,
               d.DMND_NOM, d.DMND_NUM_INDICATIF, d.DMND_ID_DSRCS, d.DMND_ID_AUTRE, p.NumeroDepot AS DPTRC_NUM_DEPOT, p.DateDepot AS DPTRC_DATE,
               CASE WHEN EXISTS (SELECT 1 FROM rcs.EvenementRegistre AS ev WHERE ev.IdAction = a.Id) THEN 1 ELSE 0 END AS Evenement,
               CASE WHEN EXISTS (SELECT 1 FROM rcs.ActeDepose AS ad WHERE ad.IdDepot = p.Id) THEN 1 ELSE 0 END AS Acte,
               COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        LEFT JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC
        LEFT JOIN rcs.Depot AS p ON p.Id = a.IdDepot
        WHERE d.DMND_CODE_PROSS = '{code}' AND d.DMND_ETAT_DEMANDE NOT IN ('X', 'T')
        ORDER BY d.DMND_ID_DMND DESC
        """;

    /// <summary>Les groupes des deux descripteurs, au mot pres : le dossier RCS, ou le non-inscrit (DMND_ID_AUTRE, ETP_DEPOT.cs:446-449).</summary>
    internal const string GroupeDossier = "Dossier RCS", GroupeNonInscrit = "Non-inscrit";

    /// <summary>
    /// Une saisie de depot. REGLE D'ETAT : validee (V) → « Enregistré », toutes les marches obligatoires <paramref name="obligatoires"/> ;
    /// refus (O) → « Refusé » (DAS seulement, <paramref name="refusee"/>), marches lues ; sinon (interrompue, en reclamation,
    /// qualifiee, en cours) les marches lues : <paramref name="entite"/> le dossier ou le non-inscrit, <paramref name="depot"/> le
    /// depot, <paramref name="evenement"/> son evenement, <paramref name="acte"/> son acte -- aucune : « À saisir ».
    /// </summary>
    internal static LigneLue Ligne(SqlDataReader r, int[] obligatoires, int entite, int depot, int evenement, int acte, string? refusee)
    {
        var etatV2 = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        var nonInscrit = r["DMND_ID_AUTRE"] is not DBNull;
        var aEntite = nonInscrit || r["DMND_ID_DSRCS"] is not DBNull;
        var numeroDepot = FormeLigne.Texte(r, "DPTRC_NUM_DEPOT");
        var lues = new List<int>();
        if (aEntite) lues.Add(entite);
        if (numeroDepot.Length > 0) lues.Add(depot);
        if (Convert.ToInt32(r["Evenement"], CultureInfo.InvariantCulture) == 1) lues.Add(evenement);
        if (acte >= 0 && Convert.ToInt32(r["Acte"], CultureInfo.InvariantCulture) == 1) lues.Add(acte);
        var (etat, faites) = etatV2 switch
        {
            "V" => ("Validee", obligatoires),
            "O" when refusee is not null => (refusee, lues.ToArray()),
            _ => lues.Count == 0 ? ("AFaire", Array.Empty<int>()) : ("EnCours", lues.ToArray()),
        };
        var indicatif = FormeLigne.Texte(r, "DMND_NUM_INDICATIF");
        var dateDepot = FormeLigne.DateDe(r, "DPTRC_DATE");
        var precisions = FormeLigne.Joindre(
            indicatif.Length == 0 ? $"demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}" : (nonInscrit ? $"Non-inscrit {indicatif}" : $"Dossier RCS {indicatif}"),
            numeroDepot.Length > 0 ? $"dépôt {numeroDepot}" + (dateDepot is null ? "" : $" du {FormeLigne.Date(dateDepot)}") : null,
            // Le numero d'une demande en reclamation : celui que l'agent reprend (« Dépôt › N° de la demande reprise », lot 6 du plan-0b5d53ce),
            // comme RIG v2 ouvre le processus sur la demande choisie dans la liste des demandes (PROC_DAS.cs:458-468).
            etatV2 switch { "O" => "refusé", "N" => $"en réclamation, demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}", "I" => "interrompu", _ => null });
        var nom = FormeLigne.Texte(r, "DMND_NOM");
        return new LigneLue(nom.Length > 0 ? nom : $"Demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}", precisions,
            nonInscrit ? GroupeNonInscrit : GroupeDossier, etat, faites)
        { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
    }
}
