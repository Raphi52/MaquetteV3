using System.Globalization;
using System.Net;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES COURRIELS D'INFORMATION DES ECHANGES JUDICIAIRES (lot 29 du plan-9ec7f16d, 25/12/2026) : ce que RIG v2 ecrit au greffe quand un avocat, le tribunal
// digital ou un journal lui envoie quelque chose, au journal quand un bordereau part, et a l'assistance quand un envoi demande une correction.
//
// SOURCE (RIG v2) : FluxEntrant.EnvoyerMailInfo (l'adresse du greffe, EDENGR_MAIL_INFO), les integrations d'EdiRPJC*, FluxGeneriqueJud, EdiJalJud\MailManager
// et EdiJalJudEdiSortant._EnvoisMailInfo. Textes repris au mot pres ; la base nommee est celle du greffe.
// SANS OBJET, plus envoyes depuis 2025 (EDI_GREFFE_2025 et RIG_DEV, 0 cas) : « le mandataire de cnbf ... n'existe pas », les rejets automatiques d'un
// enrolement, le refus automatique d'une saisine. Le cas reste dit au journal technique.
//
// ETEINT PAR DEFAUT : rien ne part sans « Echanges:<Section>:CourrielExpediteur », ni a une adresse que la configuration ne donne pas. Les courriels partent
// APRES l'integration, par le service commun (ServiceCourriels : hors production, la boite de depot) ; un echec d'envoi est dit et n'annule rien.
// ============================================================

/// <summary>Un courriel a envoyer ; <paramref name="A"/> : ses adresses quand la donnee les fixe (le journal d'une annonce).</summary>
public sealed record CourrielEchange(DestinataireEchange Vers, string Sujet, string Texte, string? A = null)
{
    /// <summary>Les fichiers joints (les liasses rejetees par l'INSEE).</summary>
    public IReadOnlyList<PieceCourriel> Pieces { get; init; } = [];
}

public enum DestinataireEchange { Greffe, Assistance, Journal }

/// <summary>Un retour de parution integre : le journal, son nom s'il est connu, et, pour un retour deja recu, ce qui change.</summary>
public sealed record RetourParution(string CodeJournal, string? NomJournal, string? Double);

/// <summary>Un bordereau construit : son journal et son nombre d'annonces.</summary>
public sealed record BordereauEnvoye(string Fichier, int Annonces, string Journal, string? AdresseJournal);

/// <summary>Les adresses d'un echange, lues dans « Echanges:&lt;Section&gt; » ; <see cref="Expediteur"/> vide : aucun courriel.</summary>
public sealed record AdressesEchange(string? Expediteur, string? Greffe, string? Assistance, string? Prestataire, string? JournauxForces);

public static class CourrielsEchanges
{
    private const string Rc = "\r\n";

    private static string Le(DateTime le) => le.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>« 3801(RIG_GRENOBLE) le 25/12/2026 09:00:00 ».</summary>
    private static string Lieu(string greffe, string baseGreffe, DateTime le) => $"{greffe}({baseGreffe}) le {Le(le)}";

    // ================================================================================================= LES AVOCATS

    public static CourrielEchange Enrolement(string greffe, string baseGreffe, string demande, DateTime le)
        => new(DestinataireEchange.Greffe, $"Demande enrôlement RPJC - Greffe : {Lieu(greffe, baseGreffe, le)} - Demande n° {demande}",
            $"Une demande d'enrôlement RPJC vient d'être intégrée.{Rc}Vous devez valider la demande n° {demande} pour que l'enrôlement soit effectif.");

    /// <summary>Une inscription rejetee d'office n'en a pas.</summary>
    public static CourrielEchange Inscription(string greffe, string baseGreffe, string type, string reference, DateTime le)
    {
        var quoi = type == "I" ? "d'inscription" : "de modification";
        return new(DestinataireEchange.Greffe, $"Demande {quoi} d'un mandataire RPJC : {reference} - Greffe : {Lieu(greffe, baseGreffe, le)}",
            $"Une demande {quoi} vient d'être intégrée.{Rc}Vous devez la traiter grâce au processus RPVAINS.");
    }

    public static CourrielEchange Renvoi(string greffe, string baseGreffe, int id, string? ancienneNote, DateTime le)
        => new(DestinataireEchange.Greffe, $"Demande de renvoi RPJC {id} - Greffe : {Lieu(greffe, baseGreffe, le)}",
            $"Une demande de renvoi RPJC vient d'être intégrée.{Rc}Vous devez la traiter grâce au processus RPVAREN."
            + (string.IsNullOrEmpty(ancienneNote) ? "" : $"{Rc}{Rc}ATTENTION UNE DEMANDE DE RENVOI A DEJA ETE FAITE SUR CET APPEL D'AFFAIRE : {Rc}{ancienneNote}"));

    public static CourrielEchange RenvoiSansAppel(string greffe, string baseGreffe, int id, string affaire, DateTime le)
        => new(DestinataireEchange.Assistance, $"Erreur MAJ appel affaire demande de renvoi RPJC - Greffe : {greffe} - {baseGreffe} le {Le(le)}",
            $"Aucun appel d'affaire pour l'instance.{affaire}{Rc}Il est donc impossible de mettre a jour l'appel d'affaire pour site local.{Rc}ID DEMAT_RPJC_REN  : {id}");

    /// <summary>L'appel a ete trouve par sa date : l'audience initiale n'etait pas transmise, ou l'affaire n'y etait pas appelee.</summary>
    public static CourrielEchange RenvoiParDate(string greffe, string baseGreffe, int id, string affaire, string audience, DateTime le)
        => new(DestinataireEchange.Assistance, $"Info Demande de renvoi RPJC - Greffe : {greffe} - {baseGreffe} le {Le(le)} ID DEMAT_RPJC_REN  : {id}",
            (audience.Length == 0 ? $"Le numéro de l'audience initiale n'est pas transmis (instance {affaire})" : $"L'instance {affaire} n'est pas appelée à l'audience initiale transmise ID {audience})")
            + $"{Rc}L'appel d'affaire a été mis a jour pour site local par recherche de date sur appels affaire.{Rc}ID DEMAT_RPJC_REN  : {id}");

    public static CourrielEchange Conclusions(string greffe, string baseGreffe, int id, string? rejet, DateTime le)
        => rejet is null
            ? new(DestinataireEchange.Greffe, $"Transmission conclusions RPJC - Greffe : {Lieu(greffe, baseGreffe, le)} Identifiant {id}",
                $"Une transmission de conclusions RPJC vient d'être intégrée.{Rc}Vous devez la traiter grâce au processus RPVACONC.")
            : new(DestinataireEchange.Greffe, $"Rejet automatique transmission conclusions RPJC  - Greffe : {Lieu(greffe, baseGreffe, le)} Identifiant {id}",
                $"Une transmission de conclusions RPJC vient d'être rejetée automatiquement pour le motif suivant :{Rc}{rejet}");

    /// <summary>RPJCCTEdiEntrant : la plateforme rejette une reponse du greffe.</summary>
    public static CourrielEchange RejetPlateforme(FamilleRpva famille, string greffe, string baseGreffe, int id, string motif, DateTime le)
    {
        var (sujet, texte) = famille.TypeRecu switch
        {
            "DEENR" => ("Demande d'enrôlement RPJC", "La demande d'enrôlement RPJC"), "DEINS" => ("Demande inscription RPJC", "La demande d'inscription RPJC"),
            "DEREN" => ("Demande de renvoi RPJC", "La demande de renvoi RPJC"), _ => ("Transmission de conclusions RPJC", "La transmission de conclusions RPJC"),
        };
        return new(DestinataireEchange.Assistance, $"REJET EXTELIA {sujet} Greffe {greffe} - {baseGreffe} le {Le(le)}", $"{texte} d'id {id} vient d'être rejeté par Extelia.{Rc}Motif du rejet {motif}");
    }

    // ================================================================================================= LE TRIBUNAL DIGITAL

    public static CourrielEchange Saisine(string greffe, string baseGreffe, string type, string demande, DateTime le)
    {
        var libelle = LecteurTribunalDigital.Formalites.GetValueOrDefault(type, type);
        return new(DestinataireEchange.Greffe, $"Demande \"{libelle}\" du Tribunal Digital - Greffe : {Lieu(greffe, baseGreffe, le)} - Demande n° {demande}",
            $"Une demande de type \"{libelle}\" du Tribunal Digital vient d'être intégrée.{Rc}Vous devez valider la demande n° {demande}.");
    }

    /// <summary>_MailHlErreurAffaire, sans ses consignes de correction a la main dans la base.</summary>
    public static CourrielEchange SaisineSansAffaire(string greffe, string baseGreffe, string type, string demande, string formalite, string affaire, int id, DateTime le)
    {
        var libelle = LecteurTribunalDigital.Formalites.GetValueOrDefault(type, type);
        return new(DestinataireEchange.Assistance, $"Problème \"{libelle}\" du Tribunal Digital - Greffe : {Lieu(greffe, baseGreffe, le)} - Demande n° {demande}",
            $"Une demande de type \"{libelle}\" du Tribunal Digital vient d'être intégré et ne peut être traitée car le numéros d'affaire est introuvable. {Rc}Code greffe : {greffe}{Rc}N° de formalite : {formalite}{Rc}"
            + $"N° affaire reçu : {affaire}{Rc}Demande n° : {demande}{Rc}{Rc}(pour trouver l'enregistrement en base faire une recherche sur le champs DTDCREFO_ID_DTDCREFO_DEMAT_TRIBUNAL_DIGITAL_CREFO = {id} dans la table DEMAT_TRIBUNAL_DIGITAL_CREFO){Rc}{Rc}"
            + $"Vérifier le n° d'affaire et voir avec le greffe ce qu'il convient de faire. S’il s'agit d'une transmission de document des fois on reçoit le n° de la PC.{Rc}{Rc}"
            + $"La demande n° {demande} est peut être liée à un encaissement si le demandeur a payé par CB.");
    }

    // ================================================================================================= LES ANNONCES LEGALES

    /// <summary>EdiJalJudEdiSortant._EnvoisMailInfo : au journal et a son prestataire, quand le greffe a un prestataire ou que ce journal veut toujours l'etre.</summary>
    public static CourrielEchange? Bordereau(string nomGreffe, BordereauEnvoye b, AdressesEchange adresses)
    {
        if (string.IsNullOrEmpty(adresses.Prestataire) && adresses.JournauxForces?.Contains(b.Journal, StringComparison.Ordinal) != true) return null;
        var a = string.Join(";", new[] { b.AdresseJournal, adresses.Prestataire }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return a.Length == 0 ? null : new(DestinataireEchange.Journal, $"{nomGreffe} – Envoi des annonces légales ({b.Fichier})",
            $"Bonjour,{Rc}Nous vous informons que le fichier suivant sera déposé sur votre serveur FTP en fin de matinée ou dans la soirée (suivant l'heure de traitement du greffe) : {Rc}"
            + $"{b.Fichier} contenant {b.Annonces}{(b.Annonces > 1 ? " annonces." : " annonce.")}{Rc}Cordialement.{Rc}", a);
    }

    private static string Journaux(IReadOnlyList<RetourParution> retours)
    {
        var noms = retours.DistinctBy(r => r.CodeJournal).Select(r => $"{r.NomJournal ?? "Nom du JAL inconnu"} ({r.CodeJournal})").ToList();
        return noms.Count < 2 ? string.Concat(noms) : string.Join(", ", noms.Take(noms.Count - 1)) + " et " + noms[^1];
    }

    private static string Qui(IReadOnlyList<RetourParution> retours) => retours.DistinctBy(r => r.CodeJournal).Count() > 1 ? "Noms des JAL qui ont envoyé " : "Nom du JAL qui a envoyé ";

    /// <summary>MailManager.EnvoisMailInfoOuDoubleParution : un seul courriel par passage. Sans adresse d'information, le greffe n'est prevenu que des retours deja
    /// recus, a l'adresse de son service judiciaire (<paramref name="judiciaire"/>) ; l'assistance recoit copie de ceux-la.</summary>
    public static IReadOnlyList<CourrielEchange> Retours(string greffe, string nomGreffe, IReadOnlyList<RetourParution> retours, bool aUneAdresse, string? judiciaire)
    {
        var envois = new List<CourrielEchange>();
        if (retours.Count == 0) return envois;
        var (doubles, corrects) = (retours.Where(r => r.Double is not null).ToList(), retours.Where(r => r.Double is null).ToList());
        // Un journal inconnu n'est cherche que pour un courriel qui le nomme.
        var inconnus = (aUneAdresse ? retours : doubles).Where(r => r.NomJournal is null).Select(r => r.CodeJournal).Distinct().ToList();
        if (inconnus.Count > 0)
        {
            var un = inconnus.Count == 1;
            envois.Add(new(DestinataireEchange.Assistance, $"{greffe} - " + (un ? $"JAL '{inconnus[0]}' introuvable dans DESTINATAIRE_INSTITUTIONNEL" : "plusieurs JAL introuvables dans DESTINATAIRE_INSTITUTIONNEL"),
                "Nous venons de traiter un retour de parution JAL pour " + (un ? $" le code JAL : {inconnus[0]}." : $"les codes JAL suivants : {string.Join(", ", inconnus)}.")
                + $"{Rc}ATTENTION {(un ? "l'enregistrement n'existe pas" : "les enregistrements n'existent pas")} dans la table DESTINATAIRE_INSTITUTIONNEL.{Rc}{Rc}"
                + $"Corriger les enregistrements de la table PUBLICITE ou créer {(un ? "le code JAL" : "les codes JAL")} dans DESTINATAIRE_INSTITUTIONNEL.{Rc}{Rc}Greffe : {nomGreffe}"));
        }
        var (n, d) = (retours.Count, doubles.Count);
        if (d == 0)
        {
            if (aUneAdresse)
                envois.Add(new(DestinataireEchange.Greffe, $"Intégration {(n > 1 ? $"de {n} retours" : "d'un retour")} de parution JAL",
                    $"Bonjour,{Rc}{(n > 1 ? $"{n} retours de parution JAL viennent d'être intégrés" : "Un retour de parution JAL vient d'être intégré")} dans votre greffe.{Rc}"
                    + $"{Qui(corrects)}{(n > 1 ? "les retours : " : "le retour : ")}{Journaux(corrects)}{Rc}{Rc}Cordialement.{Rc}"));
            return envois;
        }
        var fin = $"Vous devez aller en GEDJUD pour supprimer les preuves de parution et factures erronnées (même si les données de parution sont identiques).{Rc}{Rc}"
            + $"Voici le détail des informations de parution reçues en double :{Rc}{string.Concat(doubles.Select(r => r.Double))}{Rc}Cordialement.";
        var nomsDoubles = $"{Qui(doubles)}{(d > 1 ? "les doubles retours : " : "le double retour : ")}{Journaux(doubles)}{Rc}{Rc}";
        var dejaRecus = d > 1 ? $"{d} retours de parution JAL déjà reçus" : "un retour de parution JAL déjà reçu";
        var (sujet, texte) = !aUneAdresse || n == d
            ? ($"ATTENTION : Intégration {(d > 1 ? $"de {dejaRecus}" : "d'" + dejaRecus)}",
               !aUneAdresse ? $"Bonjour,{Rc}ATTENTION un fichier de retour JAL avec {dejaRecus} vient d'être intégré dans votre greffe.{Rc}"
                   : $"Bonjour,{Rc}Un fichier de retour JAL vient d'être intégré dans votre greffe.{Rc}{Rc}ATTENTION : ce fichier contient uniquement {dejaRecus}.{Rc}")
            : ($"ATTENTION : Intégration de {n} retours de parution JAL dont {(d > 1 ? $"{d} déjà reçus" : "un déjà reçu")}",
               $"Bonjour,{Rc}Un fichier de retour JAL vient d'être intégré dans votre greffe.{Rc}{Rc}ATTENTION : ce fichier contient {n} retours de parution JAL dont {dejaRecus}.{Rc}"
               + $"{Qui(corrects)}{(n - d > 1 ? "les retours corrects : " : "le retour correct : ")}{Journaux(corrects)}{Rc}");
        texte += nomsDoubles + fin;
        envois.Add(new(DestinataireEchange.Greffe, sujet, texte, aUneAdresse ? null : judiciaire ?? ""));
        envois.Add(new(DestinataireEchange.Assistance, $"{greffe} - {sujet}",
            $"Copie du mail envoyé au greffe, surveiller si le greffe a bien supprimé les documents en GEDJUD.{Rc}{nomGreffe}{Rc}{new string('-', 80)}{Rc}{Rc}{texte}"));
        return envois;
    }

    // ================================================================================================= L'ENVOI

    /// <summary>Remet les courriels au service commun ; rend ceux qui n'ont pas pu partir. Sans expediteur ni adresse, rien ne part et rien n'est dit.</summary>
    internal static async Task<IReadOnlyList<string>> EnvoyerAsync(ServiceCourriels? service, string greffe, string section, AdressesEchange adresses, IEnumerable<CourrielEchange> courriels, CancellationToken ct)
    {
        var rates = new List<string>();
        if (service is null || string.IsNullOrEmpty(adresses.Expediteur)) return rates;
        foreach (var c in courriels)
        {
            var a = c.A ?? (c.Vers == DestinataireEchange.Greffe ? adresses.Greffe : adresses.Assistance);
            if (string.IsNullOrWhiteSpace(a)) continue;
            // RIG v2 l'envoie en texte brut ; le service remet du HTML : memes mots, memes retours a la ligne.
            var html = WebUtility.HtmlEncode(c.Texte).Replace("\r\n", "<br />", StringComparison.Ordinal);
            try
            {
                var envoi = await service.EnvoyerComposeAsync(greffe, new CourrielCompose("ECHANGE_" + section, adresses.Expediteur, a, c.Sujet, c.Texte, html, Origine: "EDI", Agent: MessagesExtelia.AgentEdi) { Pieces = c.Pieces }, ct);
                if (envoi.Erreur is { } erreur) rates.Add($"Courriel « {c.Sujet} » non envoyé : {erreur}");
            }
            catch (Exception e) when (e is SqlException or IOException or InvalidOperationException) { rates.Add($"Courriel « {c.Sujet} » non envoyé : {e.Message}"); }
        }
        return rates;
    }
}
