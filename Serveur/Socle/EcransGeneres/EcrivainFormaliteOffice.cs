using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Radiation d'office » (PROC_ROF : les processus ROF et RY de RIG v2) et « Mention d'office » (PROC_MOF), saisies par l'agent sur un dossier. Lot 9 du
/// plan-9ec7f16d, 23/12/2026. Les radiations d'office d'une surveillance entière restent à la « Console des surveillances » (EcrivainConsoleSurveillances.cs).
///
/// SOURCE (ancien RIG) : les processus du moteur VB6 (MODELE_PROCESSUS 1333 ROF, 1339 RY, 1245 MOF ; étapes E_RCS, 1GDMN1, 2RRABCD, ETB_SIEGE, ETB_PCPECO, 2RMOB_1,
/// 4R1, 9RMJ01) et ce qu'ils ont écrit dans RIG_DEV depuis 2025 (46 ROF, 1 134 MOF et 687 RY saisis par un agent) :
///   - LE MOTIF : l'évènement au registre (CODE_EVENEMENT_RCS). Il convient au type du dossier (R_CODEEVENEM_TYPE_RCS). Sa mention est la sienne, sauf
///     RATSS -> ROTSS, RATEP -> ROTEP, MORIA -> IORIA ; RATSS, RATEP, ROFN, ROTUP et RAFU sont les radiations SUR NOTIFICATION du greffe du siège (processus RY) ;
///   - LE TEXTE : celui du code de mention, ses jetons remplis ; un texte à compléter (« [*] » de ROTSS et ROTEP, le numéro ORIAS) se saisit ;
///   - LA FORMALITÉ (FormaliteOfficeV2.CreerAsync), dates sans heure ; le texte de l'évènement « libellé développé du date d'effet », son objet de dépôt ;
///     l'inscription d'une radiation d'office part à l'INPI (ULT_INPI_MODOF.cs), pas celle d'une notification (liasse « N », sans info CFE) ;
///   - LE DOSSIER : ses dates de mise à jour au jour. Une radiation : état 5, radié le jour ; l'établissement référent fermé (« F », date de fin, action de
///     fin, catégorie du centre de formalités si vide), sans être supprimé. CES40 : état 2, cessation à la date d'effet, établissements ni SPM, ni EPP, ni HRM,
///     fermés et supprimés (« A » devant leur type, rang + 100000). MOREG : état 2 et cessation à la date d'effet, établissements gardés.
///     MOTER : la société est dissoute à la date d'effet, et son inscription part à l'INPI (66 sur 66, par la console) ;
///   - LES ÉDITIONS, immédiates (celles d'une notification : lettre et extrait différés) : le certificat (ROFRCSED_1_IMP, MOFRCSED_1_IMP), l'extrait, l'avis à
///     l'INPI (AINPI_1_IMP) ; à la demande, la lettre au procureur du motif (LPAROFED_n_IMP).
/// CONTRÔLES : dossier trouvé ; ni déjà radié (radiation), ni déjà cessé (CES40, Surveillances.CanGenererMentionCessation) ; date d'effet lisible et pas après le jour ;
/// l'établissement référent d'une radiation (« Impossible de trouver l'établissement concerné par la Formalité. », DossierRCS.cs:1153) ; la notification reçue,
/// si elle est nommée, est une RY du même dossier encore à traiter.
/// NON REPRIS (nommé au message) : les changements de nom de rue (RUE, RUEDI : 4 mentions depuis 2025), le transfert du premier établissement français d'une société
/// étrangère (TETET : 1 en 2025) et la liasse XML du centre de formalités.
/// </summary>
internal abstract class EcrivainFormaliteOffice : IEcrivainEcran
{
    public abstract string Procedure { get; }
    public abstract string Ecran { get; }
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    // Les étapes et champs des descripteurs PROC_ROF et PROC_MOF (Pont/EcransGeneres/Radiations.cs), au mot près.
    internal const string EtapeDossier = "Dossier RCS", ChampGestion = "Numéro de gestion", ChampNotification = "N° de la notification reçue",
                          EtapeFormalite = "Formalité", ChampMotif = "Motif", ChampEffet = "Date d'effet", ChampCessation = "Date de cessation d'activité",
                          ChampSalaries = "Fin de l'emploi de salariés", ChampTexte = "Texte de la mention", ChampPrincipalFerme = "Établissement principal fermé aussi",
                          EtapeEditions = "Éditions", SansCertificat = "Sans certificat", SansKbis = "Sans Kbis", SansAvis = "Sans avis à l'INPI", ChampProcureur = "Lettre au procureur";

    /// <summary>Un motif offert : son code d'évènement, sa mention, son processus, et la lettre au procureur que RIG v2 lui connaît.</summary>
    internal sealed record Motif(string Code, string Mention, string Processus, string? Procureur = null);

    private protected abstract IReadOnlyList<Motif> Motifs { get; }

    private static string Accord(string processus) => processus == FormaliteOfficeV2.Mof ? "Mention d'office" : "Radiation d'office";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        bool Coche(string champ) => S(EtapeEditions, champ) is "true" or "1" or "oui" or "Oui";
        var jour = geste.Maintenant.Date;
        var erreurs = new List<ChampEnErreur>();
        void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
        DateTime? Jour(string champ, bool requis)
        {
            var texte = S(EtapeFormalite, champ);
            if (texte.Length == 0) { if (requis) Rouge(EtapeFormalite, champ, Obligatoire(champ)); return null; }
            if (Date(texte) is not { } d) { Rouge(EtapeFormalite, champ, $"« {champ} » : date illisible ({texte})."); return null; }
            if (d.Date > jour) Rouge(EtapeFormalite, champ, $"« {champ} » doit être antérieure ou égale à la date du jour.");
            return d.Date;
        }

        // 0. La réclamation, la mise en attente ou le refus d'une notification reçue ; la réponse à une réclamation a sa date de réception.
        var (numeroRecu, enAttente, reception) = (S(EtapeDossier, ChampNotification), (int?)null, (DateTime?)null);
        if (ReclamationRefusV2.Decision(geste) is { Length: > 0 } decision)
        {
            if (numeroRecu.Length == 0) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampNotification, $"« {decision} » vise une notification reçue d'un autre greffe : saisissez son numéro (D…)."));
            var (recue, refusRecue) = await NotificationAsync(geste, numeroRecu, null, ct);
            return recue is null ? IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampNotification, refusRecue!))
                : await EcrivainModificationRcs.Radiation.DeciderNotificationAsync(geste, numeroRecu, S(EtapeDossier, ChampGestion), ct);
        }

        // 0 bis. Un micro-entrepreneur de la liste de l'INSEE que l'agent ne radie pas (« Supprimer ROSS ») : son avis est écarté, rien d'autre ne change.
        if (S(EtapeFormalite, ChampMotif).Split(' ', 2)[0] == RetraitInsee && Procedure == "PROC_ROF") return await RetirerAsync(geste, S(EtapeDossier, ChampGestion).Replace(" ", "", StringComparison.Ordinal), ct);

        // 1. Le motif, la date d'effet, le dossier (saisi, ou celui de la notification reçue).
        var code = S(EtapeFormalite, ChampMotif).Split(' ', 2)[0];
        var motif = Motifs.FirstOrDefault(m => m.Code == code);
        if (code.Length == 0) Rouge(EtapeFormalite, ChampMotif, Obligatoire(ChampMotif));
        else if (motif is null) Rouge(EtapeFormalite, ChampMotif, $"« {code} » n'est pas un motif de « {Ecran} » : {string.Join(", ", Motifs.Select(m => m.Code))}.");
        var effet = Jour(ChampEffet, true);
        var cessation = Jour(ChampCessation, false);
        var finSalaries = Jour(ChampSalaries, false);
        var gestion = S(EtapeDossier, ChampGestion).Replace(" ", "", StringComparison.Ordinal);
        var (notification, refusNotification) = await NotificationAsync(geste, S(EtapeDossier, ChampNotification), motif, ct);
        if (refusNotification is not null) Rouge(EtapeDossier, ChampNotification, refusNotification);
        if (gestion.Length == 0 && notification?.IdDossier is null && refusNotification is null) Rouge(EtapeDossier, ChampGestion, Obligatoire(ChampGestion));
        if (notification is not null) enAttente = await ReclamationRefusV2.EvenementAsync(geste, notification.Id, EcrivainModificationRcs.TypeEvenementAttendu, ct);
        if (S(ReclamationRefusV2.Etape, ReclamationRefusV2.ChampDateReception) is var recu && (recu.Length > 0 || enAttente is not null))
        {
            if (enAttente is null) Rouge(ReclamationRefusV2.Etape, ReclamationRefusV2.ChampDateReception, "La date de réception ne sert qu'à la réponse à une réclamation : videz-la.");
            else if (Date(recu) is not { } lue || lue.Date > jour) Rouge(ReclamationRefusV2.Etape, ReclamationRefusV2.ChampDateReception, "Cette notification est en réclamation ou en attente : saisissez la date de réception de la réponse, pas après le jour.");
            else reception = lue.Date;
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        int? idDossier = notification?.IdDossier;
        if (gestion.Length > 0)
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.Dossier WHERE Genre = 'Rcs' AND REPLACE(NumeroGestion, ' ', '') = @g ORDER BY Id", ct, new SqlParameter("@g", gestion));
            var trouve = await r.ReadAsync(ct) ? r.GetInt32(0) : (int?)null;
            if (trouve is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, DepotsRcsV2.Introuvable(gestion)));
            if (idDossier is { } porte && porte != trouve)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, $"La notification {notification!.Numero} porte un autre dossier : videz le numéro de gestion, ou saisissez le sien."));
            idDossier = trouve;
        }
        if (await FormaliteOfficeV2.DossierAsync(geste, idDossier!.Value, ct) is not { } dossier)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, DepotsRcsV2.Introuvable(gestion)));
        var lisible = FormeLigne.NumeroGestion(dossier.Numero);

        // 2. Le motif convient au dossier ; ce que RIG v2 refuse de refaire.
        var radiation = motif!.Processus != FormaliteOfficeV2.Mof;
        if (await FormaliteOfficeV2.ControlerAsync(geste, motif.Mention, motif.Code, ct) is { } refusCode) return IssueGeste.Refuser(IssueGeste.Champ(EtapeFormalite, ChampMotif, refusCode));
        var (developpe, objetDepot, types) = await EvenementAsync(geste, motif.Code, ct);
        if (types.Length > 0 && !types.Contains(dossier.TypeRcs))
            Rouge(EtapeFormalite, ChampMotif, $"Le motif « {motif.Code} » ne concerne pas un dossier de type {dossier.TypeRcs} ({string.Join(", ", types)}).");
        if (await RadieLeAsync(geste, dossier.Id, ct) is { } radie && (radiation || motif.Code is FormaliteOfficeV2.CodeCessation or "MOREG"))
            Rouge(EtapeDossier, ChampGestion, $"Le dossier {lisible} est déjà radié, depuis le {radie:dd/MM/yyyy}.");
        if (motif.Code == FormaliteOfficeV2.CodeCessation)
        {
            var (peut, existante) = await FormaliteOfficeV2.PeutRecevoirCessationAsync(geste, dossier, ct);
            if (!peut) Rouge(EtapeDossier, ChampGestion, existante is { } le ? FormaliteOfficeV2.Ces40Existante(lisible, le) : $"Le dossier {lisible} est déjà en cessation d'activité, depuis le {dossier.DateCessation:dd/MM/yyyy}.");
        }
        var referent = radiation ? await FormaliteOfficeV2.ReferentAsync(geste, dossier.Id, ct) : null;
        if (radiation && referent is null) Rouge(EtapeDossier, ChampGestion, FormaliteOfficeV2.SansEtablissementReferent);
        if (Coche(ChampProcureur) && motif.Procureur is null)
            Rouge(EtapeEditions, ChampProcureur, $"RIG v2 n'a pas de lettre au procureur pour le motif « {motif.Code} » : décochez-la.");

        // Le transfert du siège garde d'ordinaire l'établissement principal ici (15 RATSS sur 16 du tirage du lot 23) ; notifié « ancien principal supprimé » (MTS), il le ferme aussi (6989918).
        var principalFerme = S(EtapeFormalite, ChampPrincipalFerme) is "true" or "1";
        if (principalFerme && motif.Code != "RATSS") Rouge(EtapeFormalite, ChampPrincipalFerme, "Seul le transfert du siège (RATSS) laisse le choix : les autres motifs ferment l'établissement que RIG v2 ferme.");

        // ROSS (L. 613-4), 80 % des radiations d'office : l'avis URSSAF « 90P » du dossier, que la console de RIG v2 (ROFSURV) lisait pour écrire la formalité à sa façon : son motif en seconde
        // mention, hors de l'extrait ; un évènement sans texte, l'établissement fermé sans date, le certificat et l'extrait aux rangs 1 et 2 (31 ROSS sur 31 des deux tirages du lot 23). Sans avis,
        // la radiation est celle que l'agent saisit (7029753).
        var avis = motif.Code == EcrivainConsoleSurveillances.Ross ? await FormaliteOfficeV2.AvisUrssafAsync(geste, dossier.Id, ct) : null;
        var urssaf = avis is not null;

        // 3. Le texte de la mention : saisi, ou celui du code, jetons remplis ; ce qui reste à compléter est rendu dans le champ.
        var texte = S(EtapeFormalite, ChampTexte);
        if (texte.Length == 0)
        {
            texte = (await EcrivainImmatriculation.TexteMentionAsync(geste, motif.Mention, ct) ?? "")
                .Replace("[DATE_EFFET]", $"{(urssaf ? jour : effet):dd/MM/yyyy}", StringComparison.Ordinal).Replace("[DATE_CESSATION]", $"{cessation ?? effet:dd/MM/yyyy}", StringComparison.Ordinal)
                .Replace("[DATE_RADIATION]", $"{jour:dd/MM/yyyy}", StringComparison.Ordinal).Replace("[DATE_DISSOLUTION]", $"{effet:dd/MM/yyyy}", StringComparison.Ordinal);
            if (texte.Contains('[') || motif.Code == Orias || texte.Length == 0)
                return new IssueGeste.Refus($"Le texte de la mention « {motif.Mention} » est à compléter : il est posé dans le champ, complétez-le puis validez.")
                {
                    Erreurs = [.. erreurs, IssueGeste.Champ(EtapeFormalite, ChampTexte, texte.Length == 0 ? "Saisissez le texte de la mention." : "Complétez ce texte (ce qui est entre crochets, ou le numéro).")],
                    Propositions = new Dictionary<string, string> { [GesteEcran.Cle(EtapeFormalite, ChampTexte)] = texte },
                };
            geste.Proposer(EtapeFormalite, ChampTexte, texte);
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // ------------------------------------------------ LES ÉCRITURES
        var surNotification = motif.Processus == Ry;
        var (idDemande, numero) = (notification?.Id, notification?.Numero);
        // Une mention d'office nomme la personne entière (« MR RODRIGUES Antonio Manuel né MARTINS RODRIGUES » : 3 MOF sur 3 du tirage du lot 23) ; une radiation d'office, non (« NAHOUI Mehdi »).
        var nomme = motif.Processus == FormaliteOfficeV2.Mof && !dossier.PersonneMorale ? await EcrivainModificationRcs.Radiation.NommeAsync(geste, dossier.Id, ct) ?? dossier.SansCivilite : dossier.SansCivilite;
        if (idDemande is null)
        {
            (idDemande, numero, var refusDemande) = await RelancesRsurv.DemandeAsync(geste, dossier.Id, (surNotification ? "Notification " : "") + nomme, dossier.Numero, null, null, null, ct, motif.Processus);
            if (idDemande is null) return IssueGeste.Refuser(refusDemande!);
        }
        var (f, refus) = await FormaliteOfficeV2.CreerAsync(geste, new FormaliteOfficeV2.Parametres(idDemande.Value, motif.Mention, new Dictionary<string, string>(), motif.Processus,
            radiation ? "R" : "M", radiation && !surNotification || motif.Code == Terme, motif.Code, effet!.Value, !surNotification && motif.Code != Orias && !urssaf, FormaliteOfficeV2.Correspondance.Dossier)
        {
            Texte = texte, DuMoteur = true, MajDuCfe = !urssaf, SurNotification = surNotification, SansInfoCfe = motif.Code == Orias, TexteEvenement = urssaf ? null : $"{developpe} du {effet:dd/MM/yyyy}", ObjetDepot = objetDepot && !urssaf,
            SecondeMention = avis?.Motif,
            Action = notification?.Action, Liaison = notification?.Liaison,
        }, dossier, ct);
        if (f is null) return IssueGeste.Refuser(refus!);
        await FormaliteOfficeV2.NumerosDeLaDemandeAsync(geste, idDemande.Value, f.Chrono, ct);
        if (urssaf) await geste.EcrireAsync("UPDATE rcs.Demande SET Numeros = NULL WHERE Id = @id", ct, new SqlParameter("@id", idDemande.Value));
        if (notification is not null)
        {
            await geste.EcrireAsync("UPDATE rcs.Demande SET Etat = 'V', EstEnCours = 0, NumeroIndicatif = @g, ValideeLe = @m WHERE Id = @id;" + DemandesRcs.Lier("IdDossier", "@d", "@id"), ct,
                new SqlParameter("@d", dossier.Id), new SqlParameter("@g", dossier.Numero), new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", idDemande.Value));
            await LigneRapportAsync(geste, idDemande.Value, "V", ct);
            if (enAttente is { } repondu) await ReclamationRefusV2.ReceptionAsync(geste, repondu, reception!.Value, survenus: true, ct);
        }

        // L'avis traité ne propose plus le dossier (PROC_ROFSURV.cs:442-447).
        if (urssaf) await FormaliteOfficeV2.EcarterAvisUrssafAsync(geste, dossier.Id, ct);

        // Le dossier. Une cessation d'office n'a que CES40 et MOREG ; une radiation reprend la cessation que l'agent saisit, si le dossier n'en a pas.
        var cesse = motif.Code is FormaliteOfficeV2.CodeCessation or "MOREG";
        var sets = new List<string> { "ModifieLe = @j", "DateMajInfogreffe = @j", "DateMajIntergreffe = @j" };
        if (!surNotification) sets.Add("EtatInpi = 'AEnvoyer'");
        if (radiation) sets.AddRange(["EtatDossier = '5'", "DateRadiation = @j"]);
        if (cesse) sets.AddRange(["EtatDossier = '2'", "DateCessation = @c", "DateFormaliteCessation = @m"]);
        else if (cessation is not null) sets.Add("DateCessation = @c");
        if (motif.Code == Terme)
            await geste.EcrireAsync("UPDATE rcs.DossierMorale SET DateDissolution = @e, DateFormaliteDissolution = @m WHERE IdDossier = @d", ct,
                new SqlParameter("@e", effet!.Value), new SqlParameter("@m", geste.Maintenant), new SqlParameter("@d", dossier.Id));
        await geste.EcrireAsync($"UPDATE rcs.Dossier SET {string.Join(", ", sets)} WHERE Id = @d", ct, new SqlParameter("@j", jour), new SqlParameter("@m", geste.Maintenant),
            new SqlParameter("@c", (object?)(cesse ? cessation ?? effet : cessation) ?? DBNull.Value), new SqlParameter("@d", dossier.Id));
        var fermes = radiation ? await FermerReferentAsync(geste, dossier, referent!, f.IdAction, finSalaries, ct, date: !urssaf) + (principalFerme ? await FermerPrincipalAsync(geste, dossier.Id, f.IdAction, finSalaries, ct) : 0)
            : motif.Code == FormaliteOfficeV2.CodeCessation ? await FermerActivitesAsync(geste, dossier.Id, f.IdAction, finSalaries, ct) : 0;

        var editions = new List<string>();
        foreach (var (modele, rang, nombre, sceau, bac, sans, libelle, rectoVerso, differe) in urssaf ? EditionsUrssaf : Editions(motif))
            if (sans is null ? Coche(ChampProcureur) : sans.Length == 0 || !Coche(sans))
            {
                await LignesEditionV2.AjouterAsync(geste, idDemande.Value, modele, rang, null, sceau, ct, nombre, bac, rectoVerso, differe: differe);
                editions.Add(libelle);
            }

        var quoi = Accord(motif.Processus);
        var message = $"{quoi} {motif.Code} enregistrée dans la base du greffe : dossier {lisible} de {dossier.SansCivilite}, demande {numero} validée, inscription {f.Chrono}, arrivée {f.Arrivee}, liaison {f.Liaison}, " +
                      $"effet au {effet:dd/MM/yyyy}{(radiation ? $", dossier radié le {jour:dd/MM/yyyy}" : cesse ? $", dossier en cessation d'activité au {cessation ?? effet:dd/MM/yyyy}" : "")}" +
                      $"{(fermes == 0 ? "" : $", {fermes} établissement{(fermes > 1 ? "s" : "")} fermé{(fermes > 1 ? "s" : "")}")} ; éditions mises dans la file : {(editions.Count == 0 ? "aucune" : string.Join(", ", editions))}. " +
                      "La liasse XML du centre de formalités part le soir, si le greffe l'émet depuis la V3.";
        return IssueGeste.Ecrit(message, [idDemande.Value.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("dossier", $"la {quoi.ToLowerInvariant()} du dossier {lisible}", dossier.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Demande = numero, Motif = motif.Code, f.Chrono, f.Arrivee, f.Liaison, Effet = FormeLigne.Date(effet), Etablissements = fermes, Texte = texte }));
    }

    /// <summary>Le motif « ne pas radier » de la liste de l'INSEE.</summary>
    internal const string RetraitInsee = "ROSS-NON";

    private static async Task<IssueGeste> RetirerAsync(GesteEnCours geste, string gestion, CancellationToken ct)
    {
        if (gestion.Length == 0) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, Obligatoire(ChampGestion)));
        int id;
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.Dossier WHERE Genre = 'Rcs' AND REPLACE(NumeroGestion, ' ', '') = @g ORDER BY Id", ct, new SqlParameter("@g", gestion)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, DepotsRcsV2.Introuvable(gestion)));
            id = r.GetInt32(0);
        }
        if (await FormaliteOfficeV2.AvisUrssafAsync(geste, id, ct) is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, $"Le dossier {FormeLigne.NumeroGestion(gestion)} n'est pas dans la liste de l'INSEE."));
        if (await FormaliteOfficeV2.EcarterAvisUrssafAsync(geste, id, ct) == 0) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, $"Le dossier {FormeLigne.NumeroGestion(gestion)} est déjà retiré de la liste de l'INSEE."));
        return IssueGeste.Ecrit($"Dossier {FormeLigne.NumeroGestion(gestion)} retiré de la liste de l'INSEE : il n'est pas radié.", [id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("dossier", $"le dossier {FormeLigne.NumeroGestion(gestion)}, retiré de la liste des micro-entrepreneurs de l'INSEE", id.ToString(CultureInfo.InvariantCulture), "a modifie", new { ARadier = true }, new { ARadier = false }));
    }

    internal const string Ry = "RY", Orias = "MORIA", Terme = "MOTER";

    /// <summary>Les éditions d'un motif : modèle, rang, exemplaires, sceau, bac, la case qui la retire (vide : aucune ; null : seulement sur demande), son libellé, recto verso, différée.</summary>
    private static IEnumerable<(string Modele, short Rang, short Nombre, string Sceau, string Bac, string? Sans, string Libelle, bool RectoVerso, bool Differe)> Editions(Motif m)
    {
        const string sceau = "sceau-et-signature";
        if (m.Processus == Ry)
            return [("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", "", "lettre d'envoi de la formalité", true, true), ("ROFRCSED_1_IMP", 1, 2, sceau, "NORMAL", SansCertificat, "certificat de radiation d'office", false, false),
                ("KBISXML_1_PDF", 3, 4, sceau, "SB", SansKbis, "extrait Kbis", true, true), ("AINPI_1_IMP", 7, 1, sceau, "NORMAL", SansAvis, "avis à l'INPI", false, false)];
        var mof = m.Processus == FormaliteOfficeV2.Mof;
        List<(string, short, short, string, string, string?, string, bool, bool)> lignes =
        [
            (mof ? "MOFRCSED_1_IMP" : "ROFRCSED_1_IMP", mof ? (short)1 : (short)8, 1, sceau, "NORMAL", SansCertificat, mof ? "certificat de mention d'office" : "certificat de radiation d'office", false, false),
            ("KBISXML_1_PDF", mof ? (short)3 : (short)13, 1, sceau, "SB", SansKbis, "extrait Kbis", true, false),
            ("AINPI_1_IMP", mof ? (short)4 : (short)14, 1, sceau, "NORMAL", SansAvis, "avis à l'INPI", false, false),
        ];
        if (m.Procureur is { } lettre) lignes.Add((lettre, 2, 1, sceau, "NORMAL", null, "lettre au procureur", false, false));
        return lignes;
    }

    /// <summary>Les éditions d'une radiation ROSS sur avis URSSAF : le certificat puis l'extrait, tout de suite.</summary>
    private static readonly List<(string Modele, short Rang, short Nombre, string Sceau, string Bac, string? Sans, string Libelle, bool RectoVerso, bool Differe)> EditionsUrssaf =
    [
        ("ROFRCSED_1_IMP", 1, 1, "sceau-et-signature", "NORMAL", SansCertificat, "certificat de radiation d'office", true, false), ("KBISXML_1_PDF", 2, 1, "sceau-et-signature", "SECURISE", SansKbis, "extrait Kbis", true, false),
    ];

    private sealed record Notification(int Id, string Numero, int? IdDossier, string? Liaison, (int Id, string Arrivee, DateTime Date)? Action);

    /// <summary>La demande RY reçue d'un autre greffe que l'agent nomme ; null sans numéro, le refus si elle ne convient pas.</summary>
    private static async Task<(Notification? Notification, string? Refus)> NotificationAsync(GesteEnCours geste, string numero, Motif? motif, CancellationToken ct)
    {
        if (numero.Length == 0) return (null, null);
        if (motif is not null && motif.Processus != Ry) return (null, $"Le motif « {motif.Code} » n'est pas une radiation sur notification : videz ce numéro, ou choisissez RATSS, RATEP, ROFN, ROTUP ou RAFU.");
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS, d.Etat AS DMND_ETAT_DEMANDE, d.IdDossier AS DMND_ID_DSRCS, d.NumeroLiaison AS DMND_NUM_LIAISON, a.Id AS IdAction, a.NumeroArrivee, a.DateArrivee
            FROM rcs.DemandeLiee AS d WITH (UPDLOCK) LEFT JOIN rcs.Action AS a ON a.Id = d.IdAction WHERE d.NumeroDemande = @n ORDER BY d.Id DESC
            """, ct, new SqlParameter("@n", numero));
        if (!await r.ReadAsync(ct)) return (null, $"Aucune demande ne porte le numéro « {numero} » dans la base du greffe.");
        if (FormeLigne.Texte(r, "DMND_CODE_PROSS") is var processus && processus != Ry) return (null, $"La demande {numero} est une formalité « {processus} », pas une radiation sur notification (RY).");
        if (FormeLigne.Texte(r, "DMND_ETAT_DEMANDE") is "V" or "T" or "O" or "X") return (null, $"La demande {numero} est déjà traitée : elle ne se valide plus.");
        return (new Notification(Convert.ToInt32(r["DMND_ID_DMND"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), r["DMND_ID_DSRCS"] as int?, FormeLigne.Texte(r, "DMND_NUM_LIAISON"),
            r["IdAction"] is int action ? (action, FormeLigne.Texte(r, "NumeroArrivee"), FormeLigne.DateDe(r, "DateArrivee") ?? geste.Maintenant.Date) : null), null);
    }

    private static async Task<(string Developpe, bool ObjetDepot, string[] Types)> EvenementAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.TypeEvenementRegistre", ct);
        string C(string nom, string defaut) => colonnes.Contains(nom) ? nom : $"{defaut} AS {nom}";
        await using var r = await geste.LireAsync($"SELECT Code, {C("Libelle", "NULL")}, {C("LibelleDeveloppe", "NULL")}, {C("EstObjetDepot", "CONVERT(bit, 0)")}, {C("TypesRcs", "NULL")} FROM rcs.TypeEvenementRegistre WHERE Code = @c", ct,
            new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return (code, false, []);
        // Le libellé développé de ROREG commence par une espace, que RIG v2 garde : la comparaison des textes la montre.
        var developpe = r["LibelleDeveloppe"] is string { Length: > 0 } d ? d.TrimEnd() : FormeLigne.Texte(r, "Libelle") is { Length: > 0 } l ? l : code;
        return (developpe, r["EstObjetDepot"] is true, FormeLigne.Texte(r, "TypesRcs").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static async Task<DateTime?> RadieLeAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT DateRadiation FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", idDossier));
        return await r.ReadAsync(ct) ? FormeLigne.DateDe(r, "DateRadiation") : null;
    }

    /// <summary>L'établissement référent d'une radiation : fermé, pas supprimé (ETB_SIEGE, ETB_PCPECO : 1 204 EPP et 801 SPM des ROF, 685 des 687 RY).</summary>
    internal static async Task<int> FermerReferentAsync(GesteEnCours geste, FormaliteOfficeV2.Dossier d, DestinataireDossierV2.Referent referent, int idAction, DateTime? finSalaries, CancellationToken ct,
        string devenir = "F", bool date = true)
        => await geste.EcrireAsync("""
            UPDATE rcs.Etablissement SET Etat = 'F', Destination = @devenir, IdActionFermeture = @a, DateFin = COALESCE(@m, DateFin),
                   DateFinEmploi = COALESCE(@s, DateFinEmploi), Categorie = COALESCE(NULLIF(Categorie, ''), @c)
            WHERE Id = @e
            """, ct, new SqlParameter("@devenir", devenir), new SqlParameter("@a", idAction), new SqlParameter("@m", System.Data.SqlDbType.DateTime2) { Value = date ? geste.Maintenant : DBNull.Value }, new SqlParameter("@s", (object?)finSalaries ?? DBNull.Value),
            new SqlParameter("@c", await FormaliteOfficeV2.CategorieCfeAsync(geste, d, referent, ct)), new SqlParameter("@e", referent.IdEtablissement));

    /// <summary>L'établissement principal d'une société dont le siège part : fermé comme le siège, pas supprimé.</summary>
    private static Task<int> FermerPrincipalAsync(GesteEnCours geste, int idDossier, int idAction, DateTime? finSalaries, CancellationToken ct)
        => geste.EcrireAsync("""
            UPDATE rcs.Etablissement SET Etat = 'F', Destination = 'F', IdActionFermeture = @a, DateFin = @m,
                   DateFinEmploi = COALESCE(@s, DateFinEmploi)
            WHERE IdDossier = @d AND EstSupprime = 0 AND TypeAdresse = 'EPM'
            """, ct, new SqlParameter("@a", idAction), new SqlParameter("@m", geste.Maintenant), new SqlParameter("@s", (object?)finSalaries ?? DBNull.Value), new SqlParameter("@d", idDossier));

    /// <summary>Les établissements d'exploitation d'une cessation d'office (903 AEPM et 7 AEC depuis 2025) : fermés, supprimés, leur type précédé de « A ».</summary>
    private static Task<int> FermerActivitesAsync(GesteEnCours geste, int idDossier, int idAction, DateTime? finSalaries, CancellationToken ct)
        => geste.EcrireAsync("""
            UPDATE rcs.Etablissement SET TypeAdresse = 'A' + TypeAdresse, Etat = 'F', Destination = 'F', EstSupprime = 1,
                   DateFin = @m, IdActionFermeture = @a, Ordre = ISNULL(Ordre, 0) + 100000, DateFinEmploi = COALESCE(@s, DateFinEmploi)
            WHERE IdDossier = @d AND ISNULL(EstSupprime, 0) = 0 AND TypeAdresse IN ('EPM', 'ESM', 'EC')
            """, ct, new SqlParameter("@m", geste.Maintenant), new SqlParameter("@a", idAction), new SqlParameter("@s", (object?)finSalaries ?? DBNull.Value), new SqlParameter("@d", idDossier));
}

/// <summary>« Radiation d'office » : les motifs des processus ROF et RY (<see cref="EcrivainFormaliteOffice"/>).</summary>
internal sealed class EcrivainRadiationOffice : EcrivainFormaliteOffice
{
    public override string Procedure => "PROC_ROF";
    public override string Ecran => "Radiation d'office";

    private protected override IReadOnlyList<Motif> Motifs { get; } =
    [
        new("ROSS", "ROSS", "ROF"), new("RO442", "RO442", "ROF", "LPAROFED_2_IMP"), new("RO43", "RO43", "ROF", "LPAROFED_3_IMP"), new("RO421", "RO421", "ROF", "LPAROFED_1_IMP"),
        new("RO42", "RO42", "ROF", "LPAROFED_6_IMP"), new("RO42X", "RO42X", "ROF"), new("ROREG", "ROREG", "ROF"), new("ROBE", "ROBE", "ROF"), new("ROBED", "ROBED", "ROF"), new("RAUTR", "RAUTR", "ROF"),
        new("RATSS", "ROTSS", Ry), new("RATEP", "ROTEP", Ry), new("RAFU", "RAFU", Ry), new("ROFN", "ROFN", Ry), new("ROTUP", "ROTUP", Ry),
    ];
}

/// <summary>« Mention d'office » : les motifs du processus MOF (<see cref="EcrivainFormaliteOffice"/>).</summary>
internal sealed class EcrivainMentionOffice : EcrivainFormaliteOffice
{
    public override string Procedure => "PROC_MOF";
    public override string Ecran => "Mention d'office";

    private protected override IReadOnlyList<Motif> Motifs { get; } =
        [new("CES40", "CES40", "MOF"), new("MOREG", "MOREG", "MOF"), new("MORIA", "IORIA", "MOF"), new("MOREC", "MORCA", "MOF"), new("MOTER", "MOTER", "MOF")];
}
