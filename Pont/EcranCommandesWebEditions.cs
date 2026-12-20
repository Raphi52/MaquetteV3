using System.Text.Json;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>
/// La 3ᵉ marche d'une commande ouverte, « Édition », montrée par LE PANNEAU ÉDITIONS DE LA VUE DU DOSSIER (web/src/plan/Editions.tsx,
/// EditionsDossier) : une ligne par document, au destinataire de la commande, avec ses canaux Impression et Courriel. Ses propriétés sont
/// celles du panneau : les lignes (<see cref="LigneEdition"/>), le repli, les cases qu'on ne change pas (Coffre-fort et Tribunal digital,
/// que la validation d'une commande n'écrit pas ; le Courriel d'un document que la commande ne retouche pas), ce que dit un tableau vide,
/// l'avis de la barre (combien à éditer, dont par mail, et où ça sort) et les suggestions des champs (imprimantes, adresses).
/// </summary>
public sealed record EditionsCw(LigneEdition[] Editions, bool Replie, EditionFigee[] Figees, string Vide, string? Avis,
                                SuggestionsEditions Suggestions, LignePieceCw?[] Pieces, ApercuCw? Apercu);

public sealed record LignePieceCw(int Commande, string Maquette, bool Corrigee);
public sealed record ApercuCw(int Commande, string Maquette, string Titre, ApercuPieceCommande Vue, bool Controle);

/// <summary>
/// LES DOCUMENTS DE LA VALIDATION (demande du 10/12/2026, conv-2445 : « faut pas que ça reprenne NéoRIG [...] on a un bloc édition dans la
/// vue d'un dossier ») : la zone « Édition &amp; impression » copiée de NéoRIG (« Appliquer à tous », modèle du mail par ligne, adresse par
/// défaut, « Garder par défaut » ; lot 2 du plan-d8defb72, 03/12/2026) est remplacée par le panneau Éditions du dossier. Ce qu'il montre
/// AVANT Valider n'est pas en base (EcritureCommandesWeb.cs refuse une demande qui a déjà ses éditions) : ce sont les éditions PRÉVUES,
/// calculées ici ; Valider les envoie (<see cref="AjouterEnvois"/>) et le serveur les écrit comme avant (Serveur/Socle/EcransMain/
/// EnvoisCommandesWeb.cs, inchangé). Après Valider, ces éditions sont celles du panneau de la vue du dossier (la demande y est rattachée).
/// Les règles qui restent : chaque document part au courrier (Impression toujours allumée), sur UNE imprimante pour la commande (celle
/// choisie, sinon la sortie du greffe) ; il part AUSSI par mail quand son Courriel est allumé, au modèle du greffe
/// (<see cref="EscalierCommande.ModeleDuGreffe"/>, d'office pour un document délivré : <see cref="EscalierCommande.ModeleDoffice"/>), à
/// l'adresse de la commande ou à celle tapée sur sa ligne. Les réglages (modèles, imprimantes, sortie) sont lus du serveur
/// (RoutesEnvoisCommandesWeb.Reglages) à l'ouverture ; sans serveur, la démonstration propose un modèle et une imprimante d'exemple.
/// </summary>
// fix-ok: refonte demandée (conv-2445), pas un correctif ; le fichier est réécrit d'un coup, ses règles d'envoi gardées.
public sealed partial class SessionCommandesWeb
{
    /// <summary>Les réglages d'envoi du greffe ; ceux de la démonstration tant que rien n'est lu.</summary>
    private EnvoisCommandesWebLus Envois = EnvoisDemo;

    /// <summary>Pourquoi les réglages d'envoi n'ont pas pu être lus (l'écran le dit) ; null sinon.</summary>
    private string? PanneEnvois;

    /// <summary>L'imprimante choisie pour la commande ouverte ; null = celle de la sortie du greffe.</summary>
    private string? ImprimanteChoisie;

    /// <summary>Le panneau des éditions replié en sa barre (geste « editionsReplier ») ; il le reste d'une commande à l'autre.</summary>
    private bool EditionsReplie;

    /// <summary>Le choix d'une ligne : son Courriel allumé ou non, le modèle pris en l'allumant, son adresse ; null = le défaut vaut.</summary>
    private sealed record EnvoiLigne(bool? ParMail, string? Modele, string? Adresse);

    private readonly Dictionary<string, EnvoiLigne> EnvoisLignes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ChoixPieceCommande> pieces = new(StringComparer.Ordinal);
    private ApercuCw? apercu;
    private string? contextePieces;

    private bool Retiree(DocumentEdite d) => Maquette(d) is { } m && pieces.GetValueOrDefault(m)?.Retirer == true;
    private bool Lettre(DocumentEdite d) => d.Document == EscalierCommande.DocumentLettre ||
        decision?.Pieces.Any(p => p.Libelle == d.Document && p.Lettre) == true;

    private bool PieceDisponible(CommandeRecue c) => EnBase && !c.EstTraitee && c.Origine != OrigineCommande.Guichet
        && Entite(c.CibleRetenue) is not null && (!SurCertificat(c) || decision is { Refus: null });

    private void ActualiserPieces(CommandeRecue c, IReadOnlyList<DocumentEdite> docs)
    {
        var contexte = JsonSerializer.Serialize(new { c.Id, c.CibleRetenue, c.AdresseEnVigueur, docs,
            Decision = decision?.Version, Types = TypesCoches.Order(), QuantiteInscriptions });
        if (contexte != contextePieces)
        {
            if (pieces.Count != 0) Message = ("Choix ou adresse modifiés. Les pièces ont été réinitialisées.", "avertissement");
            pieces.Clear();
            apercu = null;
            contextePieces = contexte;
        }
    }

    internal async Task<bool> AgirPieceAsync(ClientServeur serveur, string greffe, JsonElement g)
    {
        var nom = g.GetProperty("nom").GetString();
        if (nom is not ("editionVoir" or "editionControler" or "editionConserver" or "editionAnnuler"
            or "editionFermer" or "editionSupprimer" or "editionRetablir")) return false;
        if (Selection is not { } c || !PieceDisponible(c) || !g.TryGetProperty("valeur", out var v)
            || !v.TryGetProperty("commande", out var numero) || numero.GetInt32() != c.Id ||
            v.GetProperty("maquette").GetString() is not { } code || Entite(c.CibleRetenue) is not { } cible ||
            IdEnBase(cible) is not { } id) return true;
        var docs = DocumentsEnCours(c);
        ActualiserPieces(c,docs);
        var correspondances = docs.Where(d => Maquette(d) == code).ToArray();
        if (correspondances is not [var d]) return true;
        if (nom == "editionSupprimer")
        {
            if (!Lettre(d) && !CertificatDeFaillite && !CertificatDOpposition)
                pieces[code] = new(c.Id,code,true);
            apercu = null;
            return true;
        }
        if (nom is "editionRetablir" or "editionAnnuler")
        {
            pieces.Remove(code);
            apercu = null;
            return true;
        }
        if (Retiree(d) || nom != "editionVoir" && apercu?.Maquette != code) return true;
        if (nom == "editionFermer") { apercu = null; return true; }
        if (nom == "editionConserver")
        {
            if (apercu is { Controle:true, Vue: { Version: { } version, Textes: { } textes } })
                pieces[code] = new(c.Id,code,false,version,textes);
            apercu = null;
            return true;
        }
        var choix = pieces.GetValueOrDefault(code) ?? new(c.Id,code);
        bool controle = nom == "editionControler";
        if (controle)
        {
            if (apercu?.Vue.Version is not { } version || v.GetProperty("version").GetString() != version) return true;
            choix = new(c.Id,code,false,version,v.GetProperty("textes").Deserialize<string[]>());
        }
        var valeurs = ValeursValidation(c,cible,id,false);
        valeurs.Remove(RoutesEnvoisCommandesWeb.ChampPieces);
        var lu = await LectureEcransMain.LireAsync(serveur,greffe,"l’aperçu de la pièce", (s,gr) =>
            s.EnvoyerAsync<DemandeApercuCommande,ApercuPieceCommande>(RoutesEcransMain.Pour(RoutesEnvoisCommandesWeb.Apercu,gr),new(choix,valeurs)));
        var vue = lu.Valeur ?? new(lu.Message ?? "Aperçu indisponible.");
        apercu = new(c.Id,code,d.Document,vue,controle && vue.Refus is null);
        return true;
    }

    /// <summary>La démonstration : un modèle et une imprimante d'exemple (aucun greffe n'est branché).</summary>
    private static readonly EnvoisCommandesWebLus EnvoisDemo = new([new("RCS", "Envoi des documents RCS", "Vos documents du greffe")],
        new Dictionary<string, string>(), ["Production"], "Production", null, false);

    /// <summary>Pose les réglages lus du serveur ; une lecture en panne garde la démonstration hors base, aucun modèle en base.</summary>
    internal void PoserEnvois(EnvoisCommandesWebLus? lus, string? panne)
    {
        Envois = lus ?? (EnBase ? new([], new Dictionary<string, string>(), [], null, null, false) : EnvoisDemo);
        PanneEnvois = lus is null ? panne : lus.Panne;
    }

    /// <summary>Une commande s'ouvre : ses lignes reprennent les défauts, l'imprimante celle du greffe.</summary>
    private void RemettreEnvois()
    {
        pieces.Clear();
        apercu = null;
        contextePieces = null;
        EnvoisLignes.Clear();
        ImprimanteChoisie = null;
    }

    // La maquette, le document délivré et le modèle d'office : la règle commune à l'écran et à l'automate du serveur (Metier/EscalierCommande.cs).
    private static bool EstDelivre(DocumentEdite d) => EscalierCommande.EstDelivre(d.Document);

    /// <summary>La commande ouverte est rattachée à un non-inscrit : ses certificats ont leurs maquettes (EscalierCommande.Maquette).</summary>
    private bool SurNonInscrit => Entite(Selection?.CibleRetenue) is { NonInscrit: true };

    private string? Maquette(DocumentEdite d) => decision?.Pieces.FirstOrDefault(p => p.Libelle == d.Document)?.Maquette
        ?? EscalierCommande.Maquette(d.Document, SurNonInscrit);

    private ModeleMailLu? Trouver(string? type) => string.IsNullOrWhiteSpace(type) ? null
        : Envois.Modeles.FirstOrDefault(m => string.Equals(m.Type.Trim(), type.Trim(), StringComparison.OrdinalIgnoreCase));

    private string? DuGreffe(DocumentEdite d) => decision is null ? EscalierCommande.ModeleDuGreffe(d.Document, Envois, SurNonInscrit)
        : (Trouver(Maquette(d) is { } m ? Envois.ParMaquette.GetValueOrDefault(m) : null) ?? Trouver("RCS"))?.Type;

    private string? Doffice(DocumentEdite d) => Envois.EnvoiParDefaut && EstDelivre(d) ? DuGreffe(d) : null;

    private EnvoiLigne ChoixDe(DocumentEdite d) => EnvoisLignes.GetValueOrDefault(d.Document) ?? new EnvoiLigne(null, null, null);

    /// <summary>Le modèle du mail d'une ligne : celui pris en allumant son Courriel, sinon celui d'office (EscalierCommande.EnvoisParDefaut,
    /// la règle de l'automate) ; null, courrier seul.</summary>
    private string? ModeleDeLaLigne(DocumentEdite d, IReadOnlyList<DocumentEdite> docs)
    {
        if (Maquette(d) is null) return null;
        if (ChoixDe(d).Modele is { } choisi) return choisi;
        return Doffice(d) ?? docs.Select(Doffice).FirstOrDefault(t => t is not null);
    }

    private bool ParMailEnVigueur(DocumentEdite d, IReadOnlyList<DocumentEdite> docs)
        => ModeleDeLaLigne(d, docs) is not null && (ChoixDe(d).ParMail ?? EstDelivre(d));

    private string AdresseDe(DocumentEdite d) => ChoixDe(d).Adresse ?? AdresseMail.Trim();

    /// <summary>Le geste « Edition » : { nom, valeur }, un geste du panneau Éditions sous son nom de la vue du dossier. Le panneau monté dans
    /// la commande n'a ni poignée, ni Envoyer (Valider le fait), ni ajout ou retrait de destinataire : ces noms-là n'arrivent pas.</summary>
    private void Edition(JsonElement geste)
    {
        var nom = geste.GetProperty("nom").GetString();
        switch (nom)
        {
            case "editionsReplier": EditionsReplie = true; break;
            case "editionsDeplier": EditionsReplie = false; break;
            case "editionModifier": ModifierEdition(geste.GetProperty("valeur")); break;
            default: throw new ArgumentException($"Geste d'édition inconnu d'une commande web : « {nom} ».", nameof(geste));
        }
    }

    /// <summary>
    /// Un changement dans une case (« editionModifier » : { ligne, canal, coche | valeur | exemplaires }), avec la règle du panneau du
    /// dossier -- une valeur tapée allume le canal, un champ vidé l'éteint -- et celles de la commande : l'imprimante vaut pour toute la
    /// commande, l'impression ne se coupe pas et ses exemplaires suivent le choix de l'étape précédente (l'écran le dit) ; le Courriel
    /// allumé prend le modèle du greffe, et sans modèle à prendre, rien ne s'allume et l'écran dit pourquoi.
    /// </summary>
    private void ModifierEdition(JsonElement g)
    {
        if (Selection is not { } c) return;
        var docs = DocumentsEnCours(c);
        var ligne = g.GetProperty("ligne").GetInt32();
        var canal = g.GetProperty("canal").GetString();
        if (ligne < 0 || ligne >= docs.Count || Retiree(docs[ligne])) return;
        // Une case figée ne bouge pas (l'écran la montre déjà inerte).
        if (FigeesEditions(docs).Any(f => f.Ligne == ligne && f.Canal == canal)) return;
        var d = docs[ligne];
        bool? coche = g.TryGetProperty("coche", out var k) && k.ValueKind is JsonValueKind.True or JsonValueKind.False ? k.GetBoolean() : null;
        var valeur = g.TryGetProperty("valeur", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        switch (canal)
        {
            case "imp" when g.TryGetProperty("exemplaires", out _):
                Message = ("Le nombre d'exemplaires suit le choix de la commande : changez la quantité à l'étape précédente.", "info");
                break;
            case "imp" when valeur is not null:
                ImprimanteChoisie = valeur.Trim().Length == 0 ? null : valeur.Trim();
                break;
            case "imp" when coche == false:
                Message = ("Chaque document d'une commande web part au courrier : son impression ne se coupe pas.", "info");
                break;
            case "imp":
                break;
            case "mel":
                if (Maquette(d) is { } m) pieces.Remove(m);
                apercu = null;
                var allume = coche ?? (valeur is { } texte ? texte.Trim().Length > 0 : null);
                if (allume == true && ModeleDeLaLigne(d, docs) is null)
                {
                    // Le Courriel allumé sans modèle prend celui du greffe (sa maquette, sinon RCS) ; sans modèle à prendre, rien ne change.
                    if (DuGreffe(d) is not { } modele)
                    {
                        Message = ($"Aucun modèle de mail du greffe ne convient à « {d.Document} » : il part au courrier seul.", "avertissement");
                        return;
                    }
                    EnvoisLignes[d.Document] = ChoixDe(d) with { Modele = modele };
                }
                if (valeur is not null)
                {
                    var propre = valeur.Trim();
                    EnvoisLignes[d.Document] = ChoixDe(d) with { Adresse = propre.Length == 0 || propre == AdresseMail.Trim() ? null : propre };
                }
                if (allume is { } parMail) EnvoisLignes[d.Document] = ChoixDe(d) with { ParMail = parMail };
                break;
            default:
                throw new ArgumentException($"Canal inconnu d'une commande web : « {canal} ».", nameof(g));
        }
    }

    /// <summary>Les cases qu'on ne change pas : le Coffre-fort et le Tribunal digital (la validation d'une commande n'y envoie pas), le
    /// Courriel d'un document que la commande ne retouche pas, ou de toute la commande quand le greffe n'a aucun modèle de mail.</summary>
    private EditionFigee[] FigeesEditions(IReadOnlyList<DocumentEdite> docs)
    {
        var sansModele = Envois.Modeles.Length == 0
            ? PanneEnvois is { } panne ? $"Les réglages d'envoi du greffe n'ont pas pu être lus : {panne}" : "Le greffe n'a aucun modèle de mail."
            : null;
        var figees = new List<EditionFigee>();
        for (var i = 0; i < docs.Count; i++)
        {
            if (docs[i].Exemplaires is null)
                figees.Add(new(i, "imp", false, $"« {docs[i].Document} » n'est pas imprimé par les éditions de la commande."));
            figees.Add(new(i, "cof", false, "Une commande web n'envoie pas au coffre-fort."));
            if (Maquette(docs[i]) is null)
                figees.Add(new(i, "mel", false, $"« {docs[i].Document} » n'est pas retouché par la commande : il part au courrier seul."));
            else if (sansModele is not null)
                figees.Add(new(i, "mel", false, sansModele));
            figees.Add(new(i, "trib", false, "Une commande web n'envoie pas au tribunal digital."));
        }
        return [.. figees];
    }

    /// <summary>L'imprimante que la commande prend : la choisie, sinon celle de la sortie du greffe, sinon la première proposée.</summary>
    private string? ImprimanteEnVigueur => ImprimanteChoisie ?? Envois.Imprimante ?? Envois.Imprimantes.FirstOrDefault();

    /// <summary>
    /// Ce que Valider envoie en plus du choix (TraiterCommandeWebService.ValiderAsync, paramètres adresseMail et imprimante) : l'imprimante
    /// choisie, l'adresse de la commande, et chaque document qui part par mail avec son modèle et son adresse propre.
    /// </summary>
    private void AjouterEnvois(Dictionary<string, string> valeurs, CommandeRecue c)
    {
        var docs = DocumentsEnCours(c);
        if (ImprimanteChoisie is { } imprimante) valeurs[RoutesEnvoisCommandesWeb.ChampImprimante] = imprimante;
        if (pieces.Count != 0) valeurs[RoutesEnvoisCommandesWeb.ChampPieces] = JsonSerializer.Serialize(pieces.Values);
        var envois = docs.Where(d => !Retiree(d) && ParMailEnVigueur(d, docs))
            .Select(d => new EnvoiDocument(Maquette(d)!, d.Document, ModeleDeLaLigne(d, docs)!, ChoixDe(d).Adresse ?? "")).ToArray();
        if (envois.Length == 0) return;
        valeurs[RoutesEnvoisCommandesWeb.ChampAdresseMail] = AdresseMail.Trim();
        valeurs[RoutesEnvoisCommandesWeb.ChampEnvois] = JsonSerializer.Serialize(envois, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    /// <summary>Les adresses du mail, pour le message de la démonstration ; null si rien ne part par mail.</summary>
    private string? AdressesDuMail(CommandeRecue c)
    {
        var docs = DocumentsEnCours(c);
        var adresses = docs.Where(d => ParMailEnVigueur(d, docs)).Select(AdresseDe).Where(a => a.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return adresses.Length == 0 ? null : string.Join(", ", adresses);
    }

    /// <summary>Les éditions prévues de la commande ouverte, au format du panneau Éditions du dossier.</summary>
    private EditionsCw VueEditions(CommandeRecue c, IReadOnlyList<DocumentEdite> docs)
    {
        // Le destinataire : la première ligne de l'adresse d'envoi (corrigée, sinon reçue), sinon le requérant.
        var adresse = c.AdresseEnVigueur.Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        var destinataire = adresse.FirstOrDefault() ?? (c.Requerant.Trim() is { Length: > 0 } requerant ? requerant : "Destinataire de la commande");
        var sortie = ImprimanteEnVigueur ?? "";
        var file = ImprimanteChoisie is null && Envois.File is { } f ? f : "";
        var editions = docs.Select(d =>
        {
            var modele = ParMailEnVigueur(d, docs) ? Trouver(ModeleDeLaLigne(d, docs)) : null;
            var detail = new DetailEdition(destinataire, "", string.Join("\n", adresse), "", "", "", "", "", "", "", "",
                Maquette(d) is null ? "" : AdresseDe(d), false,
                modele is null ? "" : $"courriel au modèle « {Libelle(modele)} »{(modele.Sujet is { Length: > 0 } sujet && !sujet.Contains("$$", StringComparison.Ordinal) ? $", objet « {sujet.Trim()} »" : "")}");
            return new LigneEdition(destinataire, d.Document, false, false, false, ParMailEnVigueur(d, docs), d.Exemplaires ?? 0,
                d.Exemplaires is not null, d.Exemplaires is null ? "" : sortie, d.Exemplaires is null ? "" : file, false, false, "", false, 0, false,
                detail, Retiree: Retiree(d), NonSupprimable: !PieceDisponible(c) || Maquette(d) is null
                    ? "Ce document vient du choix de la commande : il se retire à l'étape précédente."
                    : Lettre(d) || CertificatDeFaillite || CertificatDOpposition ? "Pièce obligatoire de cet envoi." : null);
        }).ToArray();

        // L'avis de la barre : combien à éditer et par mail, puis où ça sort (Edition_Barre*, Edition_Sortie*).
        var parMail = editions.Count(e => !e.Retiree && e.EnvoiParMail);
        var avis = TraitementCommandes.BarreEdition(docs.Where(d => !Retiree(d)).ToList());
        if (parMail > 0) avis = $"{avis}, dont {parMail} par mail";
        if (sortie.Length > 0) avis = $"{avis} — {(file.Length > 0 ? $"file d'impression : {file}" : $"imprimante : {sortie}")}";
        if (PanneEnvois is not null && Envois.Modeles.Length > 0) avis = $"{avis} — réglages d'envoi non lus : {PanneEnvois}";

        var imprimantes = Envois.Imprimantes.ToList();
        if (Envois.Imprimante is { } resolue && !imprimantes.Contains(resolue)) imprimantes.Insert(0, resolue);
        var adresses = new[] { AdresseMail.Trim() }.Concat(EnvoisLignes.Values.Select(l => l.Adresse ?? ""))
            .Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return new EditionsCw(editions, EditionsReplie, FigeesEditions(docs), "Aucun document à éditer pour cette commande.", avis,
            new SuggestionsEditions([.. imprimantes], [], adresses, [], new CatalogueEditions([], []), Modeles: []),
            docs.Select(d => PieceDisponible(c) && Maquette(d) is { } code
                ? new LignePieceCw(c.Id,code,pieces.GetValueOrDefault(code)?.Textes is not null) : null).ToArray(), apercu);
    }

    /// <summary>Ce qui nomme un modèle de mail : son libellé, sinon son objet, sinon son type.</summary>
    private static string Libelle(ModeleMailLu m)
        => new[] { m.Libelle, m.Sujet }.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))?.Trim() ?? m.Type;
}

/// <summary>Les réglages d'envoi lus du serveur à l'ouverture de l'écran.</summary>
public static partial class EcranCommandesWeb
{
    /// <summary>Lit les réglages d'envoi du greffe (RoutesEnvoisCommandesWeb.Reglages) ; la valeur, ou le motif d'une panne.</summary>
    private static async Task<(EnvoisCommandesWebLus? Lus, string? Panne)> LireEnvoisAsync(ClientServeur serveur, string greffe)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les réglages d'envoi des documents", (s, g) =>
            s.LireAsync<EnvoisCommandesWebLus>(RoutesEcransMain.Pour(RoutesEnvoisCommandesWeb.Reglages, g)));
        return (lu.Valeur, lu.Valeur is null ? lu.Message : null);
    }

    /// <summary>Pose sur la session les réglages d'envoi du greffe, à son ouverture.</summary>
    private static async Task PoserEnvoisAsync(ClientServeur serveur, string greffe, SessionCommandesWeb session)
    {
        var (lus, panne) = await LireEnvoisAsync(serveur, greffe);
        session.PoserEnvois(lus, panne);
    }
}
