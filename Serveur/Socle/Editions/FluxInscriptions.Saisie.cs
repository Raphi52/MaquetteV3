using System.Globalization;
using System.Xml;
using System.Xml.Linq;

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
        new("ultTypeInscription", "TypeInscription"), new("ultDateInscription", "DateInscription", Nature.Date), new("ultDateEffet", "DateEffet", Nature.Date),
        new("ultDatePeremption", "DatePeremption", Nature.Date), new("ultDateDiffusion", "DateDiffusion", Nature.Date),
        new("ultInscriptionParTransfert", "ParTransfert", Nature.Case), new("ultRenouvelable", "Renouvelable", Nature.Case),
    ];

    private static readonly Champ[] ChampsCreance =
    [
        new("ultMontantTotal", "MontantTotal", Nature.Montant), new("ultDevise", "Monnaie"), new("ultDateEcheance", "DateEcheance", Nature.Date),
        new("ultDateExigibilite", "DateExpiration", Nature.Date), new("ultDateExpiration", "DateExpiration", Nature.Date), new("ultSaufMemoire", "SaufMemoire", Nature.Case),
        new("ultMontantTauxInteret", "TauxInteret"), new("ultCreancesFutures", "CreancesFutures"),
    ];

    private static readonly Champ[] ChampsClauses =
    [
        new("ultArticle244", "Article244", Nature.Case), new("ultDispositionParticuliere", "DispositionsParticulieres", Nature.Case),
        new("ultAlienableChosesFongibles", "AlienableChosesFongibles", Nature.Case), new("ultDeplacableChosesFongibles", "DeplacableChosesFongibles", Nature.Case),
        new("ultPacteCommissoire", "PacteCommissoire", Nature.Case), new("ultActionResolutoire", "ActionResolutoire", Nature.Case),
        new("ultAlienablePartsSociales", "AlienablePartsSociales", Nature.Case), new("ultMarqueBrevetDessinModele", "MarqueBrevetDessinModele", Nature.Case),
    ];

    private static readonly Champ[] ChampsCreancier =
    [
        new("ultCivilite", "CREND_CIVILITE"), new("ultPatronyme", "CREND_NOM"), new("ultPrenoms", "CREND_PRENOMS"), new("ultNomUsage", "CREND_NOM_USAGE"),
        new("ultFormeJuridique", "CREND_FORME_JURIDIQUE_UTI"), new("ultAdresse", "CREND_ID_ADRBS", Nature.Entier), new("ultSiren", "CREND_NUM_SIREN"), new("ultRcsVille", "CREND_RCS_VILLE"),
    ];

    private static readonly Champ[] ChampsDomicile = [new("ultTexte", "DMCEL_TEXTE"), new("ultAdresse", "DMCEL_ID_ADRBS", Nature.Entier)];

    private static readonly Champ[] ChampsDebiteur =
    [
        new("ultSiren", "DBEND_NUM_SIREN"), new("ultCivilite", "DBEND_CIVILITE"), new("ultDesignation", "DBEND_DESIGNATION"), new("ultDenomination", "DBEND_DENOMINATION"),
        new("ultPrenom", "DBEND_PRENOMS"), new("ultPatronyme", "DBEND_PATRONYME"), new("ultAdresse", "DBEND_ID_ADRBS", Nature.Entier),
        new("TextMatriculeEmployeur", "DBEND_NUM_MATRICULE_EMPLOYEUR"), new("ultIdEntreprise", "DBEND_ID_RPRTR", Nature.Entier),
    ];

    private static readonly Champ[] ChampsBien =
    [
        new("ultSaisiePartielle", "BNCNC_SAISIE_PARTIELLE", Nature.Case), new("ultFactureAnnexee", "BNCNC_FACT_ANNEXEE", Nature.Case), new("ultTypeBien", "BNCNC_TYPE_BIEN"),
        new("ultDescriptionBien", "BNCNC_DESCRIPTION"), new("ultAdresse", "BNCNC_ID_ADRBS", Nature.Entier), new("ultQualite", "BNCNC_QUALITE"), new("ultQuantite", "BNCNC_NOMBRE"),
        new("ultTypeCategorieBien", "BNCNC_TYPE_CATEGORIE_BIEN"), new("ultGardien", "BNCNC_GARDIEN"), new("ultMarque", "BNCNC_MARQUE"), new("ultNumSerie", "BNCNC_NUMERO_SERIE"),
        new("ultValeur", "BNCNC_VALEUR", Nature.Montant), new("ultDiminutionStockEngage", "BNCNC_DIMINUTION_PART_STOCKS", Nature.Case),
        new("ultDeplacement", "BNCNC_DEPLACEMENT", Nature.Case), new("MontantElementIncorporel", "BNCNC_PRIX_ELEMENT_INCORPOREL", Nature.Montant),
        new("MontantMarchandise", "BNCNC_PRIX_MARCHANDISE", Nature.Montant), new("MontantMateriel", "BNCNC_PRIX_MATERIEL", Nature.Montant),
        new("MontantTotal", "BNCNC_PRIX_TOTAL", Nature.Montant), new("ultImmatriculationBien", "BNCNC_NUM_IMMAT"), new("ultDesignationContrat", "BNCNC_DESIGNATION_CONTRAT"),
        new("ultAutresElements", "BNCNC_AUTRES_ELEMENTS"),
    ];

    private static readonly Champ[] ChampsActe =
    [
        new("ultCodeActe", "ACEND_CODE_ACTE_END"), new("ultDateActe", "ACEND_DATE_ACTE", Nature.Date), new("ultAuteurActe", "ACEND_AUTEUR"), new("ultReponseImpayeActe", "ACEND_REPONSE_IMPAYE"),
        new("ultTextLocalisation", "ACEND_LOCALISATION_AUTEUR"), new("ultDateEnregistrement", "ACEND_DATE_ENREGISTREMENT", Nature.Date),
        new("ultTextLieuEnregistrement", "ACEND_LIEU_ENREGISTREMENT"), new("IntDureeValidite", "ACEND_DUREE_VALIDITE"),
    ];

    private static readonly Champ[] ChampsWarrant =
    [
        new("ultIsProprietaireAvise", "WARRAN_IS_AVIS", Nature.Case), new("ultDispenseAEscompteur", "WARRAN_DISPENSE_A_ESCOMPTE", Nature.Case), new("ultQualiteDebiteur", "WARRAN_QUALITE_DEBITEUR"),
        new("ultDateEnvoiLRAR", "WARRAN_DATE_ENVOI_LRAR", Nature.Date), new("ultDateOpposition", "WARRAN_DATE_OPPOSITION", Nature.Date),
        new("ultNumOrdreAvise", "WARRAN_NUM_ORDRE_ATTRIB", Nature.Case), new("ultAcceptationGarde", "WARRAN_ACCEPTATION_GARDE", Nature.Case),
        new("ultInterdictionAlienerChoseFongible", "WARRAN_INTERDICTION_ALIENER", Nature.Case), new("ultCheckBoxParTransfert", "WARRAN_IS_TRANSFERT", Nature.Case),
        new("ultTextNumOldIns", "WARRAN_NUM_INITIAL"), new("ultDateOldIns", "WARRAN_DATE_INITIAL", Nature.Date), new("ultTextOldLieuIns", "WARRAN_LIEU_INITIAL"),
    ];

    /// <summary>Ce que porte une inscription enregistrée.</summary>
    private async Task<Contenu> ContenuAsync(Ligne inscription)
    {
        var id = inscription.N("Id");
        return new(inscription, await CreanceAsync(inscription), await CreanciersAsync(id), await DebiteursAsync(id), await BiensAsync(id), await ActesAsync(id), await MentionsAsync(id),
            await UneAsync("SELECT TOP (1) * FROM v2.RADIATION_TOTALE WHERE RDTTL_ID_INSCR = @p ORDER BY RDTTL_ID_RDTTL", id), await WarrantAsync(id));
    }

    /// <summary>L'inscription de la saisie interrompue de la demande ; null sans saisie lisible, ou sans type d'inscription.</summary>
    private async Task<Contenu?> ContenuSaisiAsync(Ligne demande)
    {
        XElement saisie;
        try { saisie = XElement.Parse(demande.T("DMND_INTERROMPU")); }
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
            if (string.IsNullOrWhiteSpace(colonnes.GetValueOrDefault("CREND_NOM") as string)) continue;
            if (domicilie && o.Parent is { } groupe && Saisies(groupe, "OPE_DOMICILE_ELU").FirstOrDefault() is { } d) colonnes["Domicile"] = await DomicileSaisiAsync(d);
            colonnes["CREND_NUM_ORDRE"] = creanciers.Count + 1;
            creanciers.Add(new(colonnes));
        }

        List<Ligne> debiteurs = [];
        foreach (var o in Saisies(saisie, "OPEG_DEBITEUR"))
        {
            var colonnes = Colonnes(o, ChampsDebiteur);
            if (!colonnes.ContainsKey("DBEND_DENOMINATION") && !colonnes.ContainsKey("DBEND_DESIGNATION"))
            {
                if (!colonnes.TryGetValue("DBEND_PATRONYME", out var patronyme)) continue;
                colonnes["DBEND_DESIGNATION"] = $"{patronyme} {colonnes.GetValueOrDefault("DBEND_PRENOMS")}".Trim();
            }
            if (colonnes.GetValueOrDefault("DBEND_ID_RPRTR") is int entreprise) colonnes["DBEND_FORME_JURIDIQUE_UTI"] = await FormeDebiteurAsync(entreprise);
            colonnes["DBEND_NUM_ORDRE"] = debiteurs.Count + 1;
            debiteurs.Add(new(colonnes));
        }

        List<Ligne> actes = [];
        foreach (var o in Saisies(saisie, "OPE_ACTE_ENDETTEMENT"))
            if (Colonnes(o, ChampsActe) is { Count: > 0 } colonnes)
            {
                colonnes["LibelleActe"] = (await ReferenceAsync("v2.CODE_ACTE_END", "R_CODEACTEEN_VALEUR", colonnes.GetValueOrDefault("ACEND_CODE_ACTE_END") as string ?? ""))?["R_CODEACTEEN_LIBELLE_ECRAN"];
                actes.Add(new(colonnes));
            }

        var biens = Saisies(saisie, "OPEG_BIEN_CONCERNE").Select(o => Colonnes(o, ChampsBien)).Where(b => b.Count > 0).Select(b => new Ligne(b)).ToList();
        var warrant = Saisies(saisie, "OPE_WARRANT").FirstOrDefault() is { } w && Colonnes(w, ChampsWarrant) is { Count: > 0 } garanti ? new Ligne(garanti) : null;
        return new(inscription, creance, creanciers, debiteurs, biens, actes, [], null, warrant);
    }

    /// <summary>Le domicile élu saisi ; une adresse que la base n'a pas est ignorée, null s'il ne reste rien.</summary>
    private async Task<Ligne?> DomicileSaisiAsync(XElement operation)
    {
        var colonnes = Colonnes(operation, ChampsDomicile);
        if (colonnes.TryGetValue("DMCEL_ID_ADRBS", out var adresse) && await UneAsync("SELECT Id FROM rcs.Adresse WHERE Id = @p", adresse) is null) colonnes.Remove("DMCEL_ID_ADRBS");
        return colonnes.Count == 0 ? null : new(colonnes);
    }

    /// <summary>La forme juridique du débiteur n'est pas saisie : celle de la société du dernier dossier de l'entreprise, à défaut de dossier celle du non-inscrit.</summary>
    private async Task<object?> FormeDebiteurAsync(int entreprise)
        => await UneAsync("""
            SELECT TOP (1) d.Id, (SELECT TOP (1) m.INSPM_FORME_JURIDIQUE_UTI FROM v2.INSCRIT_PM AS m WHERE m.INSPM_ID_DSRCS = d.Id) AS Forme
            FROM rcs.Dossier AS d WHERE d.IdIdentite = @p ORDER BY CASE WHEN d.DateRadiation IS NULL THEN 1 ELSE 2 END, d.DateImmatriculation DESC
            """, entreprise) is { } dossier ? dossier["Forme"]
           : (await UneAsync("SELECT TOP (1) NINSC_FORME_JURIDIQUE_UTI AS Forme FROM v2.NON_INSCRIT WHERE NINSC_ID_RPRTR = @p ORDER BY NINSC_ID_NINSC", entreprise))?["Forme"];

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
