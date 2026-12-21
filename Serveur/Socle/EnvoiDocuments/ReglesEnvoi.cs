using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Courriels;

namespace RigV3.Serveur.Socle.EnvoiDocuments;

/// <summary>
/// LES REGLES DE L'ENVOI D'UN DOCUMENT, une seule fois : les gestes (<see cref="EnvoiDesDocuments"/>) et la liste de l'ecran
/// (<see cref="CourrielsDesDocuments"/>) les appellent toutes deux -- un bouton grise a l'ecran l'est pour le motif meme que le geste rendrait.
/// </summary>
internal static class ReglesEnvoi
{
    /// <summary>Pourquoi « Envoyer par courriel » ne se fait pas ; null : il se fait. Un document deja parti se renvoie (une nouvelle ligne, comme
    /// « Renvoyer par mail » des demandes de RIG v2, OPE_RESULTATS.tsmiRenvoyerMail_Click) ; un courriel en file part maintenant ; un courriel en
    /// erreur se relance (son geste a lui).</summary>
    internal static string? MotifNonEnvoyable(EditionCourriel e, LigneCourriel? l, bool filePresente)
    {
        if (!filePresente) return MessagesEnvoiDocuments.SansFile;
        if (e.Document is null) return MessagesEnvoiDocuments.NonProduit(e.Libelle);
        if (l?.Etat == EtatsCourrielDocument.Erreur) return MessagesEnvoiDocuments.EnErreur(e.Libelle);
        if (l?.Etat == EtatsCourrielDocument.AEnvoyer) return null;
        return e.TypeModele is null ? MessagesEnvoiDocuments.SansModele(e.Libelle) : null;
    }

    /// <summary>Pourquoi « Relancer l'envoi » ne se fait pas (OPE_POOL.cmsPoolEdit_Opening, :281-305 : document produit, courriel en erreur, non
    /// annule) ; null : il se fait.</summary>
    internal static string? MotifNonRelancable(EditionCourriel e, LigneCourriel? l)
    {
        if (l is null) return MessagesEnvoiDocuments.NonRelancable;
        if (l.Annulee is not null) return MessagesEnvoiDocuments.AnnuleNonRelancable;
        if (l.Erreur is null || l.Envoyee is not null) return MessagesEnvoiDocuments.NonRelancable;
        return e.Document is null ? MessagesEnvoiDocuments.NonProduit(e.Libelle) : null;
    }

    /// <summary>Pourquoi « Annuler l'envoi » ne se fait pas (DemandeEditionEmail.IsEnvoiAnnulable, :386-388 : ni parti ni deja annule) ; null : il
    /// se fait.</summary>
    internal static string? MotifNonAnnulable(LigneCourriel? l, bool colonneAnnulation)
    {
        if (l is null) return MessagesEnvoiDocuments.AucunCourriel;
        if (l.Annulee is not null) return MessagesEnvoiDocuments.DejaAnnule;
        if (l.Envoyee is not null) return MessagesEnvoiDocuments.DejaParti;
        return colonneAnnulation ? null : MessagesEnvoiDocuments.SansAnnulation;
    }

    /// <summary>La phase d'une edition sortie de l'erreur (OPE_POOL._RetirerPhaseErreur, :944-952) : EZ -> E, PZ -> P, une autre « …Z » sans son Z ;
    /// null : elle n'est pas en erreur.</summary>
    internal static string? HorsErreur(string phase)
        => phase.Contains('Z', StringComparison.Ordinal) ? phase.Replace("Z", "", StringComparison.Ordinal) : null;

    /// <summary>
    /// Les destinataires, chaque code de liste de diffusion (une entree sans « @ ») remplace par ses adresses si la liste est active et judiciaire,
    /// retire sinon (DemandeEditionEmail.RemplacerListesDiffusions et GetEmailByListeDiffusion, :675-718 : « dans le tableau lot 2, on autorise le
    /// judiciaire seulement »). Une etiquette du greffe ([ADRESSE_MAIL_…]) reste : le socle des courriels la remplace a l'envoi.
    /// </summary>
    internal static string RemplacerListes(string? adresses, IReadOnlyDictionary<string, (string Adresses, bool Actif, bool Judiciaire)> listes)
    {
        var retour = new List<string>();
        foreach (var brute in (adresses ?? "").Split(';'))
        {
            var adresse = brute.Trim();
            if (adresse.Length == 0) continue;
            if (adresse.Contains('@', StringComparison.Ordinal) || (adresse.Contains('[', StringComparison.Ordinal) && adresse.Contains(']', StringComparison.Ordinal)))
                retour.Add(adresse);
            else if (listes.TryGetValue(adresse, out var liste) && liste.Actif && liste.Judiciaire && liste.Adresses.Trim().Length > 0)
                retour.Add(liste.Adresses.Trim());
        }
        return string.Join(";", retour);
    }

    /// <summary>Les adresses mal formees d'une liste (DemandeEditionEmail.EnvoyerMail, :599-610 : RegEx.Email ; une etiquette du greffe passe).</summary>
    internal static List<string> Invalides(string adresses)
        => [.. adresses.Split(';').Select(a => a.Trim())
                   .Where(a => a.Length > 0 && !(a.Contains('[', StringComparison.Ordinal) && a.Contains(']', StringComparison.Ordinal)) && !ReglesCourriels.EstAdresse(a))
                   .Distinct(StringComparer.Ordinal)];

    /// <summary>Le texte suivi de la signature active du modele (EmailModel.CorpsAvecSignature, EmailModel.cs:131-166) : en HTML, un saut
    /// « &lt;br /&gt; » sauf si le texte finit ou la signature commence par un paragraphe ; en texte, un saut de ligne (« | » dans un texte de la V3).</summary>
    internal static string AvecSignature(string corps, bool html, ModeleEnvoi? modele)
    {
        if (modele is not { SignatureActive: true } || string.IsNullOrWhiteSpace(modele.Signature)) return corps;
        var signature = modele.Signature;
        if (!html) return corps + "|" + signature;
        var fin = corps.TrimEnd();
        var debut = signature.TrimStart();
        var paragraphe = fin.EndsWith("</p>", StringComparison.OrdinalIgnoreCase) || debut.StartsWith("<p>", StringComparison.OrdinalIgnoreCase)
                         || debut.StartsWith("<p ", StringComparison.OrdinalIgnoreCase);
        return corps + (paragraphe ? "" : "<br />") + signature;
    }
}

/// <summary>
/// L'ENVOI PAR COURRIEL DE CHAQUE DOCUMENT de la liste « Documents produits » : l'etat de sa derniere ligne de courriel (colonnes « Mail » et
/// « Date d'envoi » de la File des editions, OPE_POOL.GetItem : « Annulé le … » pour un envoi annule) et le motif de chacun de ses trois gestes,
/// par les regles memes des gestes (<see cref="ReglesEnvoi"/>). Lecture seule, sans transaction.
/// </summary>
internal static class CourrielsDesDocuments
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    internal static async Task<Dictionary<int, CourrielDuDocument>> LireAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var resultat = new Dictionary<int, CourrielDuDocument>();
        if (ids.Count == 0) return resultat;
        var c = await FileCourriels.ColonnesAsync(cn, null, FileCourriels.Table, ct);
        var presente = FileCourriels.Presente(c);
        var editions = await FileCourriels.EditionsAsync(cn, null, ids, ct);
        var dernieres = await FileCourriels.DernieresAsync(cn, null, c, ids, ct);
        foreach (var (id, e) in editions)
        {
            var l = dernieres.GetValueOrDefault(id);
            var etat = l?.Etat ?? EtatsCourrielDocument.Aucun;
            var libelle = etat switch
            {
                EtatsCourrielDocument.Envoye => $"Envoyé le {l!.Envoyee!.Value.ToString("dd/MM/yyyy HH:mm", Fr)} à {l.A}",
                EtatsCourrielDocument.Erreur => $"En erreur : {l!.Erreur}",
                EtatsCourrielDocument.Annule => $"Annulé le {l!.Annulee!.Value.ToString("dd/MM/yyyy", Fr)}",
                EtatsCourrielDocument.AEnvoyer => $"En file pour {l!.A}",
                _ => "",
            };
            resultat[id] = new CourrielDuDocument(etat, libelle, l?.Erreur, l?.Envoyee, l?.A ?? e.Adresse,
                ReglesEnvoi.MotifNonEnvoyable(e, l, presente), ReglesEnvoi.MotifNonRelancable(e, l),
                ReglesEnvoi.MotifNonAnnulable(l, c.Contains("DMEEE_DATE_ANNULATION")));
        }
        return resultat;
    }
}
