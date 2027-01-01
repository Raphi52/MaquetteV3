using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Envois au BODACC » (PROC_BORENV, lot 26 du plan-30d57fd7, 01/01/2027) : préparer, régénérer, transmettre ou supprimer un bordereau du registre, et régler l'envoi automatique.
/// Chaque geste demande le droit du processus de RIG v2 qu'il remplace : BORENV, BORCOR, TRANSBOD, XXBORENV. Rien ne part d'ici : l'échange du soir prend les bordereaux transmis, s'il est allumé.
///
/// SOURCE : RIG v2 2026.6.6, RIG\DLL\Processus\BODACC\{BORENV,BORCOR,TRANSBOD,XXBORENV}\OPE_*.cs ; les écritures : BordereauxRegistre ; les éditions : DocumentsBodacc.
/// L'agent choisit les bordereaux à transmettre dans la liste (RIG v2 : une plage de numéros par type).
/// </summary>
internal sealed class EcrivainEnvoisBodacc : IEcrivainEcran, IEcrivainRegle
{
    public string Procedure => "PROC_BORENV";
    public string Ecran => "Envois au BODACC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Preparer = "Préparer les bordereaux", Regenerer = "Régénérer", Transmettre = "Transmettre", Supprimer = "Supprimer", Regler = "Changer l'envoi automatique";
    internal const string ParamAuto = "Envoi automatique";

    private Func<FamilleBodacc, SchemaBodacc> _schema = _ => throw new SchemaIllisibleException("Le dossier des schémas BODACC n'est pas réglé.", null);

    void IEcrivainRegle.Regler(IConfiguration configuration) => _schema = f => EnvoiAnnoncesBodacc.Schema(configuration, f);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var processus = geste.Demande.Nom switch { Preparer or Regler => "BORENV", Regenerer => "BORCOR", Transmettre => "TRANSBOD", Supprimer => "XXBORENV", _ => null };
        if (processus is null) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des envois au BODACC.");
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, processus, ct)) return IssueGeste.Refuser(EditionsEtatsV2.NonAutorise(processus));
        try
        {
            return geste.Demande.Nom switch
            {
                Preparer => await PreparerAsync(geste, ct), Regler => await ReglerAsync(geste, ct), Regenerer => await RegenererAsync(geste, ct),
                Transmettre => await TransmettreAsync(geste, ct), _ => await SupprimerAsync(geste, ct),
            };
        }
        catch (SchemaIllisibleException e) { return IssueGeste.Refuser($"Les avis ne peuvent pas être contrôlés : {e.Message}"); }
    }

    /// <summary>Le greffe du catalogue, comme le greffe connecté de RIG v2 ; à défaut celui de la base (la base d'essai porte 9995, « immatriculation à l'étranger »).</summary>
    private static async Task<string> GreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) rp.CodeGreffe FROM commun.Reprise AS rp ORDER BY rp.ReprisLe DESC, rp.Id DESC", ct))
            if (await r.ReadAsync(ct) && FormeLigne.Texte(r, "CodeGreffe").Trim() is { Length: > 0 } code) return code;
        return await BodaccV2.CodeGreffeAsync(geste, ct) ?? throw new InvalidOperationException("Le code du greffe est introuvable dans sa base.");
    }

    private static IEnumerable<string> Ids(GesteEnCours geste, string prefixe) => geste.Demande.Ids.Where(i => i.StartsWith(prefixe, StringComparison.Ordinal)).Select(i => i[prefixe.Length..]);
    private static string Annonces(int n) => $"{n} annonce{(n > 1 ? "s" : "")}";

    private async Task<IssueGeste> PreparerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var codes = Ids(geste, "p:").ToHashSet();
        var choisies = BordereauxRegistre.Lignes.Where(l => codes.Contains(l.Code)).ToList();
        if (choisies.Count == 0) return IssueGeste.Refuser($"Cochez au moins un type d'annonces du groupe « {LecteurEnvoisBodacc.GroupeAPreparer} ».");
        var jusquAu = geste.Maintenant.Date;
        if (geste.Demande.Valeurs.GetValueOrDefault(LecteurEnvoisBodacc.CritereJusquAu) is { Length: > 0 } saisie)
        {
            if (CriteresConsultation.Date(saisie) is not { } lue) return IssueGeste.Refuser(new ChampEnErreur(LecteurEnvoisBodacc.CritereJusquAu, $"La date « {saisie} » ne se lit pas."));
            if (lue < new DateTime(2008, 1, 1)) return IssueGeste.Refuser(new ChampEnErreur(LecteurEnvoisBodacc.CritereJusquAu, "La date limite est antérieure au 01/01/2008."));
            jusquAu = lue;
        }
        var greffe = await GreffeAsync(geste, ct);
        var permis = AnnoncesBodacc.FamillesDe(greffe).SelectMany(f => f.TypesBordereau).ToHashSet();
        if (choisies.FirstOrDefault(l => !permis.Contains(l.Type)) is { } hors) return IssueGeste.Refuser([IssueGeste.Ligne("p:" + hors.Code, $"Ce greffe n'envoie pas de bordereau « {hors.Libelle} ».")]);

        // B urgents et modifications cochés ensemble : un seul bordereau B, comme RIG v2 (CreerBordereau).
        var lots = choisies.GroupBy(l => l.Type).Select(g => new BordereauxRegistre.Lot([.. g], jusquAu)).ToList();
        var ecartees = new List<BordereauxRegistre.Ecartee>();
        var (faite, refus) = await BordereauxRegistre.PreparerAsync(geste, greffe, lots, _schema, automatique: false, ecartees, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        if (ecartees.Count > 0)
        {
            var noms = await NomsAsync(geste, ecartees, ct);
            return IssueGeste.Refuser($"{Annonces(ecartees.Count)} en erreur : aucun bordereau n'est préparé. {string.Join(" ; ", ecartees.Take(5).Select(e => $"{noms.GetValueOrDefault(e.Id, $"annonce {e.Id}")} : {e.Message}"))}",
                [.. ecartees.GroupBy(e => e.Type).Select(g => IssueGeste.Ligne("p:" + choisies.First(l => l.Type == g.Key).Code, string.Join(" ; ", g.Select(e => $"{noms.GetValueOrDefault(e.Id, $"annonce {e.Id}")} : {e.Message}"))))]);
        }
        if (faite is null) return IssueGeste.Refuser("Aucune annonce à mettre en bordereau à cette date.");

        var groupe = Guid.NewGuid().ToString();
        foreach (var b in faite.Bordereaux) await DocumentsBodacc.DeposerControleAsync(geste, greffe, faite.IdDemande, groupe, b.Id, regenere: false, ct);
        var resume = string.Join(" ; ", faite.Bordereaux.Select(b => $"{(b.EstUrgentB ? "B RCS urgents" : BordereauxRegistre.Libelle(b.Type))} : bordereau {b.Numero}, {Annonces(b.Nombre)}"));
        return new IssueGeste.Fait($"Bordereaux préparés (demande {faite.NumeroDemande}) : {resume}. Ils restent à transmettre.",
            [.. faite.Bordereaux.Select(b => new TraceGeste("demande", $"le bordereau BODACC {b.Numero}", b.Id.ToString(CultureInfo.InvariantCulture), "a cree", null, new { b.Numero, b.Type, b.Nombre, Demande = faite.NumeroDemande }))],
            [.. faite.Bordereaux.Select(b => $"b:{b.Id}")]) { Editions = await EditionsV2.DuGesteAsync(geste, [faite.IdDemande], ct) };
    }

    /// <summary>« 2026B00123 DENOMINATION » : le dossier de chaque annonce refusée, pour que l'agent le corrige.</summary>
    private static async Task<Dictionary<int, string>> NomsAsync(GesteEnCours geste, IEnumerable<BordereauxRegistre.Ecartee> ecartees, CancellationToken ct)
    {
        var noms = new Dictionary<int, string>();
        await using var r = await geste.LireAsync("""
            SELECT a.IdAnnonceBodacc AS Id, CONCAT(COALESCE(NULLIF(d.NumeroGestion, ''), CONVERT(varchar(20), d.NumeroNonInscrit)), ' ', COALESCE(NULLIF(x.Denomination, ''), CONCAT(x.NomPatronymique, ' ', x.Prenoms))) AS Nom
            FROM rcs.Action AS a INNER JOIN rcs.Dossier AS d ON d.Id = ISNULL(a.IdDossier, a.IdNonInscrit) LEFT JOIN edi.AnnonceContenu AS x ON x.IdAnnonce = a.IdAnnonceBodacc
            WHERE a.IdAnnonceBodacc IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@ids, ','))
            """, ct, new SqlParameter("@ids", string.Join(',', ecartees.Select(e => e.Id))));
        while (await r.ReadAsync(ct)) noms[r.GetInt32(0)] = r.GetString(1).Trim();
        return noms;
    }

    /// <summary>Les bordereaux cochés, relus et verrouillés ; <paramref name="refuser"/> dit ce qui empêche le geste sur l'un d'eux.</summary>
    private static async Task<(List<BordereauxRegistre.Bordereau> Bordereaux, IssueGeste? Refus)> BordereauxAsync(GesteEnCours geste, Func<BordereauxRegistre.Bordereau, string?> refuser, CancellationToken ct)
    {
        var bordereaux = new List<BordereauxRegistre.Bordereau>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var brut in Ids(geste, "b:").Distinct())
        {
            var b = int.TryParse(brut, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? await BordereauxRegistre.LireAsync(geste, id, ct) : null;
            var motif = b is null ? "Ce bordereau n'existe plus." : BordereauxRegistre.TypeActuel(b.Type) is null ? $"Le bordereau {b.Numero} (type {b.Type}) n'est pas un bordereau Bodacc RCS." : refuser(b);
            if (motif is not null) erreurs.Add(IssueGeste.Ligne("b:" + brut, motif));
            else bordereaux.Add(b!);
        }
        if (erreurs.Count > 0) return ([], IssueGeste.Refuser([.. erreurs]));
        return bordereaux.Count == 0 ? ([], IssueGeste.Refuser("Cochez au moins un bordereau.")) : (bordereaux, null);
    }

    private async Task<IssueGeste> RegenererAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (bordereaux, refus) = await BordereauxAsync(geste, b => b.EstTransmis ? "Ce bordereau a déjà été envoyé au Bodacc. Impossible de le corriger." : b.Nombre == 0 ? "Ce bordereau ne contient aucune annonce." : null, ct);
        if (refus is not null) return refus;
        if (bordereaux.Count > 1) return IssueGeste.Refuser("Un bordereau se régénère à la fois : n'en cochez qu'un.");
        var b = bordereaux[0];
        var greffe = await GreffeAsync(geste, ct);
        var ecartees = new List<BordereauxRegistre.Ecartee>();
        var (idDemande, demande, motif) = await BordereauxRegistre.RegenererAsync(geste, greffe, b, _schema, ecartees, ct);
        if (motif is not null) return IssueGeste.Refuser(motif);
        if (ecartees.Count > 0)
        {
            var noms = await NomsAsync(geste, ecartees, ct);
            return IssueGeste.Refuser([IssueGeste.Ligne($"b:{b.Id}", $"{Annonces(ecartees.Count)} en erreur, rien n'est régénéré : {string.Join(" ; ", ecartees.Select(e => $"{noms.GetValueOrDefault(e.Id, $"annonce {e.Id}")} : {e.Message}"))}")]);
        }
        await DocumentsBodacc.DeposerControleAsync(geste, greffe, idDemande, Guid.NewGuid().ToString(), b.Id, regenere: true, ct);
        return new IssueGeste.Fait($"Bordereau {b.Numero} (type {b.Type}) régénéré (demande {demande}) : {Annonces(b.Nombre)} récrite{(b.Nombre > 1 ? "s" : "")} et contrôlée{(b.Nombre > 1 ? "s" : "")} contre le schéma BODACC.",
            [Trace(b, "a modifie", new { Demande = demande, Annonces = b.Nombre })], [$"b:{b.Id}"]) { Editions = await EditionsV2.DuGesteAsync(geste, [idDemande], ct) };
    }

    private static async Task<IssueGeste> TransmettreAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (bordereaux, refus) = await BordereauxAsync(geste, b => b.EstTransmis ? $"Le bordereau {b.Numero} a déjà été transmis au Bodacc." : b.Nombre == 0 ? "Aucune annonce n'a été trouvée dans ce bordereau."
            : b.SansAvis > 0 ? $"{Annonces(b.SansAvis)} sans avis. Impossible de continuer : régénérez d'abord le bordereau {b.Numero}." : null, ct);
        if (refus is not null) return refus;
        var types = BordereauxRegistre.Lignes.Where(l => l.Code != BordereauxRegistre.BUrgent && bordereaux.Any(b => BordereauxRegistre.TypeActuel(b.Type) == l.Code)).Select(l => l.Code);
        int[] ids = [.. bordereaux.Select(b => b.Id)];
        var (idDemande, demande, annonces, motif) = await BordereauxRegistre.TransmettreAsync(geste, ids, "Types : " + string.Join("; ", types), ct);
        if (motif is not null) return IssueGeste.Refuser(motif);
        await DocumentsBodacc.DeposerRapportAsync(geste, await GreffeAsync(geste, ct), idDemande, ids, ct);
        return new IssueGeste.Fait($"Bordereaux transmis (demande {demande}) : {string.Join(", ", bordereaux.Select(b => b.Numero))}, {Annonces(annonces)}. Le prochain envoi électronique au BODACC les prendra.",
            [.. bordereaux.Select(b => Trace(b, "a valide", new { Demande = demande, Annonces = b.Nombre }))], [.. ids.Select(i => $"b:{i}")]) { Editions = await EditionsV2.DuGesteAsync(geste, [idDemande], ct) };
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (bordereaux, refus) = await BordereauxAsync(geste, b => b.EstTransmis ? $"Suppression impossible : le bordereau {b.Numero} (type {b.Type}) a déjà été transmis au Bodacc." : null, ct);
        if (refus is not null) return refus;
        var demandes = new List<string>();
        foreach (var b in bordereaux)
        {
            var (numero, motif) = await BordereauxRegistre.SupprimerAsync(geste, b, ct);
            if (motif is not null) return IssueGeste.Refuser(motif);
            demandes.Add(numero!);
        }
        return new IssueGeste.Fait($"{(bordereaux.Count > 1 ? "Bordereaux supprimés" : "Bordereau supprimé")} (demande {string.Join(", ", demandes)}) : {string.Join(", ", bordereaux.Select(b => b.Numero))}. " +
            $"{Annonces(bordereaux.Sum(b => b.Nombre))} à remettre en bordereau à la prochaine préparation.",
            [.. bordereaux.Select(b => new TraceGeste("demande", $"le bordereau BODACC {b.Numero}", b.Id.ToString(CultureInfo.InvariantCulture), "a supprime", new { b.Numero, b.Type, b.Nombre }, null))], []);
    }

    private static TraceGeste Trace(BordereauxRegistre.Bordereau b, string verbe, object apres)
        => new("demande", $"le bordereau BODACC {b.Numero}", b.Id.ToString(CultureInfo.InvariantCulture), verbe, new { b.Numero, b.Type }, apres);

    private static async Task<IssueGeste> ReglerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var reglages = Ids(geste, "r:").Where(LecteurEnvoisBodacc.Automatiques.ContainsKey).ToList();
        if (reglages.Count == 0) return IssueGeste.Refuser($"Cochez un réglage du groupe « {LecteurEnvoisBodacc.GroupeAuto} ».");
        if (geste.Demande.Valeurs.GetValueOrDefault(ParamAuto) is not { Length: > 0 } choix) return IssueGeste.Refuser(new ChampEnErreur(ParamAuto, "Choisissez quand ces annonces partent seules."));
        var erreurs = reglages.Where(r => LecteurEnvoisBodacc.Valeur(r, choix) is null).Select(r => IssueGeste.Ligne("r:" + r, r == BordereauxRegistre.AutoUrgents
            ? $"Les urgents partent « {LecteurEnvoisBodacc.ChaqueSoir} » ou « {LecteurEnvoisBodacc.Jamais} »."
            : $"Ces annonces partent « {LecteurEnvoisBodacc.ChaqueSoirJ7} », « {LecteurEnvoisBodacc.LeLundi} » ou « {LecteurEnvoisBodacc.Jamais} ».")).ToArray();
        if (erreurs.Length > 0) return IssueGeste.Refuser(erreurs);
        var traces = new List<TraceGeste>();
        foreach (var r in reglages)
        {
            if (await geste.ModifierReglageAsync(r, LecteurEnvoisBodacc.Valeur(r, choix)!, ct) is not ReglageEcrit.Modifie m) return IssueGeste.Refuser($"Envoi automatique non actif : le réglage {r} n'existe pas dans ce greffe.");
            traces.Add(m.Trace);
        }
        return new IssueGeste.Fait($"Envoi automatique « {choix} » enregistré : {string.Join(", ", reglages.Select(r => LecteurEnvoisBodacc.Automatiques[r]))}.", [.. traces], [.. reglages.Select(r => "r:" + r)]);
    }
}
