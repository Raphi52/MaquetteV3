using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>Un modèle de mail proposé : son type et ce que la liste affiche (ModeleMail.Affichage de NéoRIG).</summary>
public sealed record ModeleCw(string Type, string Affichage);

/// <summary>
/// Une ligne de la zone « Édition &amp; impression » (LigneDocumentProduit de NéoRIG) : le document, ses exemplaires, la case « Par mail »
/// (modifiable pour un document que la commande délivre ou retouche), le modèle de la ligne, son adresse (modifiable quand il a un modèle).
/// </summary>
public sealed record LigneEnvoiCw(string Document, string Exemplaires, bool ParMail, bool CaseModifiable, string? Modele, string Adresse,
                                  bool AdresseModifiable);

/// <summary>
/// La zone « Édition &amp; impression » (DetailCommandeWebNode.EditionImpression de NéoRIG, #2573) : sa barre, la liste « Appliquer à
/// tous » (« — courrier seul — » en tête) et l'objet de son modèle, une ligne par document, l'adresse par défaut, l'imprimante et ses
/// choix, les résumés des réglages repliés ; <c>Avertissement</c> : la sortie du greffe n'a pas pu être lue ; <c>CurseurTous</c> : grandit
/// chaque fois que le curseur doit aller sur « Appliquer à tous » (ChoixModeleMail?.Focus(), DetailCommandeWebNode.cs:2664).
/// </summary>
public sealed record EditionCw(string Barre, ModeleCw[] Modeles, string ModeleTous, string Objet, LigneEnvoiCw[] Lignes, string AdresseDefaut,
                               string[] Imprimantes, string? Imprimante, string ResumeMail, string ResumeImprimante, string? Avertissement,
                               int CurseurTous);

/// <summary>
/// LES DOCUMENTS DE LA VALIDATION (lot 2 du plan « Commandes web : parité complète avec NéoRIG à jour », 03/12/2026) : l'envoi par
/// mail de chaque document avec son modèle, l'imprimante et « Garder par défaut », repris de DetailCommandeWebNode.cs de NéoRIG
/// (origin/dev de D:\RIG-V3) -- EditionImpression :2034-2122, ModeleDeLaLigne :2595-2605, ParMailChoisi :2611, PrendreLeModeleDuGreffe
/// :2659-2670, ChoisirModele (« Appliquer à tous ») :2575-2583, ChoisirAdresse :2687-2696, AvecEnvoisChoisis :2588-2593, BarreEdition
/// :2560-2568, RemplirImprimantes :2254-2263 ; RegleModeleMailParDefaut (ModelesMail.cs:36-70) ; libellés de Libelles.resx. Les réglages
/// (modèles, imprimantes, sortie) sont lus du serveur (RoutesEnvoisCommandesWeb.Reglages) à l'ouverture et après « Garder par défaut » ;
/// Valider les envoie (<see cref="AjouterEnvois"/>), le serveur les écrit (Serveur/Socle/EcransMain/EnvoisCommandesWeb.cs). Sans serveur,
/// la démonstration propose un modèle et une imprimante d'exemple.
/// </summary>
// fix-ok: fichier neuf (lot 2 du plan-d8defb72) ; ses retouches suivent le banc CommandesWebCheck, section 7 (BaseDocuments.cs).
public sealed partial class SessionCommandesWeb
{
    /// <summary>Les réglages d'envoi du greffe ; ceux de la démonstration tant que rien n'est lu.</summary>
    private EnvoisCommandesWebLus Envois = EnvoisDemo;

    /// <summary>Pourquoi les réglages d'envoi n'ont pas pu être lus (l'écran le dit) ; null sinon.</summary>
    private string? PanneEnvois;

    /// <summary>« Appliquer à tous » : null = rien choisi, « » = courrier seul, sinon le type du modèle.</summary>
    private string? ModeleTous;

    /// <summary>L'imprimante choisie pour la commande ouverte ; null = celle de la sortie du greffe.</summary>
    private string? ImprimanteChoisie;

    /// <summary>Combien de fois le curseur a été envoyé sur « Appliquer à tous » (EditionCw.CurseurTous).</summary>
    private int CurseurTous;

    /// <summary>Le choix d'une ligne (EnvoiLigne de NéoRIG) : sa case, son modèle, son adresse ; null = pas de choix, le défaut vaut.</summary>
    private sealed record EnvoiLigne(bool? ParMail, string? Modele, string? Adresse);

    private readonly Dictionary<string, EnvoiLigne> EnvoisLignes = new(StringComparer.Ordinal);

    /// <summary>La démonstration : un modèle et une imprimante d'exemple (aucun greffe n'est branché).</summary>
    private static readonly EnvoisCommandesWebLus EnvoisDemo = new([new("RCS", "Envoi des documents RCS", "Vos documents du greffe")],
        new Dictionary<string, string>(), ["Production"], "Production", null, false);

    /// <summary>La maquette de chaque document que la validation édite (DocumentsValidation.cs:140-146, CodeModeleDocCertificat.cs:44-89) ;
    /// un document absent (Kbis, non-opposition, facture) n'est pas retouché par la commande : il part au courrier seul.</summary>
    private static readonly IReadOnlyDictionary<string, string> Maquettes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["État d'endettement"] = "LOT2_ETAT_END_RSM", ["Lettre d'accompagnement"] = "EFORMA1_3_IMP",
        ["Certificat de non-faillite"] = "ACNF_1_IMP", ["Certificat de non RSAC"] = "CNIRC_2_IMP", ["Certificat de non RCS"] = "CETBNQ_1_IMP",
    };

    /// <summary>Le modèle RCS de la V2, retenu quand le greffe n'a rien posé pour la maquette (RegleModeleMailParDefaut.TypeRcs).</summary>
    private const string TypeRcs = "RCS";

    /// <summary>Pose les réglages lus du serveur ; une lecture en panne garde la démonstration hors base, aucun modèle en base.</summary>
    internal void PoserEnvois(EnvoisCommandesWebLus? lus, string? panne)
    {
        Envois = lus ?? (EnBase ? new([], new Dictionary<string, string>(), [], null, null, false) : EnvoisDemo);
        PanneEnvois = lus is null ? panne : lus.Panne;
    }

    /// <summary>Une commande s'ouvre : ses lignes reprennent les défauts, l'imprimante celle du greffe (DetailCommandeWebNode.cs:2206-2219).</summary>
    private void RemettreEnvois()
    {
        EnvoisLignes.Clear();
        ModeleTous = null;
        ImprimanteChoisie = null;
    }

    private static bool EstDelivre(DocumentEdite d) => d.Document == "État d'endettement" || d.Document.StartsWith("Certificat", StringComparison.Ordinal);

    private static string? Maquette(DocumentEdite d) => Maquettes.GetValueOrDefault(d.Document);

    private ModeleMailLu? Trouver(string? type) => string.IsNullOrWhiteSpace(type) ? null
        : Envois.Modeles.FirstOrDefault(m => string.Equals(m.Type.Trim(), type.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>RegleModeleMailParDefaut.DuGreffe : le modèle de la maquette, sinon le modèle RCS, s'ils sont proposés.</summary>
    private string? DuGreffe(DocumentEdite d)
        => (Trouver(Maquette(d) is { } m ? Envois.ParMaquette.GetValueOrDefault(m) : null) ?? Trouver(TypeRcs))?.Type;

    /// <summary>RegleModeleMailParDefaut.Pour : d'office, seulement en production et pour un document délivré.</summary>
    private string? Doffice(DocumentEdite d) => Envois.EnvoiParDefaut && EstDelivre(d) ? DuGreffe(d) : null;

    private EnvoiLigne ChoixDe(DocumentEdite d) => EnvoisLignes.GetValueOrDefault(d.Document) ?? new EnvoiLigne(null, null, null);

    /// <summary>ModeleDeLaLigne : le sien, sinon celui appliqué à tous, sinon le défaut du greffe ; null, courrier seul.</summary>
    private string? ModeleDeLaLigne(DocumentEdite d, IReadOnlyList<DocumentEdite> docs)
    {
        if (Maquette(d) is null) return null;
        if (ChoixDe(d).Modele is { } choisi) return choisi;
        if (ModeleTous is not null) return ModeleTous.Length == 0 ? null : ModeleTous;
        return Doffice(d) ?? docs.Select(Doffice).FirstOrDefault(t => t is not null);
    }

    private bool ParMailEnVigueur(DocumentEdite d, IReadOnlyList<DocumentEdite> docs)
        => ModeleDeLaLigne(d, docs) is not null && (ChoixDe(d).ParMail ?? EstDelivre(d));

    private string AdresseDe(DocumentEdite d) => ChoixDe(d).Adresse ?? AdresseMail.Trim();

    /// <summary>Le geste « Envoi » : { action, document, valeur } -- ParMail, Modele, Adresse (une ligne), Tous, AdresseDefaut, Imprimante.</summary>
    private void Envoi(JsonElement valeur)
    {
        if (Selection is not { } c) return;
        var docs = DocumentsEnCours(c);
        var action = valeur.GetProperty("action").GetString();
        var texte = valeur.TryGetProperty("valeur", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        var d = valeur.TryGetProperty("document", out var nom) ? docs.FirstOrDefault(x => x.Document == nom.GetString()) : null;
        switch (action)
        {
            case "Tous":
                // « Appliquer à tous » : chaque ligne oublie sa case et son modèle, garde son adresse (RemettreLesLignesParDefaut).
                if (texte.Length > 0 && Trouver(texte) is null) return;
                ModeleTous = texte;
                foreach (var cle in EnvoisLignes.Keys.ToArray()) EnvoisLignes[cle] = EnvoisLignes[cle] with { ParMail = null, Modele = null };
                break;
            case "ParMail" when d is not null && Maquette(d) is not null:
                var coche = texte == "1";
                // Une case cochée sans modèle prend celui du greffe ; sans modèle à prendre, rien n'est coché, aucun message, et le curseur
                // va sur « Appliquer à tous » (PrendreLeModeleDuGreffe, DetailCommandeWebNode.cs:2655-2668).
                if (coche && ModeleDeLaLigne(d, docs) is null)
                {
                    if (DuGreffe(d) is not { } modele) { ++CurseurTous; return; }
                    EnvoisLignes[d.Document] = ChoixDe(d) with { Modele = modele };
                }
                EnvoisLignes[d.Document] = ChoixDe(d) with { ParMail = coche };
                break;
            case "Modele" when d is not null && Maquette(d) is not null && Trouver(texte) is { } choisi:
                // Choisir un modèle sur une ligne, c'est vouloir l'envoyer : sa case se coche.
                EnvoisLignes[d.Document] = ChoixDe(d) with { Modele = choisi.Type, ParMail = true };
                break;
            case "Adresse" when d is not null && ModeleDeLaLigne(d, docs) is not null:
                var propre = texte.Trim();
                EnvoisLignes[d.Document] = ChoixDe(d) with { Adresse = propre.Length == 0 || propre == AdresseMail.Trim() ? null : propre };
                break;
            case "AdresseDefaut":
                AdresseMail = texte;
                break;
            case "Imprimante":
                ImprimanteChoisie = texte.Length == 0 ? null : texte;
                break;
            case "Garder":
                // Hors base, rien n'est enregistré : la démonstration le dit (en base, le pont envoie le geste : GarderEnBase).
                Message = ("Démonstration : l'imprimante par défaut du greffe n'est pas enregistrée.", "info");
                break;
            default:
                throw new ArgumentException($"Envoi inconnu : « {action} ».", nameof(valeur));
        }
    }

    /// <summary>L'imprimante que la commande prend : la choisie, sinon celle de la sortie du greffe, sinon la première proposée.</summary>
    private string? ImprimanteEnVigueur => ImprimanteChoisie ?? Envois.Imprimante ?? Envois.Imprimantes.FirstOrDefault();

    /// <summary>« Garder par défaut » en base : le geste que le pont envoie au serveur ; null hors base ou sans imprimante.</summary>
    internal GesteEcran? GarderEnBase(string geste, JsonElement valeur)
        => EnBase && geste == "Envoi" && valeur.ValueKind == JsonValueKind.Object && valeur.TryGetProperty("action", out var a)
           && a.GetString() == "Garder" && ImprimanteEnVigueur is { } imprimante
            ? new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string> { [RoutesEnvoisCommandesWeb.ChampImprimante] = imprimante })
              { Nom = "GarderImprimante" }
            : null;

    /// <summary>Après « Garder par défaut » : le message du serveur ; l'imprimante gardée devient la sortie annoncée.</summary>
    internal void ApresGarder(ResultatGeste r, EnvoisCommandesWebLus? relus, string? panne)
    {
        Message = (r.Message, r.Fait ? "succes" : "avertissement");
        if (r.Fait)
        {
            PoserEnvois(relus, panne);
            ImprimanteChoisie = null;
        }
    }

    /// <summary>
    /// Ce que Valider envoie en plus du choix (TraiterCommandeWebService.ValiderAsync, paramètres adresseMail et imprimante) : l'imprimante
    /// choisie, l'adresse de la commande, et chaque document qui part par mail avec son modèle et son adresse propre.
    /// </summary>
    private void AjouterEnvois(Dictionary<string, string> valeurs, CommandeRecue c)
    {
        var docs = DocumentsEnCours(c);
        if (ImprimanteChoisie is { } imprimante) valeurs[RoutesEnvoisCommandesWeb.ChampImprimante] = imprimante;
        var envois = docs.Where(d => ParMailEnVigueur(d, docs))
            .Select(d => new EnvoiDocument(Maquette(d)!, d.Document, ModeleDeLaLigne(d, docs)!, ChoixDe(d).Adresse ?? "")).ToArray();
        if (envois.Length == 0) return;
        valeurs[RoutesEnvoisCommandesWeb.ChampAdresseMail] = AdresseMail.Trim();
        valeurs[RoutesEnvoisCommandesWeb.ChampEnvois] = JsonSerializer.Serialize(envois, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    /// <summary>Les adresses du mail (AdressesDuMail de NéoRIG), pour le message de la démonstration ; null si rien ne part par mail.</summary>
    private string? AdressesDuMail(CommandeRecue c)
    {
        var docs = DocumentsEnCours(c);
        var adresses = docs.Where(d => ParMailEnVigueur(d, docs)).Select(AdresseDe).Where(a => a.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return adresses.Length == 0 ? null : string.Join(", ", adresses);
    }

    /// <summary>La zone « Édition &amp; impression » de la commande ouverte.</summary>
    private EditionCw VueEdition(IReadOnlyList<DocumentEdite> docs)
    {
        var lignes = docs.Select(d => new LigneEnvoiCw(d.Document, d.Exemplaires?.ToString(CultureInfo.InvariantCulture) ?? "—",
            ParMailEnVigueur(d, docs), Maquette(d) is not null && Envois.Modeles.Length > 0, ModeleDeLaLigne(d, docs),
            Maquette(d) is null ? "" : AdresseDe(d), ModeleDeLaLigne(d, docs) is not null)).ToArray();
        var parMail = lignes.Count(l => l.ParMail);
        // BarreEdition : combien à éditer et par mail, puis où ça sort (Edition_Barre*, Edition_Sortie*).
        var barre = TraitementCommandes.BarreEdition(docs);
        if (parMail > 0) barre = $"{barre}, dont {parMail} par mail";
        if (ImprimanteEnVigueur is { } sortie)
            barre = $"{barre} — {(Envois.File is { } file && ImprimanteChoisie is null ? $"file d'impression : {file}" : $"imprimante : {sortie}")}";
        // La liste de la commande : le choix « Appliquer à tous », sinon le modèle des documents délivrés (DefautModeleMail).
        var tous = ModeleTous ?? docs.Select(Doffice).FirstOrDefault(t => t is not null) ?? "";
        var objet = Trouver(tous) is { Sujet: { Length: > 0 } sujet }
            ? sujet.Contains("$$", StringComparison.Ordinal) ? "Objet : complété à l'envoi" : $"Objet : {sujet}" : "";
        var imprimantes = Envois.Imprimantes.ToList();
        if (Envois.Imprimante is { } resolue && !imprimantes.Contains(resolue)) imprimantes.Insert(0, resolue);
        var adresse = AdresseMail.Trim();
        return new EditionCw(barre,
            [.. Envois.Modeles.Select(m => new ModeleCw(m.Type, new[] { m.Libelle, m.Sujet }.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))?.Trim() ?? m.Type))],
            tous, objet, lignes, AdresseMail, [.. imprimantes], ImprimanteEnVigueur,
            $"Envoi par mail : {(adresse.Length > 0 ? adresse : "—")}", $"Imprimante : {ImprimanteEnVigueur ?? "—"}",
            PanneEnvois is null ? null : $"Les réglages d'envoi du greffe n'ont pas pu être lus : {PanneEnvois}", CurseurTous);
    }
}

/// <summary>Les réglages d'envoi lus du serveur, et « Garder par défaut » envoyé au serveur (lot 2 du plan-d8defb72).</summary>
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

    /// <summary>« Garder par défaut » en base : le geste part au serveur, les réglages sont relus ; faux si le geste n'en est pas un.</summary>
    private static async Task<bool> GarderAsync(ClientServeur serveur, string greffe, SessionCommandesWeb s, string geste, JsonElement valeur)
    {
        if (s.GarderEnBase(geste, valeur) is not { } garder) return false;
        var r = await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesEnvoisCommandesWeb.GarderImprimante, greffe), garder);
        var (relus, panne) = r.Fait ? await LireEnvoisAsync(serveur, greffe) : (null, null);
        s.ApresGarder(r, relus, panne);
        return true;
    }
}
