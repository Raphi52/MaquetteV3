using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE JUGEMENT QUI REND DÉFINITIF UN NANTISSEMENT JUDICIAIRE PROVISOIRE : deux gestes nommés de « Mentions en marge » (PROC_MMA). Lot 4 du plan-502d009e, 30/12/2026.
///
/// SOURCE (ancien RIG) : INS_NJD (nantissement judiciaire, inscription de type J) et INS_NJSCD (parts sociales, type Z ; D:\RigApplication\Source\VB6, ULT_0CONFNJSCD.cls). Mesuré dans RIG_DEV :
/// 214 et 48 demandes. Les deux portent la mention « NJD » au registre (série EAR) ; INS_NJD porte la péremption à la date de la mention plus dix ans ; INS_NJSCD retire la date de péremption et
/// rattache la demande au dossier de la société dont les parts sont nanties. Contrôles : aucune demande en cours, l'inscription ni radiée, ni périmée, ni renouvelée, et renouvelable ; pas un bateau.
/// AUCUNE ÉDITION : le réglage des éditions n'en porte pour aucun des deux. FACTURE : aucune sur les 214 INS_NJD, 2 sur les 48 INS_NJSCD -- seulement si l'agent saisit des articles, pour les parts.
/// Une seconde mention définitive n'est pas refusée : 4 des 53 inscriptions de parts en portent plusieurs.
/// </summary>
internal static class JugementDefinitifV2
{
    /// <param name="Geste">Le bouton du descripteur (ModifierAffaire.cs), au mot près.</param>
    /// <param name="Type">Le type de l'inscription provisoire.</param>
    /// <param name="DixAns">Vrai : la péremption part dix ans après la mention ; faux : l'inscription n'a plus de péremption.</param>
    internal sealed record Jugement(string Geste, string Processus, string Type, string Provisoire, bool DixAns);

    internal static readonly Jugement[] Tous =
    [
        new("Nantissement judiciaire définitif", "INS_NJD", "J", "un nantissement judiciaire provisoire", true),
        new("Nantissement judiciaire de parts définitif", "INS_NJSCD", "Z", "un nantissement judiciaire provisoire de parts sociales", false),
    ];

    internal const string Section = "Jugement définitif", ChampSignifie = "Signifié au débiteur le", ChampSuivant = "Suivant quel jugement", ChampDate = "Date de la mention définitive", ChampTexte = "Texte de la mention définitive",
                          ChampEffet = "Effet sur l'inscription";

    private const string TypeMention = "NJD";
    private const int Annees = 10;

    /// <summary>La section de la fiche ; vide quand le geste ne vaut pas pour cette inscription.</summary>
    internal static SectionFiche SectionFiche(Jugement? j, bool saisie, DateTime travail)
    {
        ChampFiche M(string libelle) => new(libelle, "") { Modifiable = saisie };
        return new SectionFiche(Section, [M(ChampSignifie), M(ChampSuivant), M(ChampDate), M(ChampTexte), new(ChampEffet, j is null ? "" : j.DixAns
            ? $"La péremption passe à {Annees} ans après la mention : {FormeLigne.Date(travail.AddYears(Annees))} pour une mention du {FormeLigne.Date(travail)}. Ni facture, ni édition."
            : "L'inscription n'a plus de date de péremption. Aucune édition ; une facture seulement si vous saisissez des articles.")]);
    }

    /// <summary>Pourquoi le geste ne vaut pas ici ; null : il se joue. L'écran grise le bouton, l'écrivain refuse de même.</summary>
    internal static async Task<string?> RaisonAsync(DemandeInscriptionV2.Lecture lire, DemandeInscriptionV2.Inscription i, bool parInscription, Jugement j, CancellationToken ct)
        => i.Type != j.Type ? $"Ce jugement ne vaut que pour {j.Provisoire}."
         : DemandeInscriptionV2.SurBateau(i) ? "Cette inscription porte sur un bateau."
         : !parInscription ? "Ce jugement s'enregistre depuis l'inscription : choisissez-la dans la liste."
         : await DemandeInscriptionV2.RefusEntreeAsync(lire, i, 0, true, true, DemandeInscriptionV2.LibelleTraitement, ct);

    internal static async Task<IssueGeste> JouerAsync(GesteEnCours geste, Jugement j, int inscription, bool parInscription, CancellationToken ct)
    {
        if (await DemandeInscriptionV2.LireAsync(geste.LireAsync, inscription, true, ct) is not { } i) return IssueGeste.Refuser("Cette inscription n'existe plus dans la base du greffe.");
        if (await RaisonAsync(geste.LireAsync, i, parInscription, j, ct) is { } raison) return IssueGeste.Refuser(raison);
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, j.Processus, ct)) return IssueGeste.Refuser($"Vous n'avez pas le droit d'enregistrer un « {j.Geste.ToLowerInvariant()} » : demandez-le à l'administrateur du greffe.");

        // La date de signification et le jugement composent le texte de la mention ; un texte saisi en entier les remplace.
        string Lu(string champ) => geste.Valeur(Section, champ)?.Trim() ?? "";
        var erreurs = new List<ChampEnErreur>();
        DateTime? DateLue(string champ)
        {
            if (Lu(champ) is not { Length: > 0 } saisie) return null;
            var lue = CreationV2.Date(saisie);
            if (lue is null) erreurs.Add(IssueGeste.Champ(Section, champ, $"« {champ} » : date illisible ({saisie})."));
            else if (lue.Value.Date > geste.Maintenant.Date) erreurs.Add(IssueGeste.Champ(Section, champ, $"« {champ} » ne peut pas être après aujourd'hui."));
            return lue;
        }
        var travail = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);
        var (signifie, date) = (DateLue(ChampSignifie), DateLue(ChampDate) ?? travail);
        var texte = Lu(ChampTexte);
        if (texte.Length == 0)
        {
            if (Lu(ChampSignifie).Length == 0) erreurs.Add(IssueGeste.Champ(Section, ChampSignifie, CreationV2.Obligatoire(ChampSignifie)));
            if (Lu(ChampSuivant).Length == 0) erreurs.Add(IssueGeste.Champ(Section, ChampSuivant, $"{CreationV2.Obligatoire(ChampSuivant)} Exemple : « jugement du tribunal de commerce du 12/03/2026 »."));
            texte = $"Nantissement judiciaire provisoire signifié au débiteur le {(signifie is { } s ? FormeLigne.Date(s) : "")}. Inscription de nantissement judiciaire définitif suivant {Lu(ChampSuivant).TrimEnd('.')}.";
        }
        var articles = CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length > 0;
        if (articles && j.DixAns) erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampArticles, $"« {j.Geste} » n'est pas facturé : effacez les articles."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        FacturationV2.Preparation? preparee = null;
        if (articles)
        {
            var (lue, refusFacture) = await FacturationV2.PreparerAsync(geste, null, j.Processus, [], travail, false, ct, clientPropose: await EcrivainMentionsEnMarge.CreancierAsync(geste, i.Id, ct));
            if (lue is null) return refusFacture!;
            preparee = lue;
        }

        // ---------------------------------------------------------------- Ecritures.
        var (registre, refusNumero) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, date.Year, ct);
        if (registre is null) return IssueGeste.Refuser(refusNumero!);
        var formalite = await SuretesRcs.AjouterFormaliteAsync(geste, i.Id, SuretesRcs.Mention, travail, registre, ct, date, texte, TypeMention);
        DateTime? peremption = j.DixAns ? date.AddYears(Annees) : null;
        await geste.EcrireAsync("UPDATE rcs.Surete SET ModifieeLe = @jour, DatePeremption = @p WHERE Id = @i", ct,
            new SqlParameter("@jour", geste.Maintenant.Date), new SqlParameter("@p", System.Data.SqlDbType.Date) { Value = (object?)peremption ?? DBNull.Value }, new SqlParameter("@i", i.Id));
        var (debiteurs, _) = await EcrivainMentionsEnMarge.DebiteursAsync(geste, i.Id, ct);
        var nom = $"c/ {debiteurs}";
        var (demande, refus) = await DemandeInscriptionV2.ValiderAsync(geste, new(0, "", nom, "A", "À saisir", i.Id, i.Numero, false) { Processus = j.Processus }, nom, i.Id, i.Numero, null, formalite, ct);
        if (demande is null) return IssueGeste.Refuser(refus!);
        if (!j.DixAns)
        {
            int? dossier = null;
            await using (var r = await geste.LireAsync($"SELECT TOP (1) IdDossier FROM rcs.PartieSurete WHERE IdSurete = @i AND Qualite = N'{SuretesRcs.SocieteEmettrice}' AND IdDossier IS NOT NULL ORDER BY Ordre, Id", ct, new SqlParameter("@i", i.Id)))
                if (await r.ReadAsync(ct)) dossier = r.GetInt32(0);
            if (dossier is not null) await DemandesRcs.LierAsync(geste, demande.Id, ct, ("IdDossier", dossier));
        }
        FacturationV2.Facturation? facture = null;
        int? client = null;
        if (preparee is not null)
        {
            (facture, client, var refusEcriture) = await FacturationV2.EcrireAsync(geste, preparee, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
            if (facture is null) return IssueGeste.Refuser(refusEcriture!);
        }
        var ids = demande.Id.ToString(CultureInfo.InvariantCulture);
        var fin = peremption is { } p ? $"péremption portée au {FormeLigne.Date(p)}" : "l'inscription n'a plus de date de péremption";
        return IssueGeste.Ecrit($"{j.Geste} enregistré sur l'inscription {i.Numero} (mention du {FormeLigne.Date(date)}, registre {registre}) ; {fin} ; demande {demande.Numero} validée ; {facture?.Message() ?? "non facturée"} ; aucune édition.", [ids],
        [
            new TraceGeste("dossier", $"l'inscription {i.Numero}", i.Id.ToString(CultureInfo.InvariantCulture), "a modifie", new { Peremption = i.Peremption is { } a ? FormeLigne.Date(a) : "" },
                new { Peremption = peremption is { } q ? FormeLigne.Date(q) : "", Mention = new { Type = TypeMention, Texte = texte, Date = FormeLigne.Date(date), Registre = registre } }),
            new TraceGeste("dossier", $"la demande {j.Processus} {demande.Numero} (inscription {i.Numero})", ids, "a cree", null, new { Etat = "Validée", Nom = nom, Formalite = formalite }),
            .. facture?.Traces(client) ?? [],
        ]);
    }
}
