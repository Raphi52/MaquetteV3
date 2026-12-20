using RigV3.Contrats.EcransMain;

namespace RigV3Desktop;

// =============================================================================
// LA REGLE QUI FERME « VALIDER » D'UNE COMMANDE WEB, et les choix par defaut qu'elle regarde.
//
// UNE seule source, appelee par l'ecran (Pont/EcranCommandesWeb.cs, ses marches ; Pont/EcranCommandesWebBase.cs, les cases ;
// Pont/EcranCommandesWebEditions.cs, le mail par defaut) ET par l'automate du serveur
// (Serveur/Socle/EcransMain/AutomateCommandesWeb.cs). Le serveur ne reference pas l'application : ce fichier lui est LIE
// (Serveur/RigV3.Serveur.csproj). Il ne depend donc que de .NET et des Contrats, et ses types sont INTERNES : le banc
// CommandesWebCheck reference les deux projets, un type public compile deux fois y serait ambigu.
// =============================================================================

/// <summary>Le groupe d'une commande pour l'escalier : TraitementCommandes.Groupe a l'ecran, la famille de COMMANDE_WEB au serveur.</summary>
internal enum GroupeEscalier { EtatEndettement, Faillite, NonOpposition }

/// <summary>
/// Ce que l'escalier regarde d'une commande et du choix fait pour elle.
/// </summary>
/// <param name="DossierRetenu">Un dossier (ou un debiteur) est retenu au rapprochement.</param>
/// <param name="Produits">Les documents que la validation delivre, hors lettre d'accompagnement et facture.</param>
/// <param name="TypesCoches">Endettement : les types commandes restes coches.</param>
/// <param name="CertificatChoisi">Faillite : un certificat a plus de zero exemplaire, ou le certificat de faillite a la place.</param>
/// <param name="SousTypesCoches">Non-opposition : les types de certificat coches.</param>
/// <param name="EnBase">Les commandes viennent de la base du greffe (et non de la demonstration).</param>
/// <param name="FluxIllisible">En base : le flux XML de la commande est mal forme.</param>
/// <param name="TypesRecus">Les types d'inscription recus avec la commande (ceux qui ont une case).</param>
/// <param name="RejetControleDemo">Hors base : le motif de rejet du controle de delivrance de la non-opposition, nul s'il delivre.
/// Appele seulement quand il decide (son calcul lit la demonstration).</param>
internal sealed record EntreeEscalier(GroupeEscalier Groupe, bool DossierRetenu, int Produits, int TypesCoches, bool CertificatChoisi,
                                      bool CertificatDOpposition, int SousTypesCoches, bool EnBase, bool FluxIllisible, int TypesRecus,
                                      Func<string?>? RejetControleDemo = null, Func<string?>? ControleBase = null);

internal static class EscalierCommande
{
    // --------------------------------------------------------------- les familles (FamilleCommandeWeb de NeoRIG)

    public const string FamilleEtat = "État d'endettement";
    public const string FamilleNonInscrit = "État d'endettement — non-inscrit";
    public const string FamilleRequisition = "État d'endettement — réquisition";
    public const string FamilleFaillite = "Certificat de non-faillite";
    public const string FamilleNonOpposition = "Non-opposition";

    /// <summary>Le libelle d'une famille de COMMANDE_WEB (CMDWB_FAMILLE : 2, 5, 11, 12, 13), celui de l'ecran.</summary>
    public static string LibelleFamille(int code) => code switch
    {
        5 => FamilleFaillite,
        11 => FamilleNonInscrit,
        12 => FamilleRequisition,
        13 => FamilleNonOpposition,
        _ => FamilleEtat,
    };

    /// <summary>Le groupe de l'escalier d'une famille de COMMANDE_WEB : les variantes d'endettement se rangent sous l'etat.</summary>
    public static GroupeEscalier GroupeFamille(int code) => code switch
    {
        5 => GroupeEscalier.Faillite,
        13 => GroupeEscalier.NonOpposition,
        _ => GroupeEscalier.EtatEndettement,
    };

    // --------------------------------------------------------------- les marches et ce qui leur manque, mot pour mot

    public const string Debiteur = "Débiteur";
    public const string DossierConcerne = "Dossier concerné";
    public const string Edition = "Édition";

    public const string DebiteurNonRetenu = "Retenez le débiteur dans le rapprochement pour rattacher la commande.";
    public const string DossierNonRetenu = "Sélectionnez le dossier concerné pour rattacher le certificat.";
    public const string AucunCertificatDelivrable = "Aucun certificat n'est délivrable : la commande doit être rejetée.";
    public const string AucunTypeCoche = "Cochez au moins un type d'inscription, avec une quantité.";
    public const string QuantiteAZero = "Aucun certificat n'est commandé : la quantité est à zéro.";

    /// <summary>La marche « Type de certificat de non-opposition » et le cadre du controle, tant qu'aucun type n'est coche.</summary>
    public const string SansTypeCoche = "Cochez un type de certificat pour lancer le contrôle de délivrance.";

    public const string SansControleDelivrance = "Relancez le contrôle de délivrance sur le dossier retenu.";

    /// <summary>La marche « Types d'inscription commandés » en base, quand le flux XML de la commande n'en porte aucun
    /// (Inscriptions_Aucune de NeoRIG, Libelles.resx:425-427) : rien a cocher, l'etat d'endettement n'a rien a editer.</summary>
    public const string SansTypesRecus =
        "Aucun type d'inscription n'a été reçu avec cette commande : il n'y a rien à cocher, l'état d'endettement ne se valide pas.";

    /// <summary>La marche « Types d'inscription commandés » en base, quand le flux XML de la commande est mal forme.</summary>
    public const string FluxIllisible =
        "Le flux XML reçu avec cette commande est illisible : ses types d'inscription n'ont pas pu être lus, l'état d'endettement ne se "
        + "valide pas.";

    /// <summary>
    /// Les trois marches de l'escalier, dans l'ordre ou Valider les exige : le dossier, le choix (types, type de certificat ou
    /// certificats), l'edition ; chacune avec ce qui lui manque, nul quand elle est faite. La premiere marche non faite donne le motif
    /// qui ferme Valider (<see cref="Manque"/>).
    /// </summary>
    public static (string Nom, string? Manque)[] Marches(EntreeEscalier e)
    {
        var dossier = e.Groupe == GroupeEscalier.EtatEndettement
            ? (Debiteur, e.DossierRetenu ? null : DebiteurNonRetenu)
            : (DossierConcerne, e.DossierRetenu ? (string?)null : DossierNonRetenu);

        // Seule la lettre d'accompagnement : il ne reste rien a delivrer.
        var rienADelivrer = e.Produits > 0 ? null : e.Groupe switch
        {
            GroupeEscalier.Faillite => AucunCertificatDelivrable,
            GroupeEscalier.EtatEndettement => AucunTypeCoche,
            _ => QuantiteAZero,
        };

        // Le choix est fait quand quelque chose est demande ; s'il ne produit aucun document (quantite a zero, certificat bloque),
        // c'est l'edition qui manque.
        var choisi = e.Groupe switch
        {
            GroupeEscalier.NonOpposition => ("Type de certificat de non-opposition", ManqueNonOpposition(e)),
            GroupeEscalier.Faillite => ("Certificats", e.CertificatChoisi ? null : rienADelivrer),
            // En base, une commande sans type recu (son flux XML n'en porte aucun, ou il est illisible) ne peut rien cocher : la
            // marche dit pourquoi.
            _ => ("Types d'inscription commandés",
                  e.TypesCoches > 0 ? null
                  : e.EnBase && e.FluxIllisible ? FluxIllisible
                  : e.EnBase && e.TypesRecus == 0 ? SansTypesRecus : rienADelivrer),
        };
        return [dossier, choisi, (Edition, rienADelivrer)];
    }

    /// <summary>Ce qui ferme Valider : le manque de la premiere marche non faite ; nul quand la commande se valide.</summary>
    public static string? Manque(EntreeEscalier e) => Marches(e).Select(m => m.Manque).FirstOrDefault(m => m is not null);

    private static string? ManqueNonOpposition(EntreeEscalier e)
    {
        if (e.CertificatDOpposition) return null;
        if (e.SousTypesCoches == 0) return SansTypeCoche;
        if (e.EnBase) return e.ControleBase is null ? SansControleDelivrance : e.ControleBase();
        return e.RejetControleDemo?.Invoke();
    }

    // NéoRIG 75b5223b3, RIG.Domain/Rcs/CommandesWeb/DelivranceNonOpposition.cs:72-92,111-173.
    internal const int SeuilNonOppositionJours = 31;
    /// <summary>
    /// Le controle de delivrance d'un certificat de non-opposition, dans l'ordre
    /// de DelivranceNonOpposition.Evaluer : refus d'abord, reserves ensuite.
    /// </summary>
    public static ControleDelivrance ControlerNonOpposition(DateOnly dateTravail, DateOnly? dateCommande,
        string? siren, string? numeroAffaire, bool entrepriseTrouvee, DateOnly? derniereFormalite,
        int seuil = SeuilNonOppositionJours, bool cibleRetenue = false)
    {
        if (!cibleRetenue && string.IsNullOrWhiteSpace(siren) && string.IsNullOrWhiteSpace(numeroAffaire))
            return new(IssueDelivrance.Rejet, null, null,
                "Certificat non délivré : la commande ne porte ni SIREN ni n° d'affaire.", seuil);

        int? jours = derniereFormalite is { } f ? dateTravail.DayNumber - f.DayNumber : null;

        if (dateCommande is { } dc && dc > dateTravail)
            return new(IssueDelivrance.Rejet, derniereFormalite, jours,
                "Certificat non délivré : la date de la commande est postérieure à la date de travail.", seuil);

        if (!entrepriseTrouvee)
            return new(IssueDelivrance.Rejet, derniereFormalite, jours, cibleRetenue
                ? "Certificat non délivré : le dossier retenu ne porte aucune entreprise. Choisissez un autre dossier."
                : string.IsNullOrWhiteSpace(siren)
                    ? "Certificat non délivré : la commande ne porte aucun SIREN, et l'entreprise ne peut pas être retrouvée autrement."
                    : $"Certificat non délivré : aucune entreprise ne correspond au SIREN {siren.Trim()} de la commande.", seuil);

        if (jours is not { } j)
            return new(IssueDelivrance.Reserve, null, null,
                "Aucune formalité n'est enregistrée sur cette entreprise : le délai d'opposition ne peut pas être vérifié.", seuil);

        if (j < 0)
            return new(IssueDelivrance.Reserve, derniereFormalite, j,
                "La dernière formalité est postérieure à la date de travail du greffe.", seuil);

        return j >= seuil
            ? new(IssueDelivrance.Delivrance, derniereFormalite, j, null, seuil)
            : new(IssueDelivrance.Reserve, derniereFormalite, j, "Le délai depuis la dernière formalité n'est pas écoulé.", seuil);
    }

    // --------------------------------------------------------------- les certificats bloques

    /// <summary>Le motif qui etablit une procedure collective : il ouvre la bascule « Délivrer le certificat de faillite ».</summary>
    public const string MotifProcedureCollective = "Bloqué — procédure collective en cours et diffusable";

    /// <summary>Pourquoi le certificat de non-faillite ne se delivre pas pour ce dossier (MotifBlocageNonFaillite de NeoRIG) ; nul
    /// quand il le peut. Un certificat bloque compte pour zero exemplaire.</summary>
    public static string? BlocageNonFaillite(bool procedureCollective, bool radie, bool nonInscrit, bool aSiege)
        => procedureCollective ? MotifProcedureCollective
         : radie ? "Bloqué — dossier radié"
         : !nonInscrit && !aSiege ? "Bloqué — dossier secondaire"
         : null;

    /// <summary>Pourquoi le certificat de non-inscription au RCS ne se delivre pas (DelivranceCertificatsRcs) ; nul quand il le peut.</summary>
    public static string? BlocageNonRcs(bool nonInscrit)
        => nonInscrit ? null : "Certificat non délivré : une adresse atteste une immatriculation au registre du commerce.";

    // --------------------------------------------------------------- les cases des types d'inscription

    /// <summary>
    /// Les cases du panneau et les codes RIG (TYPE_INSCRIPTION) que chacune couvre, dans l'ordre de CasesTypeInscription.Toutes de
    /// NeoRIG (src\RIG.Domain\Rcs\CommandesWeb\CasesTypeInscription.cs:34-68), regroupements a plat : les cases de
    /// TraitementCommandes.CasesTypes, avec les codes RIG que la maquette ne porte pas.
    /// </summary>
    private static readonly (string Case, string[] CodesRig)[] CodesRigDesCases =
    [
        ("PE/CN", ["P", "E"]), ("D", ["D"]), ("F", ["F"]), ("W", ["W"]), ("WA", ["WA"]), ("IN", ["I"]), ("U", ["U"]), ("SP", ["SP"]),
        ("X", ["X"]), ("G/PNOM/K", ["G", "O", "K"]), ("SS", ["S"]), ("PT", ["T"]), ("PV", ["V"]), ("PN/NJ/FA/PNAG", ["N", "J", "A", "B"]),
        ("NP", ["NP", "Y"]), ("Z", ["Z"]), ("CB", ["C"]), ("L/R", ["L", "R"]), ("HF", ["H"]), ("JF", ["JF"]), ("SF", ["SF"]), ("Q", ["Q"]),
        ("SM", ["SM"]),
    ];

    /// <summary>CasesTypeInscription.CasePour (CasesTypeInscription.cs:71-72) : la case simple qui couvre le code RIG recu (compare a
    /// son code de case ou a ses codes RIG) ; null sans case.</summary>
    public static string? CasePour(string code)
        => CodesRigDesCases.FirstOrDefault(k => string.Equals(k.Case, code, StringComparison.OrdinalIgnoreCase)
                                                || k.CodesRig.Contains(code, StringComparer.OrdinalIgnoreCase)).Case;

    /// <summary>Toutes les cases, dans l'ordre de CasesTypeInscription.Toutes (CasesTypeInscription.cs:34-68) : au guichet, rien n'est
    /// recu, toutes s'offrent (Pont/EcranCommandesWebBase.cs).</summary>
    public static string[] Cases() => [.. CodesRigDesCases.Select(k => k.Case)];

    /// <summary>Les codes RIG des cases cochees, une fois chacun : les types du dossier d'une saisie au guichet
    /// (Pont/EcranCommandesWebGuichet.cs, DossierSaisi de NeoRIG).</summary>
    public static string[] CodesRigDes(IReadOnlySet<string> cases)
        => [.. CodesRigDesCases.Where(k => cases.Contains(k.Case)).SelectMany(k => k.CodesRig).Distinct(StringComparer.OrdinalIgnoreCase)];

    // --------------------------------------------------------------- le mail par defaut des documents

    public const string DocumentEtat = "État d'endettement";
    public const string DocumentNonFaillite = "Certificat de non-faillite";
    public const string DocumentLettre = "Lettre d'accompagnement";

    /// <summary>La maquette de chaque document que la validation edite (DocumentsValidation.cs:140-146, CodeModeleDocCertificat.cs:44-89) ;
    /// un document absent (Kbis, non-opposition, facture) n'est pas retouche par la commande : il part au courrier seul.</summary>
    private static readonly IReadOnlyDictionary<string, string> Maquettes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [DocumentEtat] = "LOT2_ETAT_END_RSM", [DocumentLettre] = "EFORMA1_3_IMP",
        [DocumentNonFaillite] = "ACNF_1_IMP", ["Certificat de non RSAC"] = "CNIRC_2_IMP", ["Certificat de non RCS"] = "CETBNQ_1_IMP",
    };

    /// <summary>Le modele RCS de la V2, retenu quand le greffe n'a rien pose pour la maquette (RegleModeleMailParDefaut.TypeRcs).</summary>
    private const string TypeRcs = "RCS";

    /// <summary>Les certificats qu'un NON-INSCRIT edite sous une autre maquette (CodeModeleDocCertificat.Pour, cible non inscrite).</summary>
    private static readonly IReadOnlyDictionary<string, string> MaquettesNonInscrit = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [DocumentNonFaillite] = "ACNF_2_IMP", ["Certificat de non RCS"] = "CNIRC_1_IMP",
    };

    /// <summary>La maquette du document, selon que la commande est rattachee a un dossier RCS ou a un non-inscrit ; null quand la commande ne
    /// le retouche pas.</summary>
    public static string? Maquette(string document, bool nonInscrit = false)
        => nonInscrit && MaquettesNonInscrit.TryGetValue(document, out var propre) ? propre : Maquettes.GetValueOrDefault(document);

    /// <summary>Un document delivre (l'etat ou un certificat), et non la lettre ou la facture qui l'accompagnent.</summary>
    public static bool EstDelivre(string document) => document == DocumentEtat || document.StartsWith("Certificat", StringComparison.Ordinal);

    private static ModeleMailLu? Trouver(EnvoisCommandesWebLus envois, string? type) => string.IsNullOrWhiteSpace(type) ? null
        : envois.Modeles.FirstOrDefault(m => string.Equals(m.Type.Trim(), type.Trim(), StringComparison.OrdinalIgnoreCase));

    internal static IEnumerable<EnvoiDocument> EnvoisCertificats(PieceCertificatLue[] pieces, EnvoisCommandesWebLus envois)
    {
        if (!envois.EnvoiParDefaut) yield break;
        foreach (var piece in pieces.Where(p => !p.Lettre))
        {
            var modele = Trouver(envois, envois.ParMaquette.GetValueOrDefault(piece.Maquette)) ?? Trouver(envois, TypeRcs);
            if (modele is not null) yield return new EnvoiDocument(piece.Maquette, piece.Libelle, modele.Type);
        }
    }

    /// <summary>RegleModeleMailParDefaut.DuGreffe : le modele de la maquette, sinon le modele RCS, s'ils sont proposes.</summary>
    public static string? ModeleDuGreffe(string document, EnvoisCommandesWebLus envois, bool nonInscrit = false)
        => (Trouver(envois, Maquette(document, nonInscrit) is { } m ? envois.ParMaquette.GetValueOrDefault(m) : null) ?? Trouver(envois, TypeRcs))?.Type;

    /// <summary>RegleModeleMailParDefaut.Pour : d'office, seulement en production et pour un document delivre.</summary>
    public static string? ModeleDoffice(string document, EnvoisCommandesWebLus envois, bool nonInscrit = false)
        => envois.EnvoiParDefaut && EstDelivre(document) ? ModeleDuGreffe(document, envois, nonInscrit) : null;

    /// <summary>
    /// Ce qui part par mail quand l'agent ne touche a rien (l'ecran : ModeleDeLaLigne et ParMailEnVigueur sans choix) : chaque document
    /// DELIVRE d'office, au modele du greffe pour sa maquette, sinon a celui d'un autre document de la commande. <paramref name="nonInscrit"/> :
    /// la commande est rattachee a un non-inscrit, ses certificats ont leur maquette propre (comme l'ecran, SurNonInscrit) ; l'automate ne
    /// rattache qu'a un dossier RCS, Jarvitel aussi a un non-inscrit choisi par l'agent.
    /// </summary>
    public static IEnumerable<EnvoiDocument> EnvoisParDefaut(IReadOnlyList<string> documents, EnvoisCommandesWebLus envois, bool nonInscrit = false)
    {
        foreach (var d in documents)
        {
            if (Maquette(d, nonInscrit) is not { } maquette || !EstDelivre(d)) continue;
            if ((ModeleDoffice(d, envois, nonInscrit) ?? documents.Select(x => ModeleDoffice(x, envois, nonInscrit)).FirstOrDefault(t => t is not null)) is { } modele)
                yield return new EnvoiDocument(maquette, d, modele);
        }
    }
}
