using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// Les bénéficiaires effectifs d'une formalité de l'INPI (lot 15 du plan-9ec7f16d) : le complément que RIG v2 en tire et range dans
/// DEMAT_LIASSE_CFE.DMTLCF_XML_COMPLEMENT (LiasseCfeEdiV2._GetXmlComplementaireBe, 27 315 des 37 358 liasses depuis 2025), et ce que la
/// référence du flux en dit (EdiInpiFormalite.TraiterFichier, InpiForma.GetReferenceFluxEdi…). L'ordre des éléments est celui des classes
/// de la V2 (dmat_complementaire_form.cs puis dmat_complementaire_form.Inpi.cs).
/// </summary>
internal static class InpiBeneficiaires
{
    private static readonly XName Nul = XName.Get("nil", "http://www.w3.org/2001/XMLSchema-instance");

    private static XElement? Champ(XElement? parent, string nom)
        => parent?.Element(nom) is { } e && (string?)e.Attribute(Nul) is not ("true" or "1") ? e : null;

    private static string? Texte(XElement? parent, string nom) => Champ(parent, nom)?.Value;

    private static XElement? Vers(string nom, string? valeur) => valeur is null ? null : valeur == "" ? new XElement(nom) : new XElement(nom, valeur);

    private static XElement? Morale(XElement formality) => Champ(Champ(formality, "content"), "personneMorale");

    /// <summary>Ajoute à la référence du flux ce que la V2 y écrit des bénéficiaires, après « NumNational » et avant « BE ».</summary>
    public static void Referencer(ParametresV2 reference, XElement formality)
    {
        if (Morale(formality) is not { } morale) return;
        reference.Fixer("Mode38F", Texte(morale, "mode38F") ?? "null");
        if (Champ(morale, "beneficiairesEffectifs") is not { } liste) return;
        var tous = liste.Elements("BeneficiairesEffectifs").ToList();
        reference.Fixer("NbBE", tous.Count.ToString(CultureInfo.InvariantCulture));
        if (tous.Count == 0) return;
        // « order by » d'un booléen nullable : null, puis faux, puis vrai ; Boolean.ToString() met la majuscule.
        string Modes(string champ, string prefixe) => string.Concat(tous.Select(b => Texte(b, champ)).Distinct().OrderBy(v => v is null ? 0 : v == "false" ? 1 : 2)
            .Select(v => $"--{prefixe}{(v is null ? "null" : v == "true" ? "True" : "False")}--"));
        reference.Fixer("AllIs38F", Modes("is38FIdentite", "Id") + Modes("is38FAddress", "Adr") + Modes("is38FModalitesControle", "Mod"));
        reference.Fixer("AllStatutPourLaFormalite", string.Concat(tous.Select(b => Texte(b, "statutPourLaFormalite")).Distinct()
            .OrderBy(v => v is null ? int.MinValue : int.Parse(v, CultureInfo.InvariantCulture)).Select(v => $"--{v ?? "null"}--")));
        reference.Fixer("ExistModifNom", tous.Any(b => Texte(b, "isModificationNom") == "true") ? "1" : "0");
        reference.Fixer("ExistModifPrenom", tous.Any(b => Texte(b, "isModificationPrenom") == "true") ? "1" : "0");
        static XElement? Personne(XElement b) => Champ(Champ(b, "beneficiaire"), "descriptionPersonne");
        reference.Fixer("ExistAncienNom", tous.Any(b => !string.IsNullOrWhiteSpace(Texte(Personne(b), "ancienNom"))) ? "1" : "0");
        reference.Fixer("ExistAncienPrenoms",
            tous.Any(b => Champ(Personne(b), "anciensPrenoms")?.Elements("string").Any(p => !string.IsNullOrWhiteSpace(p.Value)) == true) ? "1" : "0");
    }

    /// <summary>Le complément de la V2, null si la formalité ne dit rien des bénéficiaires. <paramref name="beneficiaires"/> : la pièce
    /// « beneficiaires_effectifs.xml » du zip (ArrayOfBeneficiairesEffectifs), absente quand il n'y en a pas.</summary>
    public static string? Complement(XElement formality, XElement? beneficiaires, string typeLiasse)
    {
        var morale = Morale(formality);
        var (mode, saisie) = (Texte(morale, "mode38F"), Texte(morale, "modeSaisieBeneficiairesEffectifs"));
        var effet = DateTime.TryParseExact(Texte(morale, "dateEffet38F"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
        if (mode is null && saisie is null && effet is null && beneficiaires is null) return null;
        // Un bénéficiaire sans personne décrite est ignoré (la V2 le note dans INPI_LOGS).
        var decrits = beneficiaires?.Elements("BeneficiairesEffectifs").Where(b => Champ(Champ(b, "beneficiaire"), "descriptionPersonne") is not null) ?? [];
        return Ecrire(new XElement("DMAT_COMPLEMENTAIRE_FORM", new XElement("version", "V2014.01"), Vers("liasseCerfa", typeLiasse),
            new XElement("declarationBeneficiaireEffectif", new XElement("codeTypeLiasse", "BE_INPI"), decrits.Select(Beneficiaire),
                Vers("Mode38F", mode), Vers("ModeSaisieBeneficiairesEffectifs", saisie), Vers("DateEffet38F", effet))));
    }

    private static XElement Beneficiaire(XElement b)
    {
        var personne = Champ(Champ(b, "beneficiaire"), "descriptionPersonne")!;
        var adresse = Champ(Champ(b, "beneficiaire"), "adresseDomicile");
        var aEffet = DateTime.TryParse(Texte(personne, "dateEffetRoleDeclarant"), CultureInfo.GetCultureInfo("fr-FR"), out var effet);
        string? Naissance() => Texte(personne, "dateDeNaissance") is { } n
            ? DateTime.Parse(n, CultureInfo.GetCultureInfo("fr-FR")).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
        IEnumerable<XElement?> Prenoms(string champ, string nom) => Champ(personne, champ)?.Elements("string").Select(p => Vers(nom, p.Value)) ?? [];
        return new XElement("beneficiaireEffectif",
            new XElement("identificationBeneficiaire", Vers("titreOuSexe", Texte(personne, "genre")), Vers("nomDeNaissance", Texte(personne, "nom")),
                Prenoms("prenoms", "prenom"), Vers("nomUsage", Texte(personne, "nomUsage")),
                new XElement("naissance", Vers("dateNaissance", Naissance()), Vers("communeNaissance", Texte(personne, "lieuDeNaissance")),
                    Vers("codeGeographique", Texte(personne, "codeInseeGeographique")), Vers("pays", Texte(personne, "paysNaissance"))),
                adresse is null ? null : new XElement("domicile", Vers("numeroDeVoie", Texte(adresse, "numVoie")), Vers("codeDeVoie", Texte(adresse, "typeVoie")),
                    Vers("libelleDeVoie", Texte(adresse, "voie")), Vers("codePostal", Texte(adresse, "codePostal")), Vers("commune", Texte(adresse, "commune")),
                    Vers("codeGeographique", Texte(adresse, "codeInseeCommune"))),
                Vers("nationalite", Texte(personne, "codeNationalite")), Vers("ancienNomDeNaissance", Texte(personne, "ancienNom")),
                Prenoms("anciensPrenoms", "ancienPrenom")),
            // La V2 écrit la date même absente : le 1er janvier de l'an 1, avec « IsDateEffetSpecified » à faux.
            new XElement("dateEffet", (aEffet ? effet : DateTime.MinValue).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            Champ(b, "modalite") is { } modalite ? Controle(modalite) : null,
            Vers("StatutPourLaFormalite", Texte(b, "statutPourLaFormalite")), Vers("Is38FIdentite", Texte(b, "is38FIdentite")),
            Vers("Is38FAddress", Texte(b, "is38FAddress")), Vers("Is38FModalitesControle", Texte(b, "is38FModalitesControle")),
            Vers("IsModificationNom", Texte(b, "isModificationNom")), Vers("IsModificationPrenom", Texte(b, "isModificationPrenom")),
            Vers("IsModificationAutre", Texte(b, "isModificationAutre")), new XElement("IsDateEffetSpecified", aEffet));
    }

    private static XElement Controle(XElement m)
    {
        var modes = Champ(m, "modalitesDeControle")?.Elements("string").Select(e => e.Value).ToHashSet() ?? [];
        bool Vrai(string champ) => Texte(m, champ) == "true";
        // _GetPourcentage : un pourcentage nul (0, 0.0, 00,0…) ne compte pas.
        string? Part(string? champ) => champ is not null && Texte(m, champ) is { } v && !string.IsNullOrWhiteSpace(v) && v.Replace("0", "") is not ("" or "." or ",") ? v : null;
        XElement? Lien(string type, string? pleine, string? nue, string? usufruit, string? globale)
            => Part(pleine) is null && Part(nue) is null && Part(usufruit) is null && Part(globale) is null ? null
                : new XElement("detailDetention", new XElement("typeLien", type), new XElement("detailPourcentage",
                    Vers("pourcentagePleinePropriete", Part(pleine)), Vers("pourcentageNuePropriete", Part(nue)), Vers("pourcentageUsufruit", Part(usufruit)),
                    Vers("pourcentageGlobalLien", Part(globale))));
        XElement? Detail(string type, string total, bool totalSuffit, params XElement?[] liens)
            => liens.All(l => l is null) && !(totalSuffit && Part(total) is not null) ? null
                : new XElement("detailControle", new XElement("typeControle", type), Vers("pourcentageTotal", Part(total)), liens);

        if (modes.Contains("0") || Vrai("beneficiaireRepresentantLegal") || Vrai("representantLegalPlacementSansGestionDelegue"))
            return new XElement("controle", new XElement("representant", new XElement("representantLegal")));
        if (Vrai("gestionDelegueeSocieteGestion"))
        {
            if (Champ(m, "societeGestion") is not { } s) return new XElement("controle");
            var a = Champ(s, "adresse");
            return new XElement("controle", new XElement("representant", new XElement("dirigeantSocieteGestion", Vers("denomination", Texte(s, "denomination")),
                Vers("siren", Texte(s, "siren")), Vers("codeGreffeImmatriculation", Texte(s, "numGreffe")),
                a is null ? null : new XElement("adresseSiegeSocial", Vers("numeroDeVoie", Texte(a, "numVoie")), Vers("indiceDeRepetition", Texte(a, "indiceRepetition")),
                    Vers("codeDeVoie", Texte(a, "voieCodifiee")), Vers("typeDeVoie", Texte(a, "typeVoie")), Vers("libelleDeVoie", Texte(a, "voie")),
                    Vers("complementDeLocalisation", Texte(a, "complementLocalisation")), Vers("distribution", Texte(a, "distributionSpeciale")),
                    Vers("codePostal", Texte(a, "codePostal")), Vers("localite", Texte(a, "commune")), Vers("commune", Texte(a, "commune")),
                    Vers("codeGeographique", Texte(a, "codeInseeCommune")), Vers("pays", Texte(a, "codePays"))))));
        }
        return new XElement("controle",
            Detail(modes.Contains("3") ? "TIT_CAPITAL" : "DET_CAPITAL", "detentionPartTotale", true,
                Lien("DIRECT", "partsDirectesPleinePropriete", "partsDirectesNuePropriete", null, null),
                Lien("IND_INDIV", "partsIndirectesIndivisionPleinePropriete", "partsIndirectesIndivisionNuePropriete", null, "partsIndirectesIndivision"),
                Lien("IND_PM", "partsIndirectesPmoralesPleinePropriete", "partsIndirectesPmoralesNuePropriete", null, "partsIndirectesPersonnesMorales")),
            Detail("DET_VOTE", "detentionVoteTotal", true,
                Lien("DIRECT", "voteDirectePleinePropriete", "voteDirecteNuePropriete", "voteDirecteUsufruit", null),
                Lien("IND_INDIV", "voteIndirecteIndivisionPleinePropriete", "voteIndirecteIndivisionNuePropriete", "voteIndirecteIndivisionUsufruit", "voteIndirecteIndivision"),
                Lien("IND_PM", "voteIndirectePmoralesPleinePropriete", "voteIndirectePmoralesNuePropriete", "voteIndirectePmoralesUsufruit", "voteIndirectePersonnesMorales")),
            Detail("VOC_TITULAIRE", "detentionPartTotale", false,
                Lien("DIRECT", "vocationTitulaireDirectePleinePropriete", "vocationTitulaireDirecteNuePropriete", null, null),
                Lien("IND_INDIV", "vocationTitulaireIndirectePleinePropriete", "vocationTitulaireIndirecteNuePropriete", null, "vocationTitulaireIndirecteIndivision"),
                Lien("IND_PM", "vocationTitulaireIndirectePmoralesPleinePropriete", "vocationTitulaireIndirectePmoralesNuePropriete", null, "vocationTitulaireIndirectePersonnesMorales")),
            Vrai("detentionPouvoirDecisionAG") ? Simple("DETERM_DECISIONS") : null,
            modes.Contains("5") || Vrai("detentionPouvoirNommageMembresConseilAdmin") ? Simple("POUV_NOM") : null,
            modes.Contains("6") || Vrai("detentionAutresMoyensControle") ? Simple("POUV_CTRL") : null);
    }

    private static XElement Simple(string type) => new("detailControle", new XElement("typeControle", type));

    // AmiSerialisation.SerializeObjetToString(objet, false, true, true) : indenté, déclaration utf-8, fins de ligne Windows.
    private static string Ecrire(XElement racine)
    {
        using var flux = new MemoryStream();
        using (var xml = XmlWriter.Create(flux, new XmlWriterSettings { Indent = true, NewLineChars = "\r\n", Encoding = new UTF8Encoding(false) }))
            racine.Save(xml);
        return Encoding.UTF8.GetString(flux.ToArray());
    }
}
