using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// CE QUE PORTE UNE INSCRIPTION, lu en base ou dans la saisie interrompue de la demande. Une réclamation ou un refus part avant que l'inscription
/// n'existe : RIG v2 la reconstitue alors en mémoire depuis DEMANDE.DMND_INTERROMPU (FT 861, PlugIn_E_ALL_INSCRIPTIONS_LOT2._GetInscriptionInterrompue).
/// Les colonnes gardent le nom de leur table : les opérations de FluxInscriptions.cs les écrivent sans savoir d'où elles viennent.
/// Non repris, comme dans RIG v2 : les mentions, la radiation et la copropriété d'un bateau.
/// </summary>
internal sealed partial class FluxInscriptions
{
    private sealed record Contenu(Ligne Inscription, Ligne? Creance, List<Ligne> Creanciers, List<Ligne> Debiteurs, List<Ligne> Biens, List<Ligne> Actes,
        List<Ligne> Mentions, Ligne? Radiation, Ligne? Warrant);

    private enum Nature { Texte, Date, Case, Montant, Entier }

    private readonly record struct Champ(string Ult, string Colonne, Nature Nature = Nature.Texte);

    private static readonly Champ[] ChampsInscription =
    [
        new("ultTypeInscription", "TypeSurete"), new("ultDateInscription", "DateInscription", Nature.Date), new("ultDateEffet", "DateEffet", Nature.Date),
        new("ultDatePeremption", "DatePeremption", Nature.Date), new("ultDateDiffusion", "DateDiffusion", Nature.Date),
        new("ultInscriptionParTransfert", "EstParTransfert", Nature.Case), new("ultRenouvelable", "EstRenouvelable", Nature.Case),
    ];

    private static readonly Champ[] ChampsCreance =
    [
        new("ultMontantTotal", "MontantTotal", Nature.Montant), new("ultDevise", "Monnaie"), new("ultDateEcheance", "DateEcheance", Nature.Date),
        new("ultDateExigibilite", "DateExpiration", Nature.Date), new("ultDateExpiration", "DateExpiration", Nature.Date), new("ultSaufMemoire", "EstSaufMemoire", Nature.Case),
        new("ultMontantTauxInteret", "TauxInteret"), new("ultCreancesFutures", "CreancesFutures"),
    ];

    private static readonly Champ[] ChampsClauses =
    [
        new("ultArticle244", "AvecArticle244", Nature.Case), new("ultDispositionParticuliere", "AvecDispositionsParticulieres", Nature.Case),
        new("ultAlienableChosesFongibles", "SontChosesAlienables", Nature.Case), new("ultDeplacableChosesFongibles", "SontChosesDeplacables", Nature.Case),
        new("ultPacteCommissoire", "AvecPacteCommissoire", Nature.Case), new("ultActionResolutoire", "AvecActionResolutoire", Nature.Case),
        new("ultAlienablePartsSociales", "SontPartsAlienables", Nature.Case), new("ultMarqueBrevetDessinModele", "AvecProprieteIndustrielle", Nature.Case),
    ];

    private static readonly Champ[] ChampsCreancier =
    [
        new("ultCivilite", "Civilite"), new("ultPatronyme", "Denomination"), new("ultPrenoms", "Prenoms"), new("ultNomUsage", "NomUsage"),
        new("ultFormeJuridique", "FormeJuridique"), new("ultAdresse", "IdAdresse", Nature.Entier), new("ultSiren", "Siren"), new("ultRcsVille", "CodeGreffe"),
    ];

    private static readonly Champ[] ChampsDomicile = [new("ultTexte", "DomicileElu"), new("ultAdresse", "IdAdresseDomicileElu", Nature.Entier)];

    private static readonly Champ[] ChampsDebiteur =
    [
        new("ultSiren", "Siren"), new("ultCivilite", "Civilite"), new("ultDesignation", "Designation"), new("ultDenomination", "Denomination"),
        new("ultPrenom", "Prenoms"), new("ultPatronyme", "Patronyme"), new("ultAdresse", "IdAdresse", Nature.Entier),
        new("TextMatriculeEmployeur", "MatriculeEmployeur"), new("ultIdEntreprise", "IdIdentite", Nature.Entier),
    ];

    private static readonly Champ[] ChampsBien =
    [
        new("ultSaisiePartielle", "SaisiePartielle", Nature.Case), new("ultFactureAnnexee", "AvecFactureAnnexee", Nature.Case), new("ultTypeBien", "TypeBien"),
        new("ultDescriptionBien", "Description"), new("ultAdresse", "IdAdresse", Nature.Entier), new("ultQualite", "Qualite"), new("ultQuantite", "Nombre"),
        new("ultTypeCategorieBien", "CategorieBien"), new("ultGardien", "Gardien"), new("ultMarque", "Marque"), new("ultNumSerie", "NumeroSerie"),
        new("ultValeur", "Valeur", Nature.Montant), new("ultDiminutionStockEngage", "AvecDiminutionStocks", Nature.Case),
        new("ultDeplacement", "EstDeplacable", Nature.Case), new("MontantElementIncorporel", "PrixElementIncorporel", Nature.Montant),
        new("MontantMarchandise", "PrixMarchandise", Nature.Montant), new("MontantMateriel", "PrixMateriel", Nature.Montant),
        new("MontantTotal", "PrixTotal", Nature.Montant), new("ultImmatriculationBien", "NumeroImmatriculation"), new("ultDesignationContrat", "DesignationContrat"),
        new("ultAutresElements", "AutresElements"),
    ];

    private static readonly Champ[] ChampsActe =
    [
        new("ultCodeActe", "TypeActe"), new("ultDateActe", "DateActe", Nature.Date), new("ultAuteurActe", "Auteur"), new("ultReponseImpayeActe", "ReponseImpaye"),
        new("ultTextLocalisation", "LocalisationAuteur"), new("ultDateEnregistrement", "DateEnregistrement", Nature.Date),
        new("ultTextLieuEnregistrement", "LieuEnregistrement"), new("IntDureeValidite", "DureeValidite"),
    ];

    private static readonly Champ[] ChampsWarrant =
    [
        new("ultIsProprietaireAvise", "EstProprietaireAvise", Nature.Case), new("ultDispenseAEscompteur", "EstDispenseEscompteur", Nature.Case), new("ultQualiteDebiteur", "QualiteDebiteur"),
        new("ultDateEnvoiLRAR", "DateEnvoiRecommande", Nature.Date), new("ultDateOpposition", "DateOpposition", Nature.Date),
        new("ultNumOrdreAvise", "AvecNumeroOrdre", Nature.Case), new("ultAcceptationGarde", "EstGardeAcceptee", Nature.Case),
        new("ultInterdictionAlienerChoseFongible", "EstAlienationInterdite", Nature.Case), new("ultCheckBoxParTransfert", "EstWarrantTransfere", Nature.Case),
        new("ultTextNumOldIns", "NumeroInitial"), new("ultDateOldIns", "DateInitiale", Nature.Date), new("ultTextOldLieuIns", "LieuInitial"),
    ];

    /// <summary>Ce que porte une inscription enregistrée.</summary>
    private async Task<Contenu> ContenuAsync(Ligne inscription)
    {
        var id = inscription.N("Id");
        return new(inscription, CreanceDe(inscription), await CreanciersAsync(id), await DebiteursAsync(id), await BiensAsync(id), await ActesAsync(id), await MentionsAsync(id),
            await UneAsync("SELECT TOP (1) * FROM rcs.FormaliteSurete WHERE IdSurete = @p AND Nature = N'Radiation' ORDER BY Ordre", id), WarrantDe(inscription));
    }

    /// <summary>L'inscription de la saisie interrompue de la demande ; null sans saisie lisible, ou sans type d'inscription.</summary>
    private async Task<Contenu?> ContenuSaisiAsync(Ligne demande)
    {
        XElement saisie;
        try { saisie = XElement.Parse(demande.T("SaisieInterrompue")); }
        catch (XmlException) { return null; }
        if (Saisies(saisie, "OPE_INSCRIPTION").FirstOrDefault() is not { } operation || Valeur(operation, "ultTypeInscription") == "") return null;
        var inscription = Recopier(operation, ChampsInscription);

        Ligne? creance = null;
        if (Saisies(saisie, "OPE_CREANCE_ENDETTEMENT").FirstOrDefault() is { } c)
        {
            var colonnes = Colonnes(c, ChampsCreance);
            // Les clauses ont leur propre opération ; dans une saisie plus ancienne, elles sont directement sous la créance.
            foreach (var (colonne, valeur) in Colonnes(Saisies(c, "OPE_CREANCE_MENTIONS").FirstOrDefault() ?? c, ChampsClauses)) colonnes[colonne] = valeur;
            if (colonnes.Count > 0) creance = new(colonnes);
        }

        // Le domicile élu, sous le même groupe que son créancier, seulement si le type d'inscription le montre.
        var domicilie = Reglage(inscription, "EtatDomicileElu") is "1" or "2" or "3" or "4";
        List<Ligne> creanciers = [];
        foreach (var o in Saisies(saisie, "OPE_CREANCIER"))
        {
            var colonnes = Colonnes(o, ChampsCreancier);
            if (string.IsNullOrWhiteSpace(colonnes.GetValueOrDefault("Denomination") as string)) continue;
            if (domicilie && o.Parent is { } groupe && Saisies(groupe, "OPE_DOMICILE_ELU").FirstOrDefault() is { } d)
                foreach (var (colonne, valeur) in await DomicileSaisiAsync(d)) colonnes[colonne] = valeur;
            colonnes["Ordre"] = creanciers.Count + 1;
            creanciers.Add(new(colonnes));
        }

        List<Ligne> debiteurs = [];
        foreach (var o in Saisies(saisie, "OPEG_DEBITEUR"))
        {
            var colonnes = Colonnes(o, ChampsDebiteur);
            if (!colonnes.ContainsKey("Denomination") && !colonnes.ContainsKey("Designation"))
            {
                if (!colonnes.TryGetValue("Patronyme", out var patronyme)) continue;
                colonnes["Designation"] = $"{patronyme} {colonnes.GetValueOrDefault("Prenoms")}".Trim();
            }
            if (colonnes.GetValueOrDefault("IdIdentite") is int entreprise) colonnes["FormeJuridique"] = await FormeDebiteurAsync(entreprise);
            colonnes["Ordre"] = debiteurs.Count + 1;
            debiteurs.Add(new(colonnes));
        }

        List<Ligne> actes = [];
        foreach (var o in Saisies(saisie, "OPE_ACTE_ENDETTEMENT"))
            if (Colonnes(o, ChampsActe) is { Count: > 0 } colonnes)
            {
                colonnes["LibelleActe"] = (await ReferenceAsync("rcs.TypeActeSurete", "Code", colonnes.GetValueOrDefault("TypeActe") as string ?? ""))?["Libelle"];
                actes.Add(new(colonnes));
            }

        var biens = Saisies(saisie, "OPEG_BIEN_CONCERNE").Select(o => Colonnes(o, ChampsBien)).Where(b => b.Count > 0).Select(b => new Ligne(b)).ToList();
        var warrant = Saisies(saisie, "OPE_WARRANT").FirstOrDefault() is { } w && Colonnes(w, ChampsWarrant) is { Count: > 0 } garanti ? new Ligne(garanti) : null;
        return new(inscription, creance, creanciers, debiteurs, biens, actes, [], null, warrant);
    }

    /// <summary>Le domicile élu saisi ; une adresse que la base n'a pas est ignorée.</summary>
    private async Task<Dictionary<string, object?>> DomicileSaisiAsync(XElement operation)
    {
        var colonnes = Colonnes(operation, ChampsDomicile);
        if (colonnes.TryGetValue("IdAdresseDomicileElu", out var adresse) && await UneAsync("SELECT Id FROM rcs.Adresse WHERE Id = @p", adresse) is null) colonnes.Remove("IdAdresseDomicileElu");
        return colonnes;
    }

    /// <summary>La forme juridique du débiteur n'est pas saisie : celle de la société du dernier dossier de l'entreprise, à défaut de dossier celle du non-inscrit.</summary>
    private async Task<object?> FormeDebiteurAsync(int entreprise)
        => await UneAsync($"""
            SELECT TOP (1) d.Id, (SELECT TOP (1) m.FormeJuridique FROM rcs.InscritMoral AS m WHERE m.IdDossier = d.Id) AS Forme
            FROM rcs.Dossier AS d WHERE d.Genre = 'Rcs' AND {PersonnesRcs.MemePersonne("d.IdIdentite", "@p")} ORDER BY CASE WHEN d.DateRadiation IS NULL THEN 1 ELSE 2 END, d.DateImmatriculation DESC
            """, entreprise) is { } dossier ? dossier["Forme"]
           : (await UneAsync($"SELECT TOP (1) FormeJuridique AS Forme FROM rcs.NonInscrit WHERE {PersonnesRcs.MemePersonne("IdIdentite", "@p")} ORDER BY Id", entreprise))?["Forme"];

    /// <summary>Les opérations de ce nom, sans celles que l'agent a supprimées à l'écran (elles, ou leur groupe).</summary>
    private static List<XElement> Saisies(XElement saisie, string operation)
        => [.. saisie.Descendants().Where(o => o.Name.LocalName.EndsWith("." + operation, StringComparison.Ordinal) && !o.AncestorsAndSelf().Any(a => (string?)a.Attribute("Deleted") == "true"))];

    private static string Valeur(XElement operation, string ult) => ((string?)operation.Element(ult)?.Attribute("ValeurObj") ?? "").Trim();

    private static Ligne Recopier(XElement operation, Champ[] champs) => new(Colonnes(operation, champs));

    /// <summary>Les champs remplis de l'opération. « 0 » (identifiant vide) et « false » (case non cochée) valent un champ vide ; une valeur illisible aussi.</summary>
    private static Dictionary<string, object?> Colonnes(XElement operation, Champ[] champs)
    {
        var colonnes = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var champ in champs)
        {
            var texte = Valeur(operation, champ.Ult);
            if (texte is "" or "0" || texte.Equals("false", StringComparison.OrdinalIgnoreCase)) continue;
            object? valeur = champ.Nature switch
            {
                Nature.Date => DateTime.TryParse(texte, FluxModelesHtml.Fr, out var d) ? d : null,
                Nature.Case => texte.Equals("true", StringComparison.OrdinalIgnoreCase) || texte == "1" ? true : null,
                Nature.Montant => decimal.TryParse(string.Concat(texte.Where(c => !char.IsWhiteSpace(c))).Replace(',', '.'), CultureInfo.InvariantCulture, out var m) ? m : null,
                Nature.Entier => int.TryParse(texte, CultureInfo.InvariantCulture, out var n) ? n : null,
                _ => texte,
            };
            if (valeur is not null) colonnes[champ.Colonne] = valeur;
        }
        return colonnes;
    }
}
