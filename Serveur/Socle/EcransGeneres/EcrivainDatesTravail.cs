using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Reglages;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurDatesTravail;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Dates de travail » (PROC_GESTDATE) : MODIFIER une date de travail, dans la grille -- la V2 n'en ajoute ni n'en supprime (elle ne
/// montre que des blocs de dates existantes, ETP_CATEGORIE.cs:10-12). Mode d'emploi : EcrivainEcran.cs ; les lignes : LecteurDatesTravail.cs.
/// Ecrit au lot 14 du plan « RIG v3 100 % fonctionnel » (27/11/2026), retire le 03/12/2026 (4beff5fb), remis au lot 5 du plan-78e3a1ea
/// (TRA-017, 20/12/2026).
///
/// UNE SEULE REGLE : celle de la route PUT des dates de travail, Serveur/Socle/Reglages/DatesTravail.Decider (OPE_DATE_TRAVAIL de
/// D:\RigApplication\Source\RIG\DLL\Processus\PROC_GESTDATE : DoVerifier :78-102, cases « automatique » :429-442 et :496-505, DoSauve
/// :109-137). Cet ecrivain ne fait que traduire les cellules de la grille en SaisieDateTravail, puis relire et ecrire par le geste
/// (GesteEnCours.LireAsync / EcrireAsync : « Vérifier » s'arrete avant l'ecriture).
///   - LE DROIT : la fonction GESTDATE de l'agent (FORM_ACCUEIL._ExecuteProcessus, FORM_ACCUEIL.cs:1606-1626), comme la route ; sinon
///     « Vous n'êtes pas autorisé à exécuter le processus 'GESTDATE'. » (EditionsEtatsV2.NonAutorise) ;
///   - le code, le libelle et l'ancienne date ne se saisissent pas (titre du bloc, LinkDonnees l. 40 ; DoSauve ecrit l'ancienne) ;
///   - le message : le nom de la demande de RIG v2 (« Mise à jour ... : ancien => nouveau; »), suivi de l'avertissement qui laisse passer.
/// Les etats d'endettement que la fraicheur WINS libere s'editent au meme geste (EtatsEndettementLiberes.cs, lot 25 du plan-9ec7f16d), sauf si l'agent
/// decoche la case : cochee d'emblee, comme CbEditCommande (OPE_DATE_TRAVAIL.cs:36-37). La demande « GESTDATE » du processus est ecrite depuis le lot 21 du plan-9ec7f16d (23/12/2026).
/// TRACE : famille « reglage », « a modifie », comme la route.
/// </summary>
internal sealed class EcrivainDatesTravail : IEcrivainEcran
{
    public string Procedure => "PROC_GESTDATE";
    public string Ecran => "Dates de travail";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Modifier];

    /// <summary>La date de l'endettement, la seule dont la fraicheur libere des etats (OPE_DATE_TRAVAIL.cs:480-481).</summary>
    internal const string CodeEndettement = "WINS";

    /// <summary>La cellule de la grille, ou le champ de la meme section sous la ligne ouverte ; null si l'ecran ne l'envoie pas (il
    /// n'envoie que ce qui change).</summary>
    private static string? Saisi(GesteEnCours geste, string section, string colonne)
        => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v : geste.Valeur(section, colonne);

    private static bool? Case(string? valeur) => valeur is null ? null : valeur.Trim() == FormeLigne.Case(true);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, RoutesReglages.FonctionDatesTravail, ct))
            return IssueGeste.Refuser(EditionsEtatsV2.NonAutorise(RoutesReglages.FonctionDatesTravail));
        var code = geste.Demande.Ids.FirstOrDefault() ?? "";
        DatesTravail.Ligne? lue = null;
        await using (var r = await geste.LireAsync(DatesTravail.LectureVerrouillee, ct, DatesTravail.ParametreCode(code)))
            if (await r.ReadAsync(ct)) lue = DatesTravail.LigneLue(r);
        if (lue is not { Actif: true } avant) return IssueGeste.Refuser(DatesTravail.Introuvable(code));

        if (Saisi(geste, "Date de travail", ColCode) is { } c && c.Trim() != avant.Code
            || Saisi(geste, "Date de travail", ColLibelle) is { } l && l.Trim() != avant.Libelle)
            return IssueGeste.Refuser("Le code et le libellé d'une date de travail ne se modifient pas (RIG v2 les montre en titre).");
        if (Saisi(geste, "Date de travail", ColAncienne) is { } anc && anc.Trim() != FormeLigne.DateFiche(avant.Ancienne))
            return IssueGeste.Refuser("L'ancienne date de travail ne se saisit pas : RIG v2 l'écrit quand la date de travail change.");

        var saisie = new SaisieDateTravail(
            DateTravail: Saisi(geste, "Date de travail", ColDate),
            DateFraicheur: Saisi(geste, "Date de fraîcheur", ColFraicheur),
            Automatique: Case(Saisi(geste, "Date de travail", ColAuto)),
            FraicheurAutomatique: Case(Saisi(geste, "Date de fraîcheur", ColAutoFraicheur)),
            Ecran: Ecran);
        var decision = DatesTravail.Decider(avant, saisie, geste.Maintenant);
        if (decision.Apres is not { } apres) return IssueGeste.Refuser(decision.Message);

        await geste.EcrireAsync(DatesTravail.Ecriture, ct, DatesTravail.ParametresEcriture(apres));
        // La demande du processus (RIG_DEV 7029076 : « Mise à jour Dates de travail/fraicheur domaine endettement : Date travail 23/03/2026 => 24/03/2026; … »), sans dossier.
        var (_, numeroDemande, refusDemande) = await EditionsV2.DemandeProcessusValideeAsync(geste, "GESTDATE", decision.Message.Length > 255 ? decision.Message[..255] : decision.Message, ct);
        if (refusDemande is not null) return IssueGeste.Refuser(refusDemande);
        var trace = new TraceGeste("reglage", $"la date de travail {avant.Code}", avant.Code, "a modifie", Trace(avant), Trace(apres));
        var message = decision.Avertissement is null ? decision.Message : $"{decision.Message} {decision.Avertissement}";
        if (avant.Code != CodeEndettement || Case(Saisi(geste, "Date de fraîcheur", EtatsEndettementLiberes.Champ)) == false) return IssueGeste.Ecrit(message, [avant.Code], trace);
        var etats = await EtatsEndettementLiberes.EditerAsync(geste, numeroDemande!, apres.Fraicheur, ct);
        if (etats.Refus is not null) return IssueGeste.Refuser(etats.Refus);
        var issue = IssueGeste.Ecrit(message + etats.Message, [avant.Code], [trace, .. etats.Traces]);
        return etats.Demandes.Count > 0 && issue is IssueGeste.Fait fait ? fait with { Editions = await EditionsV2.DuGesteAsync(geste, etats.Demandes, ct) } : issue;
    }

    /// <summary>Ce que le journal garde d'une date de travail, avant et apres (les memes champs que la route).</summary>
    private static object Trace(DatesTravail.Ligne d)
        => new { dateTravail = d.Date, dateFraicheur = d.Fraicheur, automatique = d.Auto, fraicheurAutomatique = d.AutoFraicheur,
                 ancienneDateTravail = d.Ancienne };
}
