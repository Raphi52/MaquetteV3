using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

internal sealed partial class EcrivainImmatriculation
{
    /// <summary>
    /// LE FONDS REPRIS d'une immatriculation : acheté, reçu en apport, pris en location-gérance ou reçu par donation. Lot 11 du plan-30d57fd7, 30/12/2026.
    ///
    /// SOURCE (ancien RIG) : les processus B1_A, B1_L, B1_TA, B1_TL (une société) et A1_A, A1_L (un commerçant) : la saisie d'une création (ou d'un transfert), plus l'origine du fonds, la mutation ou la
    /// location-gérance de l'établissement principal et l'ancien exploitant. Ce que leurs 50 validations ont écrit dans RIG_DEV depuis 2025 :
    ///   - L'ETABLISSEMENT : son origine (A, ADJ, AFAV, AP, APFAV, LG, D) et son mode (« LG » pour une location-gérance, 19 fois sur 21 ; « D » sinon) ;
    ///   - LE FONDS (rcs.OrigineFonds) : une Mutation (l'acte, le prix, l'enregistrement, le journal, les oppositions) ou une LocationGerance (son début, sa fin, sa reconduction) ; rien pour une donation ;
    ///   - L'ANCIEN EXPLOITANT, deux fois : PE sur l'établissement, puis PPRO (l'ancien propriétaire) sur la mutation ou LF (le loueur) sur la location-gérance ; une donation n'a que le PE ;
    ///   - L'EVENEMENT, son texte et l'annonce : <see cref="EvenementFonds"/> ; l'article 21-55 suit l'immatriculation (49 sur 49), pas un transfert ;
    ///   - L'ANNONCE d'un achat paraît même quand l'associé unique dirigeant dispense la société (5 sur 5) ; celle d'une location-gérance, non.
    /// </summary>
    internal const string EtapeFonds = "Fonds repris", EtapePrecedent = "Précédent exploitant";
    internal const string ChampOrigineFonds = "Origine du fonds", ChampNatureActe = "Nature de l'acte", ChampDateActe = "Date de l'acte", ChampTexteActe = "Précision sur l'acte", ChampJouissance = "Entrée en jouissance",
                         ChampPrix = "Prix", ChampBureau = "Enregistré à", ChampEnregistreLe = "Enregistré le", ChampDossierSie = "Dossier d'enregistrement", ChampReferenceSie = "Référence d'enregistrement",
                         ChampOppositions = "Oppositions", ChampJal = "Journal d'annonces légales", ChampParution = "Date de parution", ChampPremierAvis = "Premier avis publié au BODACC le",
                         ChampDebutLocation = "Début de la location-gérance", ChampFinLocation = "Fin de la location-gérance", ChampReconduction = "Tacite reconduction", ChampTexteAnnonce = "Texte de l'annonce";
    internal const string ChampCivilitePrecedent = "Civilité", ChampDenominationPrecedent = "Dénomination", ChampPatronymePrecedent = "Nom de naissance", ChampPrenomsPrecedent = "Prénoms", ChampUsagePrecedent = "Nom d'usage",
                         ChampSirenPrecedent = "SIREN", ChampGreffePrecedent = "Code du greffe", ChampGestionPrecedent = "Numéro de gestion", ChampNonInscrit = "Non inscrit au registre",
                         ChampFormePrecedent = "Forme juridique", ChampSituationPrecedent = "Situation déclarée";

    /// <summary>Ce que les deux étapes portent, au mot près du descripteur (Pont/EcransGeneres/Formalites.cs).</summary>
    internal static string[] SaisiesFonds =>
    [
        .. new[] { ChampOrigineFonds, ChampNatureActe, ChampDateActe, ChampTexteActe, ChampJouissance, ChampPrix, ChampBureau, ChampEnregistreLe, ChampDossierSie, ChampReferenceSie, ChampOppositions, ChampJal, ChampParution,
                   ChampPremierAvis, ChampDebutLocation, ChampFinLocation, ChampReconduction, ChampTexteAnnonce }.Select(c => GesteEcran.Cle(EtapeFonds, c)),
        .. new[] { ChampCivilitePrecedent, ChampDenominationPrecedent, ChampPatronymePrecedent, ChampPrenomsPrecedent, ChampUsagePrecedent, ChampSirenPrecedent, ChampGreffePrecedent, ChampGestionPrecedent, ChampNonInscrit,
                   ChampFormePrecedent, ChampSituationPrecedent, ChampNaissance, ChampLieu, ChampDepartement, ChampPays, ChampNationalite, ChampNumeroVoie, ChampTypeVoie, ChampVoie, ChampComplement, ChampCodePostal, ChampCommune }.Select(c => GesteEcran.Cle(EtapePrecedent, c)),
    ];

    /// <summary>Les origines d'un fonds repris (ORIGINE_FONDS de RIG v2) : leur code, et la phrase de l'annonce.</summary>
    private static readonly Dictionary<string, (string Code, NatureFonds Nature, string Phrase)> OriginesFonds = new()
    {
        ["Achat"] = ("A", NatureFonds.Achat, "Etablissement principal acquis par achat au prix stipulé de"), ["Achat d'un fonds artisanal"] = ("AFAV", NatureFonds.Achat, "Etablissement principal acquis par achat au prix stipulé de"),
        ["Adjudication"] = ("ADJ", NatureFonds.Achat, "Etablissement principal acquis par achat au prix stipulé de"), ["Apport"] = ("AP", NatureFonds.Apport, "Etablissement principal acquis par apport au montant évalué à"),
        ["Apport d'un fonds artisanal"] = ("APFAV", NatureFonds.Apport, "Fonds artisanal acquis par apport au montant évalué à"), ["Location-gérance"] = ("LG", NatureFonds.Location, "Fonds reçu en location gérance."),
        ["Donation"] = ("D", NatureFonds.Donation, "Fonds reçu par donation."),
    };

    /// <summary>Les origines qu'une modification admet (lot 14 du plan-30d57fd7, 30/12/2026) : celles d'une immatriculation, et celles que RIG v2 a écrites aux 569 MB1 qui touchent un fonds depuis 2025. Celles qui ne sont
    /// pas soumises à la loi de 1909 n'ont ni prix ni annonce de vente (ORIGINE_FONDS, mutation non obligatoire) : le précédent exploitant seul.</summary>
    private static readonly Dictionary<string, (string Code, NatureFonds Nature, string Phrase)> OriginesModification = new(OriginesFonds)
    {
        ["Achat en liquidation judiciaire"] = ("ALJ", NatureFonds.Achat, "Achat"), ["Achat dans un plan de cession"] = ("ARJ", NatureFonds.Achat, "Création"), ["Apport partiel d'actif"] = ("APAF", NatureFonds.Apport, "Apport partiel d'actif"),
        ["Apport par fusion"] = ("APF", NatureFonds.Apport, "Apport fusion"), ["Acquisition par fusion"] = ("AQF", NatureFonds.Apport, "Acquisition par fusion"), ["Transmission universelle du patrimoine"] = ("TUP", NatureFonds.Apport, "Transmission universelle du patrimoine"),
        ["Gérance-mandat"] = ("GM", NatureFonds.Location, "Fonds reçu en gérance mandat"), ["Achat d'un fonds artisanal, sans annonce"] = ("AFA", NatureFonds.Donation, "Achat d'un fonds artisanal (non soumis à la loi de 1909 sur les ventes et cessions)"),
        ["Achat d'une clientèle civile"] = ("ACL", NatureFonds.Donation, "Achat d'une clientèle civile (non soumis à la loi de 1909 sur les ventes et cessions)"),
        ["Apport d'un fonds artisanal, sans annonce"] = ("APFA", NatureFonds.Donation, "Apport d'un fonds artisanal (non soumis à la loi de 1909 sur les ventes et cessions)"), ["Concession"] = ("CN", NatureFonds.Donation, "Concession"),
    };

    /// <summary>La phrase de l'annonce pour une origine (son code) ; vide si elle n'en a pas.</summary>
    internal static string PhraseOrigine(string code) => OriginesModification.Values.FirstOrDefault(o => o.Code == code).Phrase ?? (code == "C" ? "Création" : "");

    internal enum NatureFonds { Achat, Apport, Location, Donation }

    /// <summary>L'ancien exploitant du fonds.</summary>
    internal sealed record Precedent(string Civilite, string? Denomination, string? Patronyme, string? Prenoms, string? Usage, string? Siren, string? Greffe, string? Gestion, bool NonInscrit, bool AvecAdresse)
    {
        internal string? Forme { get; init; }
        internal bool Nouveau { get; init; }
        internal DateTime? Naissance { get; init; }
    }

    internal sealed record FondsRepris(string Origine, NatureFonds Nature, string Phrase, (string Code, string Phrase)? Acte, DateTime? DateActe, string? TexteActe, DateTime? Jouissance, decimal? Prix, string? Bureau, DateTime? EnregistreLe,
                                      string? Dossier, string? Reference, string? Oppositions, (string Code, string Nom)? Journal, DateTime? Parution, DateTime? PremierAvis, DateTime? DebutLocation, DateTime? FinLocation, bool Reconduction, string? Texte,
                                      Precedent Ancien)
    {
        internal bool Mutation => Nature is NatureFonds.Achat or NatureFonds.Apport;
        internal bool Location => Nature == NatureFonds.Location;
    }

    /// <summary>La nature du fonds, dite par le code de la demande ou, pour une formalité neuve, par l'origine choisie ; null : une création.</summary>
    private static NatureFonds? NatureChoisie(GesteEnCours geste) => OriginesFonds.TryGetValue(Saisi(geste, EtapeFonds, ChampOrigineFonds), out var o) ? o.Nature : null;

    /// <summary>L'événement d'une immatriculation avec un fonds repris, et son texte (CODE_EVENEMENT_RCS : CACHB, CAPPB, CLGEB, ITRAB, ITRLB ; IACH, IRACH, ILGE), à l'orthographe de RIG v2.</summary>
    private static (string Code, string Texte) EvenementFonds(NatureFonds nature, bool transfert, bool physique, bool reprise = false) => (physique, transfert) switch
    {
        (true, _) when nature is NatureFonds.Achat or NatureFonds.Apport => reprise ? ("IRACH", "Reprise de l'activité non salariée") : ("IACH", "Immatriculation d'une personne physique (achat - mutations diverses)"),
        (true, _) => ("ILGE", "Immatriculation d'une personne physique (location gérance - divers)"),
        (_, true) => (nature == NatureFonds.Location ? "ITRLB" : "ITRAB", "Immatriculation principale d'une société commerciale suite à transfert"),
        _ => nature switch
        {
            NatureFonds.Location => ("CLGEB", "Constitution d'1 sté commerciale avec début activité au siège (l.G.)"),
            NatureFonds.Apport => ("CAPPB", "Constitution dune société commerciale par suite d'apport"),
            _ => ("CACHB", "Constitution d'une société commerciale suite à achat"),
        },
    };

    /// <summary>LIT les deux étapes ; null sans origine choisie (une création), ou sur un refus posé dans <paramref name="erreurs"/>. <paramref name="avertissements"/> : une modification, qui admet plus d'origines et
    /// s'inscrit même quand le prix, les oppositions ou le vendeur manquent (7030246, 7031217) -- l'agent en est averti.</summary>
    internal static async Task<FondsRepris?> LireFondsAsync(GesteEnCours geste, bool transfert, List<ChampEnErreur> erreurs, CancellationToken ct, List<string>? avertissements = null, bool locataire = false)
    {
        var origines = avertissements is null ? OriginesFonds : OriginesModification;
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
        var choix = S(EtapeFonds, ChampOrigineFonds);
        if (choix is "" or "Création")
        {
            // Un fonds mis en location-gérance n'a pas d'origine à dire : la personne saisie est celui qui le prend.
            if (SaisiesFonds.FirstOrDefault(c => !(locataire && c.StartsWith(EtapePrecedent + " › ", StringComparison.Ordinal)) && c != GesteEcran.Cle(EtapeFonds, ChampOrigineFonds) && geste.Demande.Valeurs.GetValueOrDefault(c) is { } v && v.Trim() is not ("" or "false")) is { } sansOrigine && sansOrigine.Split(" › ", 2) is [var e, var l])
                Rouge(e, l, $"Choisissez « {EtapeFonds} › {ChampOrigineFonds} » : pour une création, ce champ reste vide.");
            return null;
        }
        if (!origines.TryGetValue(choix, out var origine)) { Rouge(EtapeFonds, ChampOrigineFonds, $"« {choix} » : choisissez Création, {string.Join(", ", origines.Keys)}."); return null; }
        void Manque(string etape, string champ, string message) { if (avertissements is null) Rouge(etape, champ, message); else avertissements.Add($"« {etape} › {champ} » est vide."); }
        DateTime? Jour(string champ, bool futur = true)
        {
            var texte = S(EtapeFonds, champ);
            if (texte.Length == 0) return null;
            if (Date(texte) is not { } d) { Rouge(EtapeFonds, champ, $"« {EtapeFonds} › {champ} » : date illisible ({texte})."); return null; }
            if (!futur && d.Date > geste.Maintenant.Date) Rouge(EtapeFonds, champ, $"« {champ} » doit être antérieure ou égale à la date du jour.");
            return d.Date;
        }
        var (mutation, location) = (origine.Nature is NatureFonds.Achat or NatureFonds.Apport, origine.Nature == NatureFonds.Location);
        // Ce qui ne va pas avec l'origine choisie ne s'enregistrerait pas.
        foreach (var champ in new[] { ChampNatureActe, ChampDateActe, ChampTexteActe, ChampJouissance, ChampPrix, ChampBureau, ChampEnregistreLe, ChampDossierSie, ChampReferenceSie, ChampOppositions, ChampPremierAvis })
            if (!mutation && S(EtapeFonds, champ).Length > 0) Rouge(EtapeFonds, champ, $"« {champ} » décrit la vente ou l'apport du fonds : videz-le pour une {choix.ToLowerInvariant()}.");
        foreach (var champ in new[] { ChampDebutLocation, ChampFinLocation, ChampReconduction })
            if (!location && S(EtapeFonds, champ) is not ("" or "false")) Rouge(EtapeFonds, champ, $"« {champ} » décrit une location-gérance : videz-le.");
        (string Code, string Phrase)? acte = null;
        if (S(EtapeFonds, ChampNatureActe) is { Length: > 0 } n)
        {
            if (EcrivainModificationRcs.AvisPrealable.Actes.TryGetValue(n, out var lu)) acte = lu;
            else Rouge(EtapeFonds, ChampNatureActe, $"« {n} » : choisissez {string.Join(", ", EcrivainModificationRcs.AvisPrealable.Actes.Keys)}.");
        }
        decimal? prix = null;
        if (S(EtapeFonds, ChampPrix) is { Length: > 0 } montant)
        {
            if (decimal.TryParse(montant.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var m)) prix = m;
            else Rouge(EtapeFonds, ChampPrix, $"« {montant} » n'est pas un montant.");
        }
        else if (mutation && !transfert) Manque(EtapeFonds, ChampPrix, Obligatoire($"{EtapeFonds} › {ChampPrix}"));
        (string Code, string Nom)? journal = null;
        if (S(EtapeFonds, ChampJal) is { Length: > 0 } j && (journal = await EcrivainModificationRcs.AvisPrealable.JournalLuAsync(geste, j, ct)) is null)
            Rouge(EtapeFonds, ChampJal, $"« {j} » n'est pas un journal du greffe (JOURNAL_ANNONCES) : son code (AG) ou son nom.");
        var premierAvis = Jour(ChampPremierAvis, futur: false);
        if (transfert && mutation && premierAvis is null) Rouge(EtapeFonds, ChampPremierAvis, "L'annonce d'un transfert avec achat du fonds cite la date du premier avis publié au BODACC.");
        if (S(EtapeFonds, ChampOppositions).Length == 0 && mutation && !transfert)
            Manque(EtapeFonds, ChampOppositions, origine.Nature == NatureFonds.Apport ? "Le greffe où déclarer les créances est publié : saisissez-le." : "Le lieu des oppositions est publié : saisissez-le.");

        if (await LirePrecedentAsync(geste, erreurs, ct, avertissements) is not { } ancien) return null;
        return new FondsRepris(origine.Code, origine.Nature, origine.Phrase, acte, Jour(ChampDateActe, futur: false), NulSiVide(S(EtapeFonds, ChampTexteActe)), Jour(ChampJouissance), prix, NulSiVide(S(EtapeFonds, ChampBureau)),
            Jour(ChampEnregistreLe), NulSiVide(S(EtapeFonds, ChampDossierSie)), NulSiVide(S(EtapeFonds, ChampReferenceSie)), NulSiVide(S(EtapeFonds, ChampOppositions)), journal, Jour(ChampParution), premierAvis, Jour(ChampDebutLocation),
            Jour(ChampFinLocation), Coche(S(EtapeFonds, ChampReconduction)), NulSiVide(S(EtapeFonds, ChampTexteAnnonce)), ancien);
    }

    /// <summary>LIT la personne de l'étape « Précédent exploitant » : celui qui cède le fonds, ou le locataire d'un fonds mis en location-gérance.</summary>
    internal static async Task<Precedent> LirePrecedentAsync(GesteEnCours geste, List<ChampEnErreur> erreurs, CancellationToken ct, List<string>? avertissements)
    {
        void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
        void Manque(string etape, string champ, string message) { if (avertissements is null) Rouge(etape, champ, message); else avertissements.Add($"« {etape} › {champ} » est vide."); }
        // L'ancien exploitant : une société, une personne, ou des personnes sans civilité (une indivision : « ND » de RIG v2, sa désignation en dénomination).
        string P(string champ) => Saisi(geste, EtapePrecedent, champ);
        var civilite = P(ChampCivilitePrecedent) switch { "Société" => "PM", "Monsieur" => "MR", "Madame" => "MME", "Autre" => "ND", "" => "", _ => "?" };
        if (civilite.Length == 0) Manque(EtapePrecedent, ChampCivilitePrecedent, Obligatoire($"{EtapePrecedent} › {ChampCivilitePrecedent}"));
        else if (civilite == "?") Rouge(EtapePrecedent, ChampCivilitePrecedent, "Choisissez Société, Monsieur, Madame ou Autre.");
        else foreach (var champ in civilite is "PM" ? new[] { ChampDenominationPrecedent } : civilite == "ND" ? [] : [ChampPatronymePrecedent])
            if (P(champ).Length == 0) Rouge(EtapePrecedent, champ, Obligatoire($"{EtapePrecedent} › {champ}"));
        if (civilite == "ND" && P(ChampDenominationPrecedent).Length == 0 && P(ChampPatronymePrecedent).Length == 0) Rouge(EtapePrecedent, ChampDenominationPrecedent, "Nommez le précédent exploitant.");
        var siren = P(ChampSirenPrecedent).Replace(" ", "", StringComparison.Ordinal);
        if (siren.Length > 0 && !PersonnesRcs.SirenValide(siren)) Rouge(EtapePrecedent, ChampSirenPrecedent, $"« {siren} » n'est pas un numéro SIREN.");
        if (P(ChampGreffePrecedent) is { Length: > 0 } greffe)
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM ref.Greffe WHERE Code = @c", ct, new Microsoft.Data.SqlClient.SqlParameter("@c", greffe)))
                if (!await r.ReadAsync(ct) || r.GetInt32(0) == 0) Rouge(EtapePrecedent, ChampGreffePrecedent, $"« {greffe} » n'est pas le code d'un greffe (3801 : Grenoble).");
        if (await PersonnesRcs.TypeVoieInconnuAsync(geste, P(ChampTypeVoie), ct) is { } typeInconnu) Rouge(EtapePrecedent, ChampTypeVoie, typeInconnu);
        if (await PersonnesRcs.PaysInconnuAsync(geste, P(ChampPays).ToUpperInvariant(), ct) is { } paysInconnu) Rouge(EtapePrecedent, ChampPays, paysInconnu);
        if (await PersonnesRcs.NationaliteInconnueAsync(geste, P(ChampNationalite).ToUpperInvariant(), ct) is { } natInconnue) Rouge(EtapePrecedent, ChampNationalite, natInconnue);
        if (P(ChampFormePrecedent).ToUpperInvariant() is { Length: > 0 } forme)
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM ref.FormeJuridique WHERE Code = @f", ct, new Microsoft.Data.SqlClient.SqlParameter("@f", forme)))
                if (!await r.ReadAsync(ct) || r.GetInt32(0) == 0) Rouge(EtapePrecedent, ChampFormePrecedent, $"« {forme} » n'est pas le code d'une forme juridique (RL : SARL ; AS : SAS).");
        var naissance = Date(P(ChampNaissance));
        if (P(ChampNaissance).Length > 0 && naissance is null) Rouge(EtapePrecedent, ChampNaissance, "Donnez une date de naissance au format jj/mm/aaaa.");
        return new Precedent(civilite, NulSiVide(P(ChampDenominationPrecedent)), NulSiVide(P(ChampPatronymePrecedent)), NulSiVide(P(ChampPrenomsPrecedent)), NulSiVide(P(ChampUsagePrecedent)), NulSiVide(siren),
            NulSiVide(P(ChampGreffePrecedent)), NulSiVide(P(ChampGestionPrecedent).Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant()), Coche(P(ChampNonInscrit)), P(ChampVoie).Length + P(ChampCommune).Length > 0)
        {
            Forme = NulSiVide(P(ChampFormePrecedent).ToUpperInvariant()), Nouveau = P(ChampSituationPrecedent) == "Nouveau", Naissance = naissance,
        };
    }

    /// <summary>ECRIT le fonds de l'établissement et son ancien exploitant ; rend l'adresse de celui-ci. <paramref name="idBranche"/> : le fonds n'est que celui d'une branche de l'établissement ; un vendeur que l'agent n'a pas
    /// nommé (une modification) n'est pas inventé.</summary>
    internal static async Task<int?> EcrireFondsAsync(GesteEnCours geste, FondsRepris f, int idDossier, int idEtablissement, CancellationToken ct, int? idBranche = null)
    {
        // Une seule ligne, « PE », sur l'établissement : RIG v2 n'en écrit pas d'autre pour le vendeur ou le loueur, et ne le lie pas au fonds (toutes les demandes de RIG_DEV depuis 2025).
        var adresse = await EcrirePrecedentAsync(geste, f.Ancien, idDossier, idEtablissement, ct, idBranche);
        if (!f.Mutation && !f.Location) return adresse;
        var valeurs = new Dictionary<string, object?>
        {
            ["IdEtablissement"] = idEtablissement, ["JournalAnnonces"] = f.Journal?.Code, ["DateAnnonce"] = f.Parution,
        };
        var propres = f.Location
            ? new Dictionary<string, object?> { ["Nature"] = "LocationGerance", ["DateEffet"] = f.DebutLocation, ["DateExpiration"] = f.FinLocation, ["EstTaciteReconduction"] = f.Reconduction, ["EstDispenseConditions"] = false }
            : new Dictionary<string, object?>
            {
                ["Nature"] = "Mutation", ["DateActe"] = f.DateActe, ["TexteActe"] = f.TexteActe, ["NatureActe"] = f.Acte?.Code, ["DateJouissance"] = f.Jouissance, ["Montant"] = f.Prix, ["EstPrixEvalue"] = false, ["Monnaie"] = "EUR",
                ["ElectionDomicile"] = f.Nature == NatureFonds.Apport ? null : f.Oppositions, ["GreffeCreances"] = f.Origine == "AP" ? await BodaccV2.CodeGreffeAsync(geste, ct) : null, ["DateEnregistrement"] = f.EnregistreLe,
                ["Perception"] = f.Bureau, ["Volume"] = f.Dossier, ["Reference"] = f.Reference, ["ABodaccPrealable"] = f.PremierAvis is not null,
            };
        foreach (var (colonne, valeur) in propres) valeurs[colonne] = valeur;
        if (idBranche is not null) valeurs["IdActivite"] = idBranche;
        await geste.InsererAsync("rcs.OrigineFonds", "Id", valeurs, ct);
        return adresse;
    }

    /// <summary>ECRIT la personne de « Précédent exploitant » dans l'entourage de l'établissement, sous son rôle (« PE », ou « LG » pour un locataire-gérant) ; rend son adresse.</summary>
    internal static async Task<int?> EcrirePrecedentAsync(GesteEnCours geste, Precedent a, int idDossier, int idEtablissement, CancellationToken ct, int? idBranche = null, string role = "PE", int ordre = 1)
    {
        string P(string champ) => Saisi(geste, EtapePrecedent, champ);
        int? adresse = !a.AvecAdresse ? null : await AdresseAsync(geste, P(ChampNumeroVoie), P(ChampTypeVoie), P(ChampVoie), P(ChampComplement), P(ChampCodePostal), P(ChampCommune), ct);
        if (a.Civilite.Length > 0)
        {
            var personne = a.Civilite == "PM" || a.Patronyme is null
                ? await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Morale, new Dictionary<string, object?> { ["Civilite"] = a.Civilite, ["Denomination"] = a.Denomination, ["SirenDeclare"] = a.Siren, ["FormeJuridique"] = a.Forme }, ct, entreprise: false)
                : await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Physique, new Dictionary<string, object?>
                {
                    ["Civilite"] = a.Civilite, ["Patronyme"] = a.Patronyme, ["Prenoms"] = a.Prenoms, ["NomUsage"] = a.Usage, ["Denomination"] = a.Denomination, ["SirenDeclare"] = a.Siren,
                    ["DateNaissance"] = a.Naissance, ["LieuNaissance"] = NulSiVide(P(ChampLieu)), ["DepartementNaissance"] = NulSiVide(P(ChampDepartement)),
                    ["PaysNaissance"] = NulSiVide(P(ChampPays).ToUpperInvariant()), ["Nationalite"] = NulSiVide(P(ChampNationalite).ToUpperInvariant()),
                }, ct, entreprise: false);
            await geste.InsererAsync("rcs.Entourage", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["IdEtablissement"] = idEtablissement, ["IdActivite"] = idBranche, ["IdIdentite"] = personne, ["IdAdresse"] = adresse, ["Role"] = role, ["Ordre"] = ordre, ["CodeGreffe"] = a.Greffe, ["NumeroGestion"] = a.Gestion,
                ["EstNonInscrit"] = a.NonInscrit, ["EstSupprime"] = false, ["ModificationCfe"] = a.Nouveau ? "N" : null,
            }, ct);
        }
        return adresse;
    }

    /// <summary>
    /// LE KBIS DE L'ANCIEN EXPLOITANT (ULT_TTKBPPRO.cs, FDDA 10079) : vendeur ou loueur inscrit à ce greffe sous un numéro de gestion connu, un exemplaire de son Kbis part au greffe (rang 99, règle INTERN1),
    /// différé comme celui de la demande. Les 16 A1_A, B1_A, B1_L et B1_TA de RIG_DEV qui en portent un depuis 2025 : bac SECURISE, 16 fois sur 16. Rien pour une donation (ni mutation, ni location-gérance).
    /// Rend son libellé au message ; null s'il n'y en a pas.
    /// </summary>
    internal static async Task<string?> KbisAncienExploitantAsync(GesteEnCours geste, FondsRepris? f, int idDemande, string? greffe, CancellationToken ct)
    {
        if (f is null || !(f.Mutation || f.Location) || f.Ancien.Gestion is not { } gestion || f.Ancien.Greffe is not { } sien || sien != greffe) return null;
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM rcs.Dossier WHERE NumeroGestion = @g", ct, new Microsoft.Data.SqlClient.SqlParameter("@g", gestion)))
            if (!await r.ReadAsync(ct) || r.GetInt32(0) == 0) return null;
        await LignesEditionV2.AjouterAsync(geste, idDemande, "KBISEDIT_1_PDF", 99, null, "sceau-et-signature", ct, bac: "SECURISE", rectoVerso: true, differe: true, regleDestinataire: "INTERN1",
            parametre: $"numGestion={gestion}");
        return $"extrait Kbis de l'ancien exploitant ({FormeLigne.NumeroGestion(gestion)})";
    }

    /// <summary>Ce que l'annonce publie du fonds, et son texte : la vente et les deux adresses, la phrase d'une location-gérance ou d'une donation, le premier avis d'un transfert.</summary>
    private static async Task<(BodaccV2.FondsPublie Fonds, string Texte)> AnnonceFondsAsync(GesteEnCours geste, FondsRepris f, bool transfert, int adresseEtablissement, int? adresseAncien, int? adresseNouveau, CancellationToken ct)
    {
        string texte;
        if (transfert) texte = $"{(f.Location ? f.Phrase : $"Fonds acquis par {(f.Nature == NatureFonds.Apport ? "apport" : "achat")}.")}{(f.PremierAvis is { } avis ? $" Date du premier avis publié au Bodacc : {avis:dd/MM/yyyy}." : "")} {DescriptifTransfert}";
        else if (!f.Mutation) texte = f.Phrase;
        else
        {
            var enregistre = f.EnregistreLe is { } e ? $" enregistré au Service de l'Enregistrement de {f.Bureau} le {e:dd/MM/yyyy}, Dossier {f.Dossier}" : "";
            var acte = f.Acte is { } a && f.DateActe is { } d ? $"{a.Phrase} en date du {d:dd/MM/yyyy}{enregistre}{(f.Reference is { } r ? $". Référence : {r}" : "")}. " : "";
            // Sans adresse, RIG v2 ecrit la phrase quand meme : « Adresse de l'ancien propriétaire : . » (66 annonces, aucune sans la phrase).
            texte = acte + $"Adresse de l'ancien propriétaire : {(adresseAncien is { } ancienne ? await AdresseSurUneLigneAsync(geste, ancienne, ct) : "")}. "
                    + (adresseNouveau is { } nouvelle ? $"Adresse du nouveau propriétaire : {await AdresseSurUneLigneAsync(geste, nouvelle, ct)}. " : "")
                    + (f.Nature == NatureFonds.Apport ? "Les déclarations de créance seront reçues" : "Les oppositions seront reçues") + " dans les dix jours suivant la publication prévue à l’article L.141-12 du code de commerce.";
        }
        texte = f.Texte ?? texte;
        geste.Proposer(EtapeFonds, ChampTexteAnnonce, texte);
        var p = f.Ancien;
        var ancien = new BodaccV2.PrecedentProprietaire(p.Civilite == "PM" || p.Patronyme is null, p.Denomination, p.Patronyme, p.Prenoms, p.Usage, p.Siren, p.Greffe, p.Gestion) { NonInscrit = p.NonInscrit };
        if (transfert) return (new BodaccV2.FondsPublie(null, null, null, null, null, null, null, false, null), texte);
        return (f.Mutation
            ? new BodaccV2.FondsPublie(adresseEtablissement, "Etablissement principal", f.Journal?.Nom, f.Parution, $"{f.Phrase} {f.Prix?.ToString("0.00", CultureInfo.InvariantCulture).Replace(".00", "", StringComparison.Ordinal)} EUR",
                f.Nature == NatureFonds.Apport ? null : f.Oppositions, f.Nature == NatureFonds.Apport ? f.Oppositions : null, true, ancien)
            : new BodaccV2.FondsPublie(null, null, null, null, null, null, null, false, ancien), texte);
    }
}
