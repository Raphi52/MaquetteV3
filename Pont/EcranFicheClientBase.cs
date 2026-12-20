using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>La fiche d'un client, aux champs de l'ecran (web/src/ecrans/EcranFicheClient.tsx, FicheCli) ; provision en centimes.</summary>
public sealed record FicheClientVue(string Abrege, string Nom, string NomBrut, string Prenom, string Compte, string Siren, string Adresse, string Type, string EtatCompte, string Groupe,
                                    string Naissance, string NumPc, string Mail, string TelPrincipal, string TelPortable, string ModePaiement,
                                    long Provision, bool ReleveFacture, string FactuPremiere, string FactuDerniere, string EncaissPremier,
                                    string EncaissDernier, int NbFactures, int NbEncaissements, string DerniereModif, string SynchroInfogreffe,
                                    string Notes);

/// <summary>Une ligne du compte (Mouvement de l'ecran) : en base, un solde de CLIENT_SOLDE (date et solde, les deux colonnes de RIG v2).</summary>
public sealed record MouvementClientVue(string Abrege, string Date, string Libelle, long Debit, long Credit, long Solde);

/// <summary>Un contact (Contact de l'ecran) ; RIG v2 n'a pas de contact « principal » : toujours faux en base.</summary>
public sealed record ContactClientVue(string Abrege, string Nom, string Fonction, string Tel, string Mail, bool Principal);

/// <summary>La fiche saisie (« Valider ») : un champ null garde sa valeur en base ; l'état du compte par son code (A, B, S) ; la
/// provision en centimes, comme la fiche lue.</summary>
public sealed record ClientSaisi(string? Abrege = null, string? Nom = null, string? Prenom = null, string? Compte = null, string? EtatCompte = null,
                                 string? Groupe = null, string? Mail = null, string? Siren = null, string? TelPrincipal = null, string? TelPortable = null,
                                 string? ModePaiement = null, long? Provision = null, bool? ReleveFacture = null, string? Notes = null);

/// <summary>La fiche lue, et d'ou (Pont/LectureEcranMain.cs).</summary>
public sealed record VueFicheClient(string Mode, string? Message, FicheClientVue? Fiche, MouvementClientVue[] Mouvements, ContactClientVue[] Contacts);

/// <summary>
/// L'entree de l'ecran « Fiche client » (PROC_FCLIENT). Plan « RIG v3 100 % fonctionnel », lot 14 (27/11/2026), sur la marche du lot 17.
/// Le choix du client : la liste d'EcranClients.Clients. Branche au serveur, la fiche est celle de la base du greffe
/// (Serveur/Socle/EcransMain/LectureClients.cs, FicheAsync : identification, parametrage, informations, contacts et les six derniers soldes
/// de RIG v2) ; « Valider » la fiche s'ecrit par le serveur (Enregistrer, lot 12 du plan « RIG v3 complet, mesuré par le banc du
/// parcours complet », 28/11/2026 ; fix-ok: ajout du geste, mesure au banc du parcours le 28/11 : PROC_FCLIENT « geste non prouve »,
/// donnees « Client 0 introuvable »). Le compte montre les SOLDES de RIG v2 (date et solde) : les colonnes Mouvement, Debit et Credit de
/// l'ecran sont un ajout de la maquette, vides en base. SANS serveur : mode « demo », aucune fiche (l'ecran garde ses exemples, marques).
/// </summary>
public static class EcranFicheClient
{
    // fix-ok: mesure le 27/11/2026 -- web/src/regles.test.ts rouge (« ./ecrans/EcranFicheClient.tsx: expected 'EcranClients.Clients' to
    // match /^EcranFicheClient\.\w+$/ ») : la fiche appelait le pont d'un autre ecran ; elle a le sien, meme lecture. Les deux autres
    // retouches de ce fichier : Enumerable.Reverse (le Reverse d'un tableau est celui de Span, sans retour) et cette methode.
    /// <summary>La liste du choix : celle de l'ecran Clients (un ecran n'appelle que son pont : web/src/regles.test.ts).</summary>
    [JSInvokable("EcranFicheClient.Clients")]
    public static Task<VueClients> Clients() => EcranClients.ClientsAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    [JSInvokable("EcranFicheClient.Fiche")]
    public static Task<VueFicheClient> Fiche(int id) => FicheAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id);

    // fix-ok: pas un correctif a l'aveugle -- mesure le 28/11/2026 (tests/ParcoursCompletCheck, parcours-complet.md) : PROC_FCLIENT rouge,
    // « Client 0 introuvable » et « geste non prouve » ; les editions de ce fichier ajoutent le geste Enregistrer et sa saisie.
    /// <summary>
    /// « Valider » la fiche du client <paramref name="id"/> (PROC_FCLIENT de RIG v2) : les champs non nuls de <paramref name="saisie"/>
    /// remplacent ceux de la base, les autres restent. Écrit par le serveur (Serveur/Socle/EcransMain/EcritureClients.cs, plan « RIG v3
    /// complet, mesuré par le banc du parcours complet », lot 12, 28/11/2026). Sans serveur : « Démonstration », rien d'écrit.
    /// </summary>
    [JSInvokable("EcranFicheClient.Enregistrer")]
    public static Task<ResultatGeste> Enregistrer(int id, ClientSaisi saisie) => EnregistrerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, id, saisie);

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : <paramref name="id"/> null crée le client
    /// (le « Nouveau » de la liste, EcranClients.CreerAsync), sinon le modifie ; le résultat porte l'id du client (Ids).</summary>
    public static async Task<ResultatGeste> EnregistrerAsync(ClientServeur? serveur, string? greffe, int? id, ClientSaisi saisie)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        var valeurs = new Dictionary<string, string>();
        void Poser(string cle, string? v) { if (v is not null) valeurs[cle] = v.Trim(); }
        Poser(RoutesClients.ChampAbrege, saisie.Abrege);
        Poser(RoutesClients.ChampNom, saisie.Nom);
        Poser(RoutesClients.ChampPrenom, saisie.Prenom);
        Poser(RoutesClients.ChampCompte, saisie.Compte);
        Poser(RoutesClients.ChampEtat, saisie.EtatCompte);
        Poser(RoutesClients.ChampGroupe, saisie.Groupe);
        Poser(RoutesClients.ChampMail, saisie.Mail);
        Poser(RoutesClients.ChampSiren, saisie.Siren);
        Poser(RoutesClients.ChampTelephone, saisie.TelPrincipal);
        Poser(RoutesClients.ChampPortable, saisie.TelPortable);
        Poser(RoutesClients.ChampModePaiement, saisie.ModePaiement);
        Poser(RoutesClients.ChampProvision, saisie.Provision is { } p ? (p / 100m).ToString("0.00", CultureInfo.InvariantCulture) : null);
        Poser(RoutesClients.ChampReleveFacture, saisie.ReleveFacture is { } r ? (r ? "1" : "0") : null);
        Poser(RoutesClients.ChampNotes, saisie.Notes);
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesClients.Enregistrer, greffe),
            new GesteEcran(TypeGeste.Enregistrer, id is { } i ? [i.ToString(CultureInfo.InvariantCulture)] : [], valeurs));
    }

    public static async Task<VueFicheClient> FicheAsync(ClientServeur? serveur, string? greffe, int id)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "la fiche du client", (s, g) =>
            s.LireAsync<FicheClientLue>(RoutesEcransMain.Pour(RoutesClients.Fiche, g).Replace("{id}", id.ToString(CultureInfo.InvariantCulture),
                StringComparison.Ordinal)));
        if (lu.Valeur is not { } f) return new VueFicheClient(lu.Mode, lu.Message, null, [], []);
        var fiche = new FicheClientVue(f.Abrege, f.Nom, f.NomBrut, f.Prenom, f.Compte, f.Siren, f.Adresse, EcranClients.Type(f.Type), EcranClients.Statut(f.EtatCompte), f.Groupe,
            f.Naissance, NumPc: "", f.Mail, f.TelPrincipal, f.TelPortable, f.ModePaiement, f.Provision, f.ReleveFacture, f.FactuPremiere,
            f.FactuDerniere, f.EncaissPremier, f.EncaissDernier, f.NbFactures, f.NbEncaissements, f.DerniereModif, f.SynchroInfogreffe, f.Notes);
        // Les soldes du plus ancien au plus recent : l'ecran prend le dernier comme solde actuel.
        var mouvements = Enumerable.Reverse(f.Soldes).Select(s => new MouvementClientVue(f.Abrege, s.Date, "Solde", 0, 0, s.Solde)).ToArray();
        return new VueFicheClient(lu.Mode, null, fiche, mouvements,
            [.. f.Contacts.Select(c => new ContactClientVue(f.Abrege, c.Nom, c.Fonction, c.Telephone, c.Mail, Principal: false))]);
    }
}
