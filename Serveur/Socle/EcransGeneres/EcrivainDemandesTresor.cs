using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Demandes d'ordonnance au Trésor » (PROC_ORDOTPG, droit OTPG ; lot 25 du plan-30d57fd7, 01/01/2027) : créer une demande pour les PC cochées, y ajouter ou en retirer
/// une PC, la transmettre, l'annuler, la payer, rééditer ses documents. Lignes : LecteurDemandesTresor. Documents : DocumentsDemandeTresor.
///
/// SOURCE : RIG v2 2026.6.6, RIG\DLL\Processus\PROC_ORDOTPG et Outils\DLL\RigMetier\Facture\{TpgDemandeTresor,TpgOrdonnance}.cs.
///   - CRÉER (OPE_NEW_RESULTATS ; TpgOrdonnance.CreateTpgOrdonnance) : par PC, une instance d'ordonnance du code affaire paramétré (juge-commissaire si ORDOTPG_TYPE_INSTN
///     vaut JC et que la PC en a un, sinon président), sa décision sans date, ses deux parties, ses évènements ; puis les factures et encaissements du compte au payeur
///     TPG, ni demandés ni portés par une demande vivante. Le montant est factures moins encaissements. RIG v2 numérote puis rend les numéros d'une PC sans montant ;
///     ici le montant se lit avant, aucun numéro n'est pris.
///   - RETIRER, ANNULER : tant que la demande est « en cours » et qu'aucune décision n'a sa minute. L'ordonnance est supprimée et ses numéros sont rendus ; annulée, la
///     demande garde ses PC et ses écritures, sans ordonnance.
///   - PAYER (TpgDemandeTresor.Payer) : un encaissement, une part par PC au payeur TPG, la demande « payée » quand le reçu atteint le demandé.
/// NON REPRIS : annuler un paiement. RIG v2 l'interdit à un greffe certifié NF525 (DemandeTPGViewModel.CanCancelPayment) et la V3 l'est toujours (ServiceChaines, CA06).
/// </summary>
internal sealed class EcrivainDemandesTresor : IEcrivainEcran
{
    public string Procedure => "PROC_ORDOTPG";
    public string Ecran => "Demandes d'ordonnance au Trésor";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Creer = "Créer la demande", Ajouter = "Ajouter à la demande", Retirer = "Retirer de la demande", Transmettre = "Transmettre la demande",
                          Annuler = "Annuler la demande", Payer = "Payer", Reediter = "Rééditer les documents";
    internal const string ParamGreffier = "Greffier signataire", ParamJuge = "Juge affecté", ParamDate = "Date prévue", ParamDemande = "Demande à compléter", ParamMode = "Mode de paiement",
                          ParamVirement = "Date du virement", ParamBanque = "Banque", ParamTitre = "N° du titre", ParamPayeur = "Payeur", ParamCommentaire = "Commentaire",
                          ParamClore = "Clôturer les comptes", ParamRecap = "Récapitulatif détaillé";
    private const string Processus = "OTPG", MotifRendu = "Annulation par l'utilisateur";

    /// <summary>La demande relue et verrouillée dans la transaction.</summary>
    private sealed record Demande(int Id, string Numero, string Etat, DateTime ValideeLe, DateTime? TransmiseLe, int? IdProcessus);

    /// <summary>Une PC d'une demande : ses montants, son ordonnance et sa minute.</summary>
    private sealed record LigneDemande(int Id, int IdDemande, int IdPc, string NumPc, int Client, int? IdDecision, int? IdInstance, string Minute, decimal Demande, decimal Paye)
    {
        public decimal Reste => Demande - Paye;
    }

    private sealed record Pc(int Id, string Numero, int Client, string NomClient, string Designation, string Civilite, int? IdAdresse, int? IdEntreprise, int? JugeCommissaire);

    /// <summary>Le paramétrage d'une ordonnance, tiré du code affaire (PROC_ORDOTPG, réglages ORDOTPG_CODE_AFFAIRE et _JC).</summary>
    private sealed record Parametrage(string CodeAffaire, string Nature, string Acte, string TypeDecision, IReadOnlyList<string> Evenements, CreationV2.CodeAffaire Code);

    private sealed record Acteurs(int Greffier, int JugeParDefaut, DateTime DatePrevue);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom switch
    {
        Creer => await CreerAsync(geste, ct),
        Ajouter => await AjouterAsync(geste, ct),
        Retirer => await RetirerAsync(geste, ct),
        Transmettre => await TransmettreAsync(geste, ct),
        Annuler => await AnnulerAsync(geste, ct),
        Payer => await PayerAsync(geste, ct),
        Reediter => await ReediterAsync(geste, ct),
        var nom => IssueGeste.Refuser($"Geste « {nom} » inconnu des demandes au Trésor."),
    };

    // ---- Créer une demande, ou y ajouter des PC. ----

    private static async Task<IssueGeste> CreerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (clients, refusIds) = Ids(geste, "pc:", "Aucun client sélectionné : cochez des PC de la vue « " + LecteurDemandesTresor.VueNouvelle + " ».");
        if (refusIds is not null) return refusIds;
        var (preparation, refus) = await PreparerAsync(geste, clients, null, ct);
        if (preparation is null) return refus!;
        var (pcs, acteurs, demandeur, tpg) = preparation.Value;

        var aDemander = new List<(Pc Pc, decimal Montant)>();
        foreach (var pc in pcs)
            if (await MontantAsync(geste, pc.Client, tpg, ct) is var montant && montant > 0) aDemander.Add((pc, montant));
        if (aDemander.Count == 0)
            return IssueGeste.Refuser("Aucune demande n'a été créée : les PC sélectionnées n'ont aucune écriture à demander au Trésor (montant total nul). Vérifiez que leurs factures et " +
                                      "encaissements sont bien portés par le tiers payeur « TPG ».");
        var (numero, refusNumero) = await CreationV2.NumeroAsync(geste, "TPG", geste.Maintenant.Year, ct);
        if (numero is null) return IssueGeste.Refuser(refusNumero!);
        var (idMere, refusMere) = await DemandeAvecAffaireAsync(geste, $"Création de la demande d'ordonnance TPG numéro {numero}", null, ct);
        if (refusMere is not null) return IssueGeste.Refuser(refusMere);
        var id = await geste.InsererAsync("fac.DemandeTresor", "Id", new Dictionary<string, object?>
        {
            ["NumeroDemande"] = numero, ["Etat"] = "E", ["IdDemande"] = idMere, ["ValideeLe"] = geste.Maintenant, ["IdCompteValidation"] = await DemandesRcs.CompteAsync(geste, ct),
        }, ct);
        return await PorterAsync(geste, new Demande(id, numero, "E", geste.Maintenant, null, idMere), aDemander, acteurs, demandeur, tpg, creation: true, [], ct);
    }

    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (clients, refusIds) = Ids(geste, "pc:", "Aucun client sélectionné : cochez des PC de la vue « " + LecteurDemandesTresor.VueNouvelle + " ».");
        if (refusIds is not null) return refusIds;
        var saisi = Parametre(geste, ParamDemande);
        if (string.IsNullOrWhiteSpace(saisi)) return IssueGeste.Refuser(new ChampEnErreur(ParamDemande, "Indiquez le numéro de la demande à compléter."));
        var numero = LecteurDemandesTresor.NumeroDemande(saisi, geste.Maintenant);
        if (await DemandeAsync(geste, "d.NumeroDemande = @x", numero, ct) is not { } demande)
            return IssueGeste.Refuser(new ChampEnErreur(ParamDemande, $"Aucune demande au Trésor ne porte le numéro {numero}."));
        if (demande.Etat != "E") return IssueGeste.Refuser($"La demande au Trésor {demande.Numero} n'est plus « En cours » : aucune PC ne peut plus y être ajoutée.");
        var lignes = await LignesAsync(geste, "l.IdDemandeTresor = @x", demande.Id, ct);
        if (lignes.Any(l => l.Minute.Length > 0) || lignes.Any(l => l.Paye != 0))
            return IssueGeste.Refuser($"Une décision judiciaire ou un paiement existe déjà sur la demande {demande.Numero} : aucune PC ne peut plus y être ajoutée.");
        // La date prévue est celle des ordonnances déjà dans la demande, sinon le jour de sa validation.
        var prevue = await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) j.DatePrevue FROM fac.LigneDemandeTresor AS l INNER JOIN pcol.Decision AS j ON j.Id = l.IdDecision " +
            "WHERE l.IdDemandeTresor = @d AND j.DatePrevue IS NOT NULL ORDER BY l.Id", ct, new SqlParameter("@d", demande.Id)) is DateTime d ? d : demande.ValideeLe.Date;
        var (preparation, refus) = await PreparerAsync(geste, clients, prevue, ct);
        if (preparation is null) return refus!;
        var (pcs, acteurs, demandeur, tpg) = preparation.Value;

        var erreurs = new List<ChampEnErreur>();
        var aDemander = new List<(Pc, decimal)>();
        foreach (var pc in pcs)
        {
            var cle = "pc:" + pc.Client.ToString(CultureInfo.InvariantCulture);
            if (await DejaDemandeeAsync(geste, pc.Id, pc.Client, ct) is { } deja) { erreurs.Add(IssueGeste.Ligne(cle, deja)); continue; }
            // Le compte entier passe au payeur TPG avant le calcul (BasculePayeurTpg) : c'est tout ce qui reste dû par la PC qui se demande.
            foreach (var table in new[] { "fac.Facture", "fac.Ventilation" })
                await geste.EcrireAsync($"UPDATE {table} SET IdPayeur = @tpg WHERE IdClient = @c AND ISNULL(IdPayeur, 0) <> @tpg AND DateDemandeTresor IS NULL", ct,
                    new SqlParameter("@tpg", tpg), new SqlParameter("@c", pc.Client));
            await geste.EcrireAsync("UPDATE pcol.ProcedureCollective SET IdPayeur = @tpg WHERE Id = @pc AND ISNULL(IdPayeur, 0) <> @tpg", ct, new SqlParameter("@tpg", tpg), new SqlParameter("@pc", pc.Id));
            var (factures, ventilations) = await EcrituresAsync(geste, pc.Client, tpg, ct);
            var montant = factures.Montant - ventilations.Montant;
            if (factures.Nombre == 0) { erreurs.Add(IssueGeste.Ligne(cle, "Cette PC n'a aucune écriture à demander au Trésor.")); continue; }
            if (montant <= 0)
            {
                erreurs.Add(IssueGeste.Ligne(cle, ventilations.Nombre > 0 ? "Cette PC est soldée : ce qui a été encaissé couvre ce qui a été facturé." : "Il n'y a aucun montant à demander au Trésor pour cette PC."));
                continue;
            }
            aDemander.Add((pc, montant));
        }
        // Une PC refusée a pu changer de payeur : tout s'annule avec le refus.
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} PC refusées, en rouge : rien n'est ajouté à la demande.", erreurs);
        return await PorterAsync(geste, demande, aDemander, acteurs, demandeur, tpg, creation: false, [], ct);
    }

    /// <summary>Les contrôles communs avant toute écriture : le demandeur, le paramétrage des deux sortes d'ordonnance, le greffier, le juge, la date, le payeur TPG, les PC.</summary>
    private static async Task<((List<Pc> Pcs, Acteurs Acteurs, CreationV2.PartieSaisie Demandeur, int Tpg)?, IssueGeste?)> PreparerAsync(GesteEnCours geste, List<int> clients, DateTime? datePrevue,
        CancellationToken ct)
    {
        static IssueGeste Non(string phrase) => IssueGeste.Refuser(phrase);
        var nom = await FacturationV2.ReglageAsync(geste, "ORDOTPG_NOM_DEMANDEUR", ct);
        var civilite = await FacturationV2.ReglageAsync(geste, "ORDOTPG_CIVILITE_DEMANDEUR", ct) is { Length: > 0 } c ? c : "ME";
        string Completer(string quoi, string manque) => $"{manque}. Complétez « {quoi} demandeur » dans le Paramétrage de ORDOTPG (opération « Informations demandeur ») avant de valider une demande.";
        if (string.IsNullOrEmpty(nom)) return (null, Non(Completer("Nom", "Nom du demandeur non renseigné")));
        if (await AdresseDemandeurAsync(geste, ct) is null) return (null, Non(Completer("Adresse", "Adresse du demandeur non renseignée")));
        foreach (var jc in new[] { false, true })
            if ((await ParametrageAsync(geste, jc, ct)).Refus is { } manque) return (null, Non(manque));
        if (await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) Id FROM fac.PayeurNomme WHERE Abrege = 'TPG' ORDER BY Id", ct) is not int tpg)
            return (null, Non("Le payeur « TPG » n'est pas paramétré sur ce greffe : impossible de demander le compte de ces PC au Trésor."));

        var erreurs = new List<ChampEnErreur>();
        var (greffier, refusGreffier) = await GreffierAsync(geste, ct);
        if (greffier is null) erreurs.Add(new ChampEnErreur(ParamGreffier, refusGreffier!));
        var saisiJuge = Parametre(geste, ParamJuge);
        int? juge = string.IsNullOrWhiteSpace(saisiJuge)
            ? int.TryParse(await FacturationV2.ReglageAsync(geste, "ORDOTPG_ID_JUGE_PAR_DEFAUT", ct), NumberStyles.None, CultureInfo.InvariantCulture, out var idV2)
                ? await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) Id FROM pcol.Magistrat WHERE ISNULL(IdV2, Id) = @x AND EstParquet = 0", ct, new SqlParameter("@x", idV2)) as int? : null
            : await InjonctionsIsurv.PersonneAsync(geste, "pcol.Juge", "Id", "Abrege", "EstActif", EcrivainNouvelleInstance.Code(saisiJuge), ct);
        if (juge is null)
            erreurs.Add(new ChampEnErreur(ParamJuge, string.IsNullOrWhiteSpace(saisiJuge)
                ? "Aucun juge par défaut n'est déterminé pour ce greffe : choisissez le juge affecté avant de créer la demande au Trésor."
                : $"Aucun juge en activité n'a l'abrégé « {saisiJuge} »."));
        if (datePrevue is null)
        {
            var date = Parametre(geste, ParamDate);
            datePrevue = CriteresConsultation.Date(date)?.Date;
            if (datePrevue is null) erreurs.Add(new ChampEnErreur(ParamDate, string.IsNullOrWhiteSpace(date) ? "Veuillez choisir la date prévue." : $"« {date} » n'est pas une date."));
        }
        if (erreurs.Count > 0) return (null, IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Le greffier, le juge ou la date prévue manquent.", erreurs));

        var pcs = new List<Pc>();
        foreach (var client in clients)
        {
            if (await PcAsync(geste, client, ct) is { } pc) pcs.Add(pc);
            else erreurs.Add(IssueGeste.Ligne("pc:" + client.ToString(CultureInfo.InvariantCulture), "Ce compte n'est plus celui d'une procédure collective : relisez la liste."));
        }
        if (erreurs.Count > 0) return (null, IssueGeste.Refuser(erreurs[0].Message, erreurs));
        return ((pcs, new Acteurs(greffier!.Value, juge!.Value, datePrevue!.Value), new CreationV2.PartieSaisie(civilite, nom, ""), tpg), null);
    }

    /// <summary>Crée l'ordonnance, les lignes et les documents de chaque PC dans la demande ; rend le compte rendu du geste.</summary>
    private static async Task<IssueGeste> PorterAsync(GesteEnCours geste, Demande demande, List<(Pc Pc, decimal Montant)> pcs, Acteurs acteurs, CreationV2.PartieSaisie demandeur, int tpg, bool creation,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var modeJc = await FacturationV2.ReglageAsync(geste, "ORDOTPG_TYPE_INSTN", ct) is not { } type || type == "JC";
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var editions = new List<EditionGeste>();
        var groupe = Guid.NewGuid().ToString().ToUpperInvariant();   // un seul groupe d'impression pour tout le geste
        int? idMere = demande.IdProcessus;
        if (!creation)
        {
            var (mere, refusMere) = await DemandeAvecAffaireAsync(geste,
                $"Ajout de {(pcs.Count > 1 ? "PC" : "la PC " + pcs[0].Pc.Numero)} à la demande d'ordonnance TPG numéro {demande.Numero}", null, ct);
            if (refusMere is not null) return IssueGeste.Refuser(refusMere);
            idMere = mere;
        }
        else traces.Add(new TraceGeste("demande", $"la demande d'ordonnance TPG numéro {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { demande.Numero, Pc = pcs.Count, Montant = pcs.Sum(p => p.Montant) }));
        foreach (var (pc, montant) in pcs)
        {
            var enJc = modeJc && pc.JugeCommissaire is not null;
            var (parametrage, _) = await ParametrageAsync(geste, enJc, ct);
            var (ordonnance, refus) = await OrdonnanceAsync(geste, pc, parametrage!, acteurs with { JugeParDefaut = enJc ? pc.JugeCommissaire!.Value : acteurs.JugeParDefaut }, demandeur, ct);
            if (ordonnance is not { } o) return IssueGeste.Refuser($"PC {pc.Numero} : {refus}");
            var idLigne = await geste.InsererAsync("fac.LigneDemandeTresor", "Id", new Dictionary<string, object?>
            {
                ["IdDemandeTresor"] = demande.Id, ["IdDecision"] = o.Decision, ["IdProcedure"] = pc.Id, ["TotalDemande"] = montant, ["TotalPaye"] = 0m,
            }, ct);
            await geste.EcrireAsync($"INSERT INTO fac.FactureDemandeTresor (IdLigneDemandeTresor, NumeroFacture) SELECT @l, f.NumeroFacture FROM fac.Facture AS f WHERE {FacturesADemander} ORDER BY f.DateFacture, f.NumeroFacture", ct,
                new SqlParameter("@l", idLigne), new SqlParameter("@c", pc.Client), new SqlParameter("@tpg", tpg));
            await geste.EcrireAsync($"INSERT INTO fac.FactureDemandeTresor (IdLigneDemandeTresor, IdVentilation) SELECT @l, v.Id FROM fac.Ventilation AS v WHERE {VentilationsADemander} ORDER BY v.DateVentilation, v.Id", ct,
                new SqlParameter("@l", idLigne), new SqlParameter("@c", pc.Client), new SqlParameter("@tpg", tpg));

            var (fille, numeroFille, refusFille) = await FilleAsync(geste, pc.Id, pc.Numero, o.Instance.Id, o.Decision, idMere, ct);
            if (refusFille is not null) return IssueGeste.Refuser(refusFille);
            if (await EditerAsync(geste, demande, idLigne, fille, groupe, numeroFille!, parametrage!, ct) is { } refusEditions) return IssueGeste.Refuser($"PC {pc.Numero} : {refusEditions}");
            editions.AddRange(await EditionsV2.DuGesteAsync(geste, [fille], ct));
            traces.Add(new TraceGeste("affaire", $"l'ordonnance au Trésor {o.Instance.NumRole}", o.Instance.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Demande = demande.Numero, Pc = pc.Numero, Role = o.Instance.NumRole, Montant = montant }));
            faits.Add($"PC {pc.Numero} : {CriteresConsultation.Euros(montant)}, ordonnance {o.Instance.NumRole}");
        }
        var total = CriteresConsultation.Euros(pcs.Sum(p => p.Montant));
        return new IssueGeste.Fait((creation ? $"Demande au Trésor {demande.Numero} créée : {total} demandés" : $"{total} ajoutés à la demande au Trésor {demande.Numero}") + $" ({string.Join(" ; ", faits)}).",
            [.. traces], ["d:" + demande.Id.ToString(CultureInfo.InvariantCulture)]) { Erreurs = [.. erreurs], Editions = [.. editions] };
    }

    /// <summary>L'instance d'ordonnance d'une PC, sa décision à venir et ses évènements (TpgOrdonnance.CreateInstance, CreateDecision, CreateParties).</summary>
    private static async Task<((CreationV2.InstanceCreee Instance, int Decision)?, string?)> OrdonnanceAsync(GesteEnCours geste, Pc pc,
        Parametrage p, Acteurs acteurs, CreationV2.PartieSaisie parDefaut, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) IdAffaire FROM fac.LigneFacture WHERE IdClient = @c AND IdAffaire IS NOT NULL ORDER BY Id DESC", ct, new SqlParameter("@c", pc.Client)) is not int affaire)
            return (null, "aucune facture de ce compte ne porte d'affaire, l'ordonnance ne peut pas être créée.");
        var jour = geste.Maintenant.Date;
        // Le demandeur vient de la PC quand l'acte de saisine le dit et qu'une seule personne convient, avec son adresse ; sinon celui du paramétrage.
        var demandeur = (Partie: parDefaut, Adresse: await AdresseDemandeurAsync(geste, ct));
        if (await EntitesDeLActeAsync(geste, p.Acte, ct) is { Count: > 0 } entites && !entites.Any(e => e is "PC" or "PRV" or "AUT" or "SO")
            && (await EcritureCloture.PersonnesDeLaPcAsync(geste, pc.Id, entites, ct)).Where(x => x.Designation.Length > 0).ToList() is [var seule])
            demandeur = (new CreationV2.PartieSaisie(seule.Civilite, seule.Designation, ""), seule.Adresse);
        var defendeur = new CreationV2.PartieSaisie(pc.Civilite, pc.Designation.Length > 0 ? pc.Designation : pc.NomClient, "");

        var (instance, refus) = await CreationV2.CreerInstanceAsync(geste, p.Code, new CreationV2.InstanceSaisie(p.CodeAffaire, p.Nature, "", p.Acte, jour, jour, jour, null), affaire,
            demandeur.Partie, "D", defendeur, "F", ct);
        if (instance is null) return (null, refus);
        await geste.EcrireAsync("UPDATE pcol.Instance SET IdProcedure = @pc, Etat = 'Z', ModifieeLe = @m WHERE Id = @i", ct, new SqlParameter("@pc", pc.Id), new SqlParameter("@m", geste.Maintenant),
            new SqlParameter("@i", instance.Id));
        var (juridiction, procedure) = await ContestationsCreancesV2.QualifsAsync(geste, p.CodeAffaire, ct);
        await geste.EcrireAsync("UPDATE pcol.Instance SET QualiteJuridiction = @j, QualiteProcedure = @p WHERE Id = @i", ct, new SqlParameter("@j", (object?)juridiction ?? DBNull.Value),
            new SqlParameter("@p", (object?)procedure ?? DBNull.Value), new SqlParameter("@i", instance.Id));
        await Parties.ChangerCellesAsync(geste, instance.Id, "D", new Dictionary<string, object?> { ["IdAdresse"] = demandeur.Adresse }, ct);
        await Parties.ChangerCellesAsync(geste, instance.Id, "F", new Dictionary<string, object?> { ["IdAdresse"] = pc.Designation.Length > 0 ? pc.IdAdresse : null, ["IdEntreprise"] = pc.IdEntreprise }, ct);
        await EcrivainChangementJuge.CompleterInstanceAsync(geste, instance.Id, p.Acte, jour, ct);

        bool? accepte = null;
        string? nature = null, deposant = null, nomDeposant = null;
        await using (var r = await geste.LireAsync("SELECT EstAcceptee, NaturePiece, TypeDeposant, NomDeposant FROM pcol.TypeDecision WHERE Code = @t", ct, new SqlParameter("@t", p.TypeDecision)))
            if (await r.ReadAsync(ct))
            {
                accepte = r.IsDBNull(0) ? null : r.GetBoolean(0);
                string? T(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } t ? t : null;
                (nature, deposant, nomDeposant) = (T("NaturePiece"), T("TypeDeposant"), T("NomDeposant"));
            }
        var source = Guid.NewGuid().ToString().ToUpperInvariant();
        var decision = await geste.InsererAsync("pcol.Decision", "Id", new Dictionary<string, object?>
        {
            ["IdInstance"] = instance.Id, ["NumeroOrdre"] = (short)1, ["TypeDecision"] = p.TypeDecision, ["DatePrevue"] = acteurs.DatePrevue, ["NumeroSource"] = source,
            ["IdJuge"] = acteurs.JugeParDefaut, ["IdGreffierAssermente"] = acteurs.Greffier,
            // « Acceptée » donne REJTT (TpgOrdonnance.cs:922) : l'inversion est dans RIG v2, et sur ses trois dernières ordonnances de RIG_DEV.
            ["SensDecision"] = accepte == true ? "REJTT" : "ACCTT",
            ["Categorie"] = "I", ["AvantDireDroit"] = "0", ["Ressort"] = "0", ["Contradictoire"] = "0", ["ExecutionProvisoire"] = "0", ["EtatRedaction"] = "0", ["EtatDiffusion"] = "0",
            ["EtatStabilite"] = "0", ["APieceNumerisee"] = true, ["NaturePiece"] = nature, ["TypeDeposant"] = deposant ?? "AUTRE", ["NomDeposant"] = nomDeposant,
            ["ACopieExecutoireDemandeur"] = false, ["EstPublique"] = false, ["EstDebatPublic"] = false,
        }, ct);
        foreach (var code in p.Evenements)
            await EvenementsProcedureV2.SurvenuAsync(geste, instance.Id, code, jour, avecFutur: true, ct);
        return ((instance, decision), null);
    }

    /// <summary>Les documents d'une PC, rattachés à sa ligne : l'ordonnance, les éditions de ses évènements, l'état des frais, la répartition Chorus, le récapitulatif. Le refus d'une édition
    /// que la V3 ne sait pas produire, sinon null.</summary>
    private static async Task<string?> EditerAsync(GesteEnCours geste, Demande demande, int idLigne, int idFille, string groupe, string numeroFille, Parametrage p,
        CancellationToken ct)
    {
        int instance = 0;
        string role = "", type = "", source = "";
        int? juge = null;
        await using (var r = await geste.LireAsync("""
            SELECT i.Id, i.NumeroRole, j.TypeDecision, j.NumeroSource, j.IdJuge FROM fac.LigneDemandeTresor AS l INNER JOIN pcol.Decision AS j ON j.Id = l.IdDecision
            INNER JOIN pcol.Instance AS i ON i.Id = j.IdInstance WHERE l.Id = @l
            """, ct, new SqlParameter("@l", idLigne)))
            if (await r.ReadAsync(ct)) (instance, role, type, source, juge) = (r.GetInt32(0), FormeLigne.Texte(r, "NumeroRole"), FormeLigne.Texte(r, "TypeDecision"), FormeLigne.Texte(r, "NumeroSource"), CriteresConsultation.EntierDe(r, "IdJuge"));
        if (instance > 0)
        {
            await EtapesInstanceV2.EditionDecisionAsync(geste, idFille, numeroFille, type, source, juge, p.Code.TypeInstance, ct, codeCoffre: false);
            foreach (var (_, evenement) in await SurvenusAsync(geste, instance, ct))
            {
                var calcul = await EditionsEvenementV2.CalculerAsync(geste, new EditionsEvenementV2.Instance(instance, role, null, p.Nature, p.Code.NatAffPart, p.Acte), evenement, "l'ordonnance au Trésor", ct);
                if (calcul.NonRepris is { } nonRepris) return nonRepris;
                foreach (var e in calcul.Editions) await EditionsEvenementV2.DeposerAsync(geste, idFille, e, ct);
            }
        }
        await DocumentsDemandeTresor.DeposerAsync(geste, idLigne, idFille, groupe, CriteresConsultation.OuiNon(Parametre(geste, ParamRecap)) == true, ct);
        await geste.EcrireAsync("""
            INSERT INTO fac.EditionDemandeTresor (IdDemandeTresor, IdLigneDemandeTresor, IdEdition)
            SELECT @d, @l, e.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS e
            WHERE e.DMNED_ID_DMND = @f AND NOT EXISTS (SELECT 1 FROM fac.EditionDemandeTresor AS x WHERE x.IdEdition = e.DMNED_ID_DMNED)
            """, ct, new SqlParameter("@d", demande.Id), new SqlParameter("@l", idLigne), new SqlParameter("@f", idFille));
        return null;
    }

    // ---- Retirer, transmettre, annuler. ----

    private static async Task<IssueGeste> RetirerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (ids, refusIds) = Ids(geste, "o:", "Cochez les PC à retirer dans la vue « " + LecteurDemandesTresor.VuePc + " ».");
        if (refusIds is not null) return refusIds;
        var erreurs = new List<ChampEnErreur>();
        var aRetirer = new List<(Demande Demande, LigneDemande Ligne)>();
        foreach (var id in ids)
        {
            var cle = "o:" + id.ToString(CultureInfo.InvariantCulture);
            if ((await LignesAsync(geste, "l.Id = @x", id, ct)).FirstOrDefault() is not { } ligne || await DemandeAsync(geste, "d.Id = @x", ligne.IdDemande, ct) is not { } demande)
            { erreurs.Add(IssueGeste.Ligne(cle, "Cette PC n'est plus dans une demande au Trésor : relisez la liste.")); continue; }
            var refus = demande.Etat != "E" ? $"La demande au Trésor {demande.Numero} n'est plus « En cours » : aucune PC ne peut plus en être retirée."
                : ligne.Minute.Length > 0 ? $"Une décision judiciaire a été rendue sur cette PC ({ligne.Minute}) : elle ne peut pas être retirée de la demande {demande.Numero}."
                : ligne.Paye != 0 ? $"Cette PC a déjà reçu un paiement du Trésor : elle ne peut pas être retirée de la demande {demande.Numero}." : null;
            if (refus is not null) { erreurs.Add(IssueGeste.Ligne(cle, refus)); continue; }
            aRetirer.Add((demande, ligne));
        }
        if (aRetirer.Count == 0) return Refus(erreurs, "Aucune PC à retirer.");
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var (demande, ligne) in aRetirer)
        {
            await geste.EcrireAsync("UPDATE fac.LigneDemandeTresor SET IdDecision = NULL WHERE Id = @l", ct, new SqlParameter("@l", ligne.Id));
            if (await LibererAsync(geste, ligne, ct) is { } refus) return IssueGeste.Refuser(refus);
            foreach (var table in new[] { "fac.FactureDemandeTresor", "fac.EditionDemandeTresor" })
                await geste.EcrireAsync($"DELETE FROM {table} WHERE IdLigneDemandeTresor = @l", ct, new SqlParameter("@l", ligne.Id));
            await geste.EcrireAsync("DELETE FROM fac.LigneDemandeTresor WHERE Id = @l", ct, new SqlParameter("@l", ligne.Id));
            var derniere = (await LignesAsync(geste, "l.IdDemandeTresor = @x", demande.Id, ct)).Count == 0;
            if (derniere) await AnnuleeAsync(geste, demande.Id, ct);
            var suite = derniere ? " (demande annulée : c'était sa dernière PC)" : "";
            var libelle = $"Retrait de la PC {ligne.NumPc} de la demande d'ordonnance TPG numéro {demande.Numero}{suite}";
            if ((await DemandeAvecAffaireAsync(geste, libelle, demande.IdProcessus, ct)).Refus is { } refusRetrait) return IssueGeste.Refuser(refusRetrait);
            traces.Add(new TraceGeste("demande", libelle, demande.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Pc = ligne.NumPc, Montant = ligne.Demande }, new { Etat = derniere ? "A" : "E" }));
            faits.Add($"PC {ligne.NumPc} retirée de la demande {demande.Numero}{suite}");
        }
        return new IssueGeste.Fait(string.Join(" ; ", faits) + "." + Rouges(erreurs), [.. traces], [.. aRetirer.Select(a => "d:" + a.Demande.Id.ToString(CultureInfo.InvariantCulture)).Distinct()]) { Erreurs = [.. erreurs] };
    }

    private static async Task<IssueGeste> TransmettreAsync(GesteEnCours geste, CancellationToken ct)
        => await SurDemandesAsync(geste, async demande =>
        {
            if (demande.Etat != "E") return ($"La demande {demande.Numero} est déjà « {EtatEnClair(demande)} » : seule une demande « En cours » se transmet.", null, null);
            var sansMinute = (await LignesAsync(geste, "l.IdDemandeTresor = @x", demande.Id, ct)).Count(l => l.Minute.Length == 0);
            await geste.EcrireAsync("UPDATE fac.DemandeTresor SET Etat = 'T', TransmiseLe = @m WHERE Id = @d", ct, new SqlParameter("@m", geste.Maintenant), new SqlParameter("@d", demande.Id));
            return (null, $"Demande {demande.Numero} transmise" + (sansMinute > 0 ? $" ({sansMinute} PC sans décision rendue)" : ""),
                new TraceGeste("demande", $"Transmission de la demande d'ordonnance TPG numéro {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), "a modifie", new { Etat = "E" }, new { Etat = "T" }));
        }, ct);

    private static async Task<IssueGeste> AnnulerAsync(GesteEnCours geste, CancellationToken ct)
        => await SurDemandesAsync(geste, async demande =>
        {
            if (demande.Etat != "E") return ($"La demande {demande.Numero} est « {EtatEnClair(demande)} » : seule une demande « En cours » s'annule.", null, null);
            var lignes = await LignesAsync(geste, "l.IdDemandeTresor = @x", demande.Id, ct);
            if (lignes.Any(l => l.Minute.Length > 0))
                return ("Une décision judiciaire a été rendue sur une PC de cette demande : ni la demande ni les PC qu'elle contient ne peuvent plus être annulées.", null, null);
            await geste.EcrireAsync("UPDATE fac.LigneDemandeTresor SET IdDecision = NULL WHERE IdDemandeTresor = @d", ct, new SqlParameter("@d", demande.Id));
            foreach (var ligne in lignes)
                if (await LibererAsync(geste, ligne, ct) is { } refus) throw new AnnulationImpossible(refus);
            await AnnuleeAsync(geste, demande.Id, ct);
            var libelle = $"Annulation de la demande d'ordonnance TPG numéro {demande.Numero}";
            if ((await DemandeAvecAffaireAsync(geste, libelle, demande.IdProcessus, ct)).Refus is { } refusAnnulation) throw new AnnulationImpossible(refusAnnulation);
            return (null, $"Demande {demande.Numero} annulée ({lignes.Count} ordonnance{(lignes.Count > 1 ? "s supprimées, leurs" : " supprimée, ses")} numéros rendus)",
                new TraceGeste("demande", libelle, demande.Id.ToString(CultureInfo.InvariantCulture), "a modifie", new { Etat = "E" }, new { Etat = "A" }));
        }, ct);

    /// <summary>Un numéro que la numérotation refuse de reprendre : tout le geste s'annule, avec son motif.</summary>
    private sealed class AnnulationImpossible(string motif) : Exception(motif);

    private static async Task<IssueGeste> SurDemandesAsync(GesteEnCours geste, Func<Demande, Task<(string? Refus, string? Fait, TraceGeste? Trace)>> jouer, CancellationToken ct)
    {
        var (ids, refusIds) = Ids(geste, "d:", "Cochez une demande dans la vue « " + LecteurDemandesTresor.VueSuivi + " ».");
        if (refusIds is not null) return refusIds;
        var erreurs = new List<ChampEnErreur>();
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        try
        {
            foreach (var id in ids)
            {
                var cle = "d:" + id.ToString(CultureInfo.InvariantCulture);
                if (await DemandeAsync(geste, "d.Id = @x", id, ct) is not { } demande) { erreurs.Add(IssueGeste.Ligne(cle, "Cette demande au Trésor n'existe plus : relisez la liste.")); continue; }
                var (refus, fait, trace) = await jouer(demande);
                if (refus is not null) { erreurs.Add(IssueGeste.Ligne(cle, refus)); continue; }
                faits.Add(fait!);
                traces.Add(trace!);
            }
        }
        catch (AnnulationImpossible e) { return IssueGeste.Refuser(e.Message); }
        if (faits.Count == 0) return Refus(erreurs, "Aucune demande à traiter.");
        return new IssueGeste.Fait(string.Join(" ; ", faits) + "." + Rouges(erreurs), [.. traces], [.. ids.Select(i => "d:" + i.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. erreurs] };
    }

    /// <summary>Supprime l'ordonnance de la ligne et rend ses numéros (TpgOrdonnance.LibererInstance) ; le refus de la numérotation, sinon null. Ses demandes restent : leur rôle est
    /// retiré et leur nom dit la suppression (Instance.cs:4612-4645).</summary>
    private static async Task<string?> LibererAsync(GesteEnCours geste, LigneDemande ligne, CancellationToken ct)
    {
        if (ligne.IdInstance is not { } instance || await EcrivainPcDemandeesTpg.OrdonnanceDeLInstanceAsync(geste, instance, ct) is not { } ordonnance) return null;
        await geste.EcrireAsync("""
            UPDATE rcs.Demande SET Numeros = NULLIF(LTRIM(RTRIM(REPLACE(Numeros, @role, ''))), ''), Nom = LEFT(N'Instance  supprimée : ' + Nom, 255)
            WHERE Id IN (SELECT IdDemande FROM rcs.DemandeObjet WHERE IdInstance = @i)
            """, ct, new SqlParameter("@i", instance), new SqlParameter("@role", ordonnance.Role));
        return await EcrivainPcDemandeesTpg.SupprimerOrdonnanceAsync(geste, ordonnance, ligne.NumPc, ct, MotifRendu);
    }

    private static async Task AnnuleeAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
        => await geste.EcrireAsync("UPDATE fac.DemandeTresor SET Etat = 'A', AnnuleeLe = @m, IdCompteAnnulation = @a WHERE Id = @d", ct, new SqlParameter("@m", geste.Maintenant),
            new SqlParameter("@a", (object?)await DemandesRcs.CompteAsync(geste, ct) ?? DBNull.Value), new SqlParameter("@d", idDemande));

    // ---- Payer. ----

    private static async Task<IssueGeste> PayerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var lesIds = geste.Demande.Ids.Distinct().ToList();
        var parPc = lesIds.Count > 0 && lesIds.All(i => i.StartsWith("o:", StringComparison.Ordinal));
        var (ids, refusIds) = Ids(geste, parPc ? "o:" : "d:", "Cochez la demande payée, ou ses PC dans la vue « " + LecteurDemandesTresor.VuePc + " » pour saisir un montant par PC.");
        if (refusIds is not null) return refusIds;
        if (!parPc && ids.Count > 1) return IssueGeste.Refuser("Un paiement règle une seule demande : cochez-en une seule.");
        var lignes = new List<LigneDemande>();
        foreach (var id in ids) lignes.AddRange(await LignesAsync(geste, parPc ? "l.Id = @x" : "l.IdDemandeTresor = @x", id, ct));
        if (lignes.Count == 0) return IssueGeste.Refuser("Cette demande au Trésor n'a aucune PC : relisez la liste.");
        if (lignes.Select(l => l.IdDemande).Distinct().Count() > 1) return IssueGeste.Refuser("Un paiement règle une seule demande : les PC cochées sont dans plusieurs demandes.");
        var demande = (await DemandeAsync(geste, "d.Id = @x", lignes[0].IdDemande, ct))!;
        if (demande.Etat != "T") return IssueGeste.Refuser($"La demande {demande.Numero} est « {EtatEnClair(demande)} » : seule une demande « Transmise » se paie.");
        var toutes = await LignesAsync(geste, "l.IdDemandeTresor = @x", demande.Id, ct);

        var erreurs = new List<ChampEnErreur>();
        var montants = new List<(LigneDemande Ligne, decimal Montant)>();
        foreach (var ligne in lignes)
        {
            if (!parPc) { if (ligne.Reste > 0) montants.Add((ligne, ligne.Reste)); continue; }
            var cle = "o:" + ligne.Id.ToString(CultureInfo.InvariantCulture);
            var saisi = geste.Demande.Valeurs.GetValueOrDefault(GesteEcran.Cle(LecteurDemandesTresor.SaisieMontant, cle));
            var montant = string.IsNullOrWhiteSpace(saisi) ? ligne.Reste : CriteresConsultation.Montant(saisi);
            if (montant is null) erreurs.Add(IssueGeste.Ligne(cle, $"« {saisi} » n'est pas un montant."));
            else if (montant <= 0) erreurs.Add(IssueGeste.Ligne(cle, ligne.Reste <= 0 && string.IsNullOrWhiteSpace(saisi) ? "Cette PC est déjà soldée par le Trésor." : "Le montant reçu doit être supérieur à zéro."));
            else montants.Add((ligne, Math.Round(montant.Value, 2)));
        }
        var mode = EcrivainNouvelleInstance.Code(Parametre(geste, ParamMode));
        string? typeMode = null;
        if (mode.Length == 0) erreurs.Add(new ChampEnErreur(ParamMode, "Choisissez le mode de paiement."));
        else
        {
            await using var r = await geste.LireAsync("SELECT TypeMode FROM fac.ModePaiement WHERE Code = @m AND EstActif = 1", ct, new SqlParameter("@m", mode));
            if (await r.ReadAsync(ct)) typeMode = FormeLigne.Texte(r, "TypeMode").Trim();
            else erreurs.Add(new ChampEnErreur(ParamMode, $"Le mode de paiement « {mode} » n'existe pas ou n'est plus actif."));
        }
        var date = geste.Maintenant.Date;
        if (typeMode == "VI")
        {
            if (CriteresConsultation.Date(Parametre(geste, ParamVirement)) is not { } virement) erreurs.Add(new ChampEnErreur(ParamVirement, "Indiquez la date du virement."));
            else if (virement.Date > date) erreurs.Add(new ChampEnErreur(ParamVirement, "La date du virement ne peut pas être dans le futur."));
            else date = virement.Date;
        }
        var banque = Parametre(geste, ParamBanque);
        if (string.IsNullOrWhiteSpace(banque) && await FacturationV2.ReglageAsync(geste, "EXPRESSO_USE_CHAMP_BANQUE", ct) is "1" or "True" && typeMode is not null and not "ES")
            erreurs.Add(new ChampEnErreur(ParamBanque, "Indiquez la banque."));
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} erreurs, en rouge : le paiement n'est pas enregistré.", erreurs);
        if (montants.Count == 0) return IssueGeste.Refuser($"La demande {demande.Numero} est déjà soldée par le Trésor.");

        int tpg;
        string libelleTpg;
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id, Libelle FROM fac.PayeurNomme WHERE Abrege = 'TPG' ORDER BY Id", ct))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Le payeur « TPG » n'est pas paramétré sur ce greffe : le paiement ne peut pas être enregistré.");
            (tpg, libelleTpg) = (r.GetInt32(0), FormeLigne.Texte(r, "Libelle").Trim());
        }
        var payeur = Parametre(geste, ParamPayeur) is { Length: > 0 } saisiPayeur ? saisiPayeur : libelleTpg;
        var agent = await DemandesRcs.CompteAsync(geste, ct);
        var (arrivee, _, refusArrivee) = await CreationV2.CreerArriveeAsync(geste, "AUT", ct);
        if (arrivee is null) return IssueGeste.Refuser(refusArrivee!);
        var affaire = await geste.InsererAsync("rcs.Affaire", "Id", new Dictionary<string, object?> { ["CreeLe"] = geste.Maintenant, ["Libelle"] = $"Paiement TPG # {demande.Numero}", ["IdCompteCreateur"] = agent }, ct);
        var total = montants.Sum(m => m.Montant);
        var encaissement = await GestesGestionCommerciale.InsererEncaissementAsync(geste, total, date, mode, Parametre(geste, ParamTitre), banque, payeur, Parametre(geste, ParamCommentaire), arrivee, agent, ct);
        var clore = CriteresConsultation.OuiNon(Parametre(geste, ParamClore)) == true;   // fix-ok: la case arrive en « oui » comme en « true », l'égalité littérale l'ignorait
        foreach (var (ligne, montant) in montants)
        {
            var ventilation = await GestesGestionCommerciale.InsererVentilationAsync(geste, encaissement, affaire, ligne.Client, tpg, montant, geste.Maintenant.Date, ct);
            await geste.InsererAsync("fac.PaiementTresor", "Id", new Dictionary<string, object?> { ["IdLigneDemandeTresor"] = ligne.Id, ["IdVentilation"] = ventilation, ["PayeLe"] = geste.Maintenant, ["IdCompte"] = agent }, ct);
            await geste.EcrireAsync("UPDATE fac.LigneDemandeTresor SET TotalPaye = ISNULL(TotalPaye, 0) + @m WHERE Id = @l", ct, new SqlParameter("@m", montant), new SqlParameter("@l", ligne.Id));
            if (clore) await geste.EcrireAsync("UPDATE fac.Client SET Statut = 'S' WHERE Id = @c", ct, new SqlParameter("@c", ligne.Client));
        }
        var payee = toutes.Sum(l => l.Paye) + total >= toutes.Sum(l => l.Demande);
        if (payee) await geste.EcrireAsync("UPDATE fac.DemandeTresor SET Etat = 'P' WHERE Id = @d", ct, new SqlParameter("@d", demande.Id));
        var jour = date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var libelle = $"Paiement de la demande d'ordonnance TPG numéro {demande.Numero} - {CriteresConsultation.Euros(total)} le {jour}";
        if ((await DemandeAvecAffaireAsync(geste, libelle, demande.IdProcessus, ct)).Refus is { } refusPaiement) return IssueGeste.Refuser(refusPaiement);
        return new IssueGeste.Fait($"Demande {demande.Numero} : {CriteresConsultation.Euros(total)} reçus le {jour}, encaissement n° {encaissement}{(payee ? ", demande payée" : ", demande encore en attente")}" +
                (clore ? $", {montants.Count} compte{(montants.Count > 1 ? "s clôturés" : " clôturé")}." : "."),
            [
                new TraceGeste("encaissement", $"l'encaissement n° {encaissement}", encaissement.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Demande = demande.Numero, Montant = total, Mode = mode, Date = jour }),
                new TraceGeste("demande", libelle, demande.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { Etat = "T" }, new { Etat = payee ? "P" : "T", Recu = toutes.Sum(l => l.Paye) + total }),
            ], ["d:" + demande.Id.ToString(CultureInfo.InvariantCulture)]);
    }

    // ---- Rééditer. ----

    private static async Task<IssueGeste> ReediterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var lignes = new List<LigneDemande>();
        foreach (var cle in geste.Demande.Ids.Distinct())
        {
            if (cle.Length < 3 || !int.TryParse(cle.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var id) || cle[..2] is not ("d:" or "o:"))
                return IssueGeste.Refuser("Cochez des demandes ou des PC de demandes pour rééditer leurs documents.");
            lignes.AddRange(await LignesAsync(geste, cle[0] == 'd' ? "l.IdDemandeTresor = @x" : "l.Id = @x", id, ct));
        }
        lignes = [.. lignes.DistinctBy(l => l.Id)];
        if (lignes.Count == 0) return IssueGeste.Refuser("Aucune PC dont rééditer les documents : cochez une demande ou ses PC.");
        var numeros = string.Join(", ", lignes.Select(l => l.NumPc));
        var (mere, refusMere) = await DemandeAvecAffaireAsync(geste, $"Réédition des documents pour les PCs {numeros}", null, ct);
        if (refusMere is not null) return IssueGeste.Refuser(refusMere);
        var editions = new List<EditionGeste>();
        var groupe = Guid.NewGuid().ToString().ToUpperInvariant();   // un seul groupe d'impression pour tout le geste
        foreach (var ligne in lignes)
        {
            var demande = (await DemandeAsync(geste, "d.Id = @x", ligne.IdDemande, ct))!;
            var typeInstance = ligne.IdInstance is { } i ? await RelancesRsurv.Scalaire(geste, "SELECT TypeAffaire FROM pcol.Instance WHERE Id = @i", ct, new SqlParameter("@i", i)) as string : null;
            Parametrage? parametrage = null;
            foreach (var jc in new[] { false, true })
                if ((await ParametrageAsync(geste, jc, ct)).Parametrage is { } p && (parametrage is null || p.CodeAffaire == typeInstance)) parametrage = p;
            if (parametrage is null) return IssueGeste.Refuser((await ParametrageAsync(geste, false, ct)).Refus!);
            var (fille, numeroFille) = await FilleExistanteAsync(geste, ligne, ct);
            if (fille == 0)
            {
                (fille, numeroFille, var refus) = await FilleAsync(geste, ligne.IdPc, ligne.NumPc, ligne.IdInstance, ligne.IdDecision, mere, ct);
                if (refus is not null) return IssueGeste.Refuser(refus);
            }
            var derniere = await RelancesRsurv.Scalaire(geste, "SELECT ISNULL(MAX(DMNED_ID_DMNED), 0) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @f", ct, new SqlParameter("@f", fille)) as int? ?? 0;
            if (await EditerAsync(geste, demande, ligne.Id, fille, groupe, numeroFille!, parametrage, ct) is { } refusEdition) return IssueGeste.Refuser(refusEdition);
            await MarquerPrecedentesAsync(geste, fille, derniere, ct);
            editions.AddRange((await EditionsV2.DuGesteAsync(geste, [fille], ct)).Where(e => e.IdEdition > derniere));
        }
        return new IssueGeste.Fait($"Documents réédités pour {lignes.Count} PC : {numeros}.",
            [new TraceGeste("demande", $"Réédition des documents pour les PC {numeros}", mere.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Editions = editions.Count })], geste.Demande.Ids) { Editions = [.. editions] };
    }

    // ---- Les demandes du processus. ----

    // fix-ok: 20 demandes OTPG de RIG_DEV tirées au hasard (01/01/2027) : chaque geste y laisse SA demande, avec son affaire, rattachée à celle de la création ; la V3 n'en écrivait qu'une trace
    /// <summary>La demande qu'un geste laisse (CloturerDemandeAndRecreate, PROC_ORDOTPG.cs:1378) : validée, nommée, dans une affaire à elle, sous la demande de création.</summary>
    private static async Task<(int Id, string? Refus)> DemandeAvecAffaireAsync(GesteEnCours geste, string nom, int? mere, CancellationToken ct)
    {
        var (id, _, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, Processus, nom, ct);
        if (refus is not null) return (0, refus);
        var affaire = await geste.InsererAsync("rcs.Affaire", "Id", new Dictionary<string, object?>
        {
            ["CreeLe"] = geste.Maintenant, ["Libelle"] = "Affaire créée le " + geste.Maintenant.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture), ["IdCompteCreateur"] = await DemandesRcs.CompteAsync(geste, ct),
        }, ct);
        await geste.EcrireAsync("UPDATE rcs.Demande SET IdAffaire = @a WHERE Id = @d", ct, new SqlParameter("@a", affaire), new SqlParameter("@d", id));
        await EditionsV2.LierAsync(geste, id, mere, [], ct);
        return (id, null);
    }

    /// <summary>La demande d'une PC (SauverLiensEditionsApresTableau) : l'affaire, le rôle et les numéros de l'instance, liée à l'instance, la PC, ses évènements et sa décision.</summary>
    private static async Task<(int Id, string? Numero, string? Refus)> FilleAsync(GesteEnCours geste, int idPc, string numPc, int? idInstance, int? idDecision, int? mere, CancellationToken ct)
    {
        string role = "", repertoire = "", nom = "";
        int? affaire = null;
        if (idInstance is { } i)
            await using (var r = await geste.LireAsync("SELECT NumeroRole, NumeroRepertoire, NomCourant, IdAffaire FROM pcol.Instance WHERE Id = @i", ct, new SqlParameter("@i", i)))
                if (await r.ReadAsync(ct)) (role, repertoire, nom, affaire) = (FormeLigne.Texte(r, "NumeroRole").Trim(), FormeLigne.Texte(r, "NumeroRepertoire").Trim(), FormeLigne.Texte(r, "NomCourant").Trim(), CriteresConsultation.EntierDe(r, "IdAffaire"));
        var (fille, numero, refus) = await EditionsV2.DemandeValideeAsync(geste, Processus, new EditionsV2.ObjetDemande(affaire, $"PC {numPc} - {nom}", role,
            string.Join(" ", new[] { role, repertoire, numPc }.Where(x => x.Length > 0)), DemandesRcs.Procedure, idPc.ToString(CultureInfo.InvariantCulture)), ct);
        if (refus is not null) return (0, null, refus);
        var liens = new List<(string, string)>();
        if (idInstance is { } instance)
        {
            liens.Add((DemandesRcs.Instance, instance.ToString(CultureInfo.InvariantCulture)));
            liens.AddRange((await SurvenusAsync(geste, instance, ct)).Select(e => (DemandesRcs.Evenement, e.Id.ToString(CultureInfo.InvariantCulture))));
        }
        if (idDecision is { } decision) liens.Add((DemandesRcs.Decision, decision.ToString(CultureInfo.InvariantCulture)));
        await EditionsV2.LierAsync(geste, fille, mere, liens, ct);
        return (fille, numero, null);
    }

    /// <summary>Les évènements survenus de l'instance, dans leur ordre : ceux dont les éditions partent avec l'ordonnance (ListeEvenementsProcedureSurvenus, PROC_ORDOTPG.cs:784).</summary>
    private static async Task<List<(int Id, EditionsEvenementV2.Evenement Evenement)>> SurvenusAsync(GesteEnCours geste, int instance, CancellationToken ct)
    {
        var survenus = new List<(int, EditionsEvenementV2.Evenement)>();
        await using var r = await geste.LireAsync("SELECT Id, TypeEvenement, NumeroSource, DateEvenement, NumeroOrdre, APieceNumerisee FROM pcol.Evenement WHERE IdInstance = @i AND EstSurvenu = 1 ORDER BY NumeroOrdre, Id", ct,
            new SqlParameter("@i", instance));
        while (await r.ReadAsync(ct))
            survenus.Add((r.GetInt32(0), new EditionsEvenementV2.Evenement(FormeLigne.Texte(r, "TypeEvenement").Trim(), FormeLigne.Texte(r, "NumeroSource").Trim(), FormeLigne.DateDe(r, "DateEvenement"),
                r["NumeroOrdre"] as short?, r.GetBoolean(5)) { Id = r.GetInt32(0) }));
        return survenus;
    }

    /// <summary>La demande qui porte déjà les documents de cette PC, la plus ancienne (_TrouverDemandeFilleExistante, PROC_ORDOTPG.cs:946) : la réédition y ajoute les siens ; 0 sans elle.</summary>
    private static async Task<(int Id, string? Numero)> FilleExistanteAsync(GesteEnCours geste, LigneDemande ligne, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) d.Id, d.NumeroDemande FROM fac.EditionDemandeTresor AS t INNER JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMNED = t.IdEdition INNER JOIN rcs.DemandeLiee AS d ON d.Id = e.DMNED_ID_DMND
            WHERE t.IdLigneDemandeTresor = @l AND d.IdDemandeMere IS NOT NULL AND d.Etat <> 'X'
              AND NOT EXISTS (SELECT 1 FROM rcs.DemandeObjet AS o WHERE o.IdDemande = d.Id AND o.IdProcedure <> @pc) ORDER BY d.Id
            """, ct, new SqlParameter("@l", ligne.Id), new SqlParameter("@pc", ligne.IdPc));
        return await r.ReadAsync(ct) ? (r.GetInt32(0), FormeLigne.Texte(r, "NumeroDemande").Trim()) : (0, null);
    }

    /// <summary>Chaque document réédité désigne celui qu'il remplace (_MarquerGenerationsPrecedentes, PROC_ORDOTPG.cs:997) : même modèle, même destinataire, même libellé jusqu'à sa date ;
    /// le plus récent d'abord, chacun une seule fois. L'ancien passe alors en grisé dans les éditions.</summary>
    private static async Task MarquerPrecedentesAsync(GesteEnCours geste, int fille, int derniere, CancellationToken ct)
        => await geste.EcrireAsync("""
            WITH x AS (SELECT e.DMNED_ID_DMNED AS Id, IIF(e.DMNED_ID_DMNED > @n, 1, 0) AS Neuve, c.Cle,
                              ROW_NUMBER() OVER (PARTITION BY IIF(e.DMNED_ID_DMNED > @n, 1, 0), c.Cle ORDER BY IIF(e.DMNED_ID_DMNED > @n, e.DMNED_ID_DMNED, -e.DMNED_ID_DMNED)) AS Rang
                       FROM v2.DEMANDE_EDITION AS e
                       CROSS APPLY (SELECT CONCAT(e.DMNED_CODE_MAQUETTE, '|', e.DMNED_TYPE_DESTINATAIRE, '|', e.DMNED_VALEUR_ID_DESTINATAIRE, '|',
                                        LEFT(e.DMNED_LIBELLE_DOCUMENT, ISNULL(NULLIF(CHARINDEX(' du ', e.DMNED_LIBELLE_DOCUMENT), 0) - 1, 4000))) AS Cle) AS c
                       WHERE e.DMNED_ID_DMND = @f)
            UPDATE v2.DEMANDE_EDITION SET DMNED_ID_DMNED_REEDITEE = a.Id FROM v2.DEMANDE_EDITION INNER JOIN x AS n ON n.Id = DMNED_ID_DMNED AND n.Neuve = 1
            INNER JOIN x AS a ON a.Neuve = 0 AND a.Cle = n.Cle AND a.Rang = n.Rang
            """, ct, new SqlParameter("@f", fille), new SqlParameter("@n", derniere));

    // ---- Lectures. ----

    private static string Parametre(GesteEnCours geste, string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";

    private static (List<int> Ids, IssueGeste? Refus) Ids(GesteEnCours geste, string prefixe, string vide)
    {
        var ids = new List<int>();
        foreach (var cle in geste.Demande.Ids.Distinct())
            if (cle.StartsWith(prefixe, StringComparison.Ordinal) && int.TryParse(cle.AsSpan(prefixe.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id)) ids.Add(id);
            else return ([], IssueGeste.Refuser(vide));
        return ids.Count == 0 ? (ids, IssueGeste.Refuser(vide)) : (ids, null);
    }

    private static IssueGeste Refus(List<ChampEnErreur> erreurs, string vide) => erreurs.Count == 0 ? IssueGeste.Refuser(vide)
        : IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} lignes refusées, en rouge : rien n'est modifié.", erreurs);

    private static string Rouges(List<ChampEnErreur> erreurs) => erreurs.Count == 0 ? "" : $" {erreurs.Count} ligne{(erreurs.Count > 1 ? "s refusées" : " refusée")}, en rouge.";

    private static string EtatEnClair(Demande d) => LecteurDemandesTresor.Etats.GetValueOrDefault(d.Etat, d.Etat);

    private static async Task<Demande?> DemandeAsync(GesteEnCours geste, string condition, object valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) d.Id, d.NumeroDemande, d.Etat, d.ValideeLe, d.TransmiseLe, d.IdDemande FROM fac.DemandeTresor AS d WITH (UPDLOCK, HOLDLOCK)
            WHERE d.Nature = N'ProcedureCollective' AND {condition}
            """, ct, new SqlParameter("@x", valeur));
        return await r.ReadAsync(ct) ? new Demande(r.GetInt32(0), FormeLigne.Texte(r, "NumeroDemande").Trim(), FormeLigne.Texte(r, "Etat").Trim(), r.GetDateTime(3), FormeLigne.DateDe(r, "TransmiseLe"),
            CriteresConsultation.EntierDe(r, "IdDemande")) : null;
    }

    private static async Task<List<LigneDemande>> LignesAsync(GesteEnCours geste, string condition, int valeur, CancellationToken ct)
    {
        var lignes = new List<LigneDemande>();
        await using var r = await geste.LireAsync($"""
            SELECT l.Id, l.IdDemandeTresor, l.IdProcedure, p.NumeroProcedure, p.IdClient, l.IdDecision, j.IdInstance, j.NumeroRepertoire, l.TotalDemande, l.TotalPaye
            FROM fac.LigneDemandeTresor AS l INNER JOIN pcol.ProcedureCollective AS p ON p.Id = l.IdProcedure
            LEFT JOIN pcol.Decision AS j ON j.Id = l.IdDecision WHERE {condition} ORDER BY p.NumeroProcedure, l.Id
            """, ct, new SqlParameter("@x", valeur));
        while (await r.ReadAsync(ct))
            lignes.Add(new LigneDemande(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), FormeLigne.Texte(r, "NumeroProcedure").Trim(), CriteresConsultation.EntierDe(r, "IdClient") ?? 0,
                CriteresConsultation.EntierDe(r, "IdDecision"), CriteresConsultation.EntierDe(r, "IdInstance"), FormeLigne.Texte(r, "NumeroRepertoire").Trim(),
                CriteresConsultation.Decimal(r, "TotalDemande") ?? 0m, CriteresConsultation.Decimal(r, "TotalPaye") ?? 0m));
        return lignes;
    }

    private static async Task<Pc?> PcAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) p.Id, p.NumeroProcedure, c.Nom, i.Denomination, i.Prenom, i.Patronyme, i.Civilite, p.IdIdentite, ISNULL(i.IdAdresse, p.IdAdresse) AS IdAdresse,
                   (SELECT TOP (1) g.IdMagistrat FROM pcol.JugeDesigne AS g WHERE g.IdProcedure = p.Id AND g.EstMissionTerminee = 0 AND g.FonctionOrgane IN ('JC', 'JCT') ORDER BY g.Ordre, g.Id) AS Juge
            FROM pcol.ProcedureCollective AS p INNER JOIN fac.ClientNomme AS c ON c.Id = p.IdClient LEFT JOIN rcs.Identite AS i ON i.Id = p.IdIdentite
            WHERE p.IdClient = @c ORDER BY p.Id
            """, ct, new SqlParameter("@c", client));
        if (!await r.ReadAsync(ct)) return null;
        var designation = FormeLigne.Texte(r, "Denomination").Trim();
        if (designation.Length == 0) designation = $"{FormeLigne.Texte(r, "Prenom")} {FormeLigne.Texte(r, "Patronyme")}".Trim();
        return new Pc(r.GetInt32(0), FormeLigne.Texte(r, "NumeroProcedure").Trim(), client, FormeLigne.Texte(r, "Nom").Trim(), designation, FormeLigne.Texte(r, "Civilite").Trim(),
            CriteresConsultation.EntierDe(r, "IdAdresse"), CriteresConsultation.EntierDe(r, "IdIdentite"), CriteresConsultation.EntierDe(r, "Juge"));
    }

    /// <summary>Les factures (<c>f</c>) et les encaissements (<c>v</c>) du compte au payeur TPG, ni demandés par l'Expresso ni portés par une demande vivante (TpgOrdonnance.AddEcritures).</summary>
    private const string FacturesADemander = $"f.IdClient = @c AND f.IdPayeur = @tpg AND f.DateDemandeTresor IS NULL AND NOT {LecteurDemandesTresor.FactureActive}";
    private const string VentilationsADemander = $"v.IdClient = @c AND v.IdPayeur = @tpg AND v.DateDemandeTresor IS NULL AND NOT {LecteurDemandesTresor.VentilationActive}";

    private static async Task<((int Nombre, decimal Montant) Factures, (int Nombre, decimal Montant) Ventilations)> EcrituresAsync(GesteEnCours geste, int client, int tpg, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT fa.Nombre, fa.Montant, ve.Nombre, ve.Montant
            FROM (SELECT COUNT(*) AS Nombre, ISNULL(SUM(f.MontantTtc), 0) AS Montant FROM fac.Facture AS f WHERE {FacturesADemander}) AS fa
            CROSS JOIN (SELECT COUNT(*) AS Nombre, ISNULL(SUM(v.Montant), 0) AS Montant FROM fac.Ventilation AS v WHERE {VentilationsADemander}) AS ve
            """, ct, new SqlParameter("@c", client), new SqlParameter("@tpg", tpg));
        await r.ReadAsync(ct);
        return ((r.GetInt32(0), Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture)), (r.GetInt32(2), Convert.ToDecimal(r.GetValue(3), CultureInfo.InvariantCulture)));
    }

    private static async Task<decimal> MontantAsync(GesteEnCours geste, int client, int tpg, CancellationToken ct)
    {
        var (factures, ventilations) = await EcrituresAsync(geste, client, tpg, ct);
        return factures.Montant - ventilations.Montant;
    }

    /// <summary>La PC est déjà dans une demande non soldée, de ce processus ou de l'Expresso (TpgDemandeTresor.MotifRefusAjout) : la phrase de RIG v2, sinon null.</summary>
    private static async Task<string?> DejaDemandeeAsync(GesteEnCours geste, int idPc, int client, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.NumeroDemande, d.Etat, d.ValideeLe, d.TransmiseLe FROM fac.LigneDemandeTresor AS l INNER JOIN fac.DemandeTresor AS d ON d.Id = l.IdDemandeTresor
            WHERE l.IdProcedure = @pc AND d.Etat IN ('E', 'T') ORDER BY d.Id DESC
            """, ct, new SqlParameter("@pc", idPc)))
            if (await r.ReadAsync(ct))
            {
                var validee = FormeLigne.Date(FormeLigne.DateDe(r, "ValideeLe"));
                var ou = FormeLigne.Texte(r, "Etat").Trim() == "E" ? $"en cours, demande du {validee}"
                    : FormeLigne.DateDe(r, "TransmiseLe") is { } t ? $"transmise le {FormeLigne.Date(t)}" : $"transmise, demande du {validee}";
                return $"Cette PC est déjà dans la demande au Trésor n° {FormeLigne.Texte(r, "NumeroDemande").Trim()} ({ou}). Elle ne pourra être redemandée que lorsque cette demande sera payée ou annulée.";
            }
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) g.Jour FROM (SELECT f.DateDemandeTresor AS Jour, SUM(f.MontantTtc) AS Montant FROM fac.Facture AS f WHERE f.IdClient = @c AND f.DateDemandeTresor IS NOT NULL
                AND NOT EXISTS (SELECT 1 FROM fac.FactureDemandeTresor AS te WHERE te.NumeroFacture = f.NumeroFacture) GROUP BY f.DateDemandeTresor) AS g
            OUTER APPLY (SELECT SUM(v.Montant) AS Regle FROM fac.Ventilation AS v INNER JOIN fac.PayeurNomme AS p ON p.Id = v.IdPayeur
                         WHERE v.IdClient = @c AND p.Abrege = 'TPG' AND v.DateDemandeTresor = g.Jour) AS x
            WHERE g.Montant > 0 AND g.Montant > ISNULL(x.Regle, 0) ORDER BY g.Jour DESC
            """, ct, new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct))
                return $"Cette PC est déjà dans une demande au Trésor du {FormeLigne.Date(FormeLigne.DateDe(r, "Jour"))}, faite dans l'ancien processus et non soldée. Elle ne pourra être redemandée que lorsque " +
                       "cette demande sera réglée.";
        return null;
    }

    /// <summary>Le greffier choisi ; à défaut, celui dont le réglage ORDOTPG_NOM_SIGNATAIRE_REQUETE contient le nom et le prénom, sinon celui de la dernière ordonnance au Trésor.</summary>
    private static async Task<(int? Id, string? Refus)> GreffierAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (Parametre(geste, ParamGreffier) is { Length: > 0 } saisi)
            return await InjonctionsIsurv.PersonneAsync(geste, "ref.GreffierAssermente", "Id", "Abrege", "EstActif", EcrivainNouvelleInstance.Code(saisi), ct) is { } id ? (id, null)
                : (null, $"Aucun greffier en activité n'a l'abrégé « {saisi} ».");
        if (await FacturationV2.ReglageAsync(geste, "ORDOTPG_NOM_SIGNATAIRE_REQUETE", ct) is { Length: > 0 } signataire
            && await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) Id FROM ref.GreffierAssermente
                WHERE EstActif = 1 AND LEN(Nom) > 0 AND LEN(Prenom) > 0 AND CHARINDEX(Nom, @s) > 0 AND CHARINDEX(Prenom, @s) > 0 ORDER BY Id
                """, ct, new SqlParameter("@s", signataire)) is int nomme) return (nomme, null);
        var code = await FacturationV2.ReglageAsync(geste, "ORDOTPG_CODE_AFFAIRE", ct) ?? CodeParDefaut(false);
        return await RelancesRsurv.Scalaire(geste, """
            SELECT TOP (1) j.IdGreffierAssermente FROM pcol.Decision AS j INNER JOIN pcol.Instance AS i ON i.Id = j.IdInstance INNER JOIN ref.GreffierAssermente AS g ON g.Id = j.IdGreffierAssermente
            WHERE i.TypeAffaire = @c AND g.EstActif = 1 ORDER BY j.Id DESC
            """, ct, new SqlParameter("@c", code)) is int dernier ? (dernier, null) : (null, "Veuillez choisir le greffier.");
    }

    /// <summary>L'adresse du demandeur (ORDOTPG_ADRESSE_DEMANDEUR, son identifiant) ; null si elle n'est pas renseignée ou n'existe plus.</summary>
    private static async Task<int?> AdresseDemandeurAsync(GesteEnCours geste, CancellationToken ct)
        => int.TryParse(await FacturationV2.ReglageAsync(geste, "ORDOTPG_ADRESSE_DEMANDEUR", ct), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
            ? await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) Id FROM rcs.Adresse WHERE (IdV2 = @a AND TableV2 = N'ADRESSE_BASE') OR (Id = @a AND IdV2 IS NULL) ORDER BY IdV2 DESC", ct,
                new SqlParameter("@a", id)) as int? : null;

    private static string CodeParDefaut(bool jc) => jc ? "JCTRES" : "OPTRESPC";

    private static async Task<(Parametrage? Parametrage, string? Refus)> ParametrageAsync(GesteEnCours geste, bool jc, CancellationToken ct)
    {
        var sorte = $"{{instances {(jc ? "JC" : "OP")}}}";
        static string Manque(string quoi) => $"{quoi} non renseigné.\nImpossible de créer cette demande d'ordonnance au trésor.";
        var valeur = await FacturationV2.ReglageAsync(geste, jc ? "ORDOTPG_CODE_AFFAIRE_JC" : "ORDOTPG_CODE_AFFAIRE", ct) is { Length: > 0 } v ? v : CodeParDefaut(jc);
        string acte = "", type = "", nature = "";
        await using (var r = await geste.LireAsync("SELECT TypeActeProcedure, TypeDecision, NatureAffaire FROM pcol.TypeAffaire WHERE Code = @c", ct, new SqlParameter("@c", valeur)))
        {
            if (!await r.ReadAsync(ct)) return (null, Manque($"Numéro d'affaire du paramètrage {sorte}"));
            (acte, type, nature) = (FormeLigne.Texte(r, "TypeActeProcedure").Trim(), FormeLigne.Texte(r, "TypeDecision").Trim(), FormeLigne.Texte(r, "NatureAffaire").Trim());
        }
        if (type.Length == 0) return (null, Manque($"Type de décision du paramètrage {sorte}"));
        if (acte.Length == 0) return (null, Manque($"Code de l'acte de saisine du paramètrage {sorte}"));
        var evenements = await EcrivainInjonctionsDePayer.CodesCreationAsync(geste, valeur, ct);
        if (evenements.Count == 0) return (null, Manque($"Code évènement de procédure du paramètrage {sorte}"));
        return await CreationV2.CodeAffaireAsync(geste, valeur, acte, ct) is { } code ? (new Parametrage(valeur, nature, acte, type, evenements, code), null)
            : (null, Manque($"Numéro d'affaire du paramètrage {sorte}"));
    }

    private static async Task<List<string>> EntitesDeLActeAsync(GesteEnCours geste, string acte, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT l.Code, l.Entites FROM pcol.TypeActeProcedure AS a INNER JOIN pcol.RoleProcedure AS l ON l.Code = a.RoleDemandeur WHERE a.Code = @a", ct, new SqlParameter("@a", acte));
        if (!await r.ReadAsync(ct)) return [];
        return [.. FormeLigne.Texte(r, "Entites").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Append(FormeLigne.Texte(r, "Code").Trim()).Where(e => e.Length > 0).Distinct()];
    }
}
