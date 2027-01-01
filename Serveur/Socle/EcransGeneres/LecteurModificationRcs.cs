using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Modification d'une société » (PROC_MB1, processus MB1 de RIG v2) : les demandes de modification d'une societe commerciale immatriculee a
/// titre principal, arrivees au guichet ou venues du guichet unique (INPI). Mode d'emploi des lecteurs : LecteurEcran.cs. Plan-0b5d53ce, lot 32
/// (07/12/2026).
///
/// SOURCE (ancien RIG) : la formalite est une DEMANDE (rcs.Demande, DMND_CODE_PROSS = « MB1 », MODELE_PROCESSUS 1181 de RIG_DEV, 44 etapes : extrait
/// du chef conv-687, etapes-processus-1181-964-875.txt) que le moteur VB6 saisit, comme l'immatriculation (LecteurImmatriculation.cs). Lu dans
/// RIG_DEV le 07/12/2026 : demandes MB1 creees depuis 2025, etats V 10 873, O 1 535, Q 780, N 122, I 5, T 3 ; 12 795 venues du guichet unique.
/// Une demande porte son dossier des son arrivee (DMND_ID_DSRCS : la modification vise un dossier existant).
///
/// FILTRE : les codes MB1 et MD1 (societe civile principale) ; une demande supprimee (X) n'est pas une ligne. Ordre : ce qui reste a faire (arrivee, qualifiee, reservee), puis ce
/// qui est commence, les reclamations, enfin ce qui est clos ; dans chaque bloc, la plus recente en tete.
///
/// REGLE D'ETAT (DMND_ETAT_DEMANDE -> etats du descripteur, Pont/EcransGeneres/Formalites.cs ; marches numerotees comme le descripteur) :
///   A, Q, R      -> AFaire « À saisir » : aucune marche ;
///   I, autre     -> EnCours « En cours » : la demande (0), le dossier (1) s'il est rattache ;
///   N, W         -> EnAttente « Réclamation » : la demande et la reclamation (0, 12) -- « en réclamation » ou « en attente » ;
///   V, T         -> Validee « Modifiée » : les marches obligatoires et le dossier (0, 1, 2, 10) ;
///   O            -> Rejetee « Refusée » : la demande et le refus (0, 12).
/// Les marches 3 a 9 sont les sections des evenements (Dirigeants, Nouveau siege, Capital du lot 32 ; Adresse d'un dirigeant, Cessation
/// d'activite, Dissolution, Denomination du lot 44) : facultatives, une MB1 ne remplit que celles de ses evenements.
/// </summary>
internal sealed class LecteurModificationRcs : IChoixEcran
{
    public string Procedure => "PROC_MB1";

    /// <summary>Le code processus de RIG v2 que cet ecran saisit (MODELE_PROCESSUS 1181 « Modification société commerciale principale »).</summary>
    internal const string CodeProcessus = "MB1";

    /// <summary>La meme modification pour une societe civile principale (MODELE_PROCESSUS 1209 « Modification société civile principale », 5 646 demandes
    /// depuis 2025) : le meme ecran la montre et la valide. Lot 4 du plan-9ec7f16d, 23/12/2026.</summary>
    internal const string CodeCivile = "MD1";

    /// <summary>La modification d'un etablissement secondaire (826 demandes validees depuis 2025), et celle qu'un autre greffe notifie a un dossier principal (369). Lot 4 du plan-30d57fd7, 26/12/2026.</summary>
    internal const string CodeSecondaire = "MB2", CodeNotification = "MY";

    /// <summary>Les formes rares (lot 11 du plan-30d57fd7, 30/12/2026) : un groupement (26 MC1 depuis 2025), le meme a titre secondaire (1 MC2), une societe civile secondaire (15 MD2).</summary>
    internal const string CodeGroupement = "MC1", CodeGroupementSecondaire = "MC2", CodeCivileSecondaire = "MD2";

    /// <summary>Les processus que montre et valide cet ecran.</summary>
    internal static readonly string[] Codes = [CodeProcessus, CodeCivile, CodeSecondaire, CodeNotification, CodeGroupement, CodeGroupementSecondaire, CodeCivileSecondaire,
        .. EcrivainModificationRcs.Transformations.Keys.Where(c => c != "MA1A2")];

    private const string Requete = """
        SELECT TOP (@plafond)
               d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Nom AS DMND_NOM, d.Etat AS DMND_ETAT_DEMANDE, d.NumeroLiaison AS DMND_NUM_LIAISON, d.CreeLe AS DMND_DATE_CREATION,
               d.ValideeLe AS DMND_DATE_VALIDATION, s.NumeroGestion, s.Siren, ISNULL(NULLIF(RTRIM(e.Denomination), ''), RTRIM(CONCAT(e.Patronyme, ' ', e.Prenoms))) AS Denomination,
               COUNT(*) OVER () AS Total
        FROM rcs.DemandeLiee AS d
        LEFT JOIN rcs.Dossier AS s ON s.Id = d.IdDossier
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        WHERE d.CodeFonction IN (SELECT value FROM STRING_SPLIT(@codes, ',')) AND d.Etat <> 'X'
        ORDER BY CASE WHEN d.Etat IN ('A', 'Q', 'R') THEN 0
                      WHEN d.Etat IN ('N', 'W') THEN 2
                      WHEN d.Etat IN ('V', 'T', 'O') THEN 3
                      ELSE 1 END,
                 d.CreeLe DESC, d.Id DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LireAsync(baseGreffe, Codes, Ligne, plafond, ct);

    /// <summary>Les demandes de modification des processus <paramref name="codes"/>, dans l'ordre et les etats de l'en-tete.</summary>
    internal static Task<LignesLues> LireAsync(SqlConnection baseGreffe, string[] codes, Func<SqlDataReader, LigneLue> ligne, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, ligne, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@codes", string.Join(',', codes)));

    /// <summary>Ce que l'agent choisit au lieu de le retaper : les dirigeants, representants, etablissements et beneficiaires inscrits au dossier de la demande, et les codes de RIG v2 a leur libelle.</summary>
    public async Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct)
    {
        var listes = await InscritsDuDossier.ListesAsync(baseGreffe, ct);
        listes["evenements"] = await InscritsDuDossier.EvenementsAsync(baseGreffe, EcrivainModificationRcs.CodesAutres, ct);
        listes["evenementsEtablissement"] = await InscritsDuDossier.EvenementsAsync(baseGreffe, EcrivainModificationRcs.CodesEtablissement, ct);
        listes["mentions"] = await InscritsDuDossier.CodesAsync(baseGreffe, "SELECT Code, Libelle FROM rcs.TypeMention WHERE EstActif = 1 ORDER BY 2", ct);
        listes["monnaies"] = await InscritsDuDossier.CodesAsync(baseGreffe, "SELECT Code, COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), Libelle) FROM ref.Monnaie WHERE EstActif = 1 ORDER BY 2", ct);
        listes["locaux"] = [.. EcrivainModificationRcs.StatutsLocal.Select(s => new CodeAChoisir(s.Code, s.Libelle))];
        listes["conjoints"] = [new("collaborateur", "Collaborateur"), new("associé", "Associé"), new("salarié", "Salarié"), new("retiré", "Retiré")];
        listes["modes"] = [new("directe", "Directe"), new("indivision", "Indivision"), new("personne morale", "Par une personne morale")];
        listes["detentions"] = [new("pleine propriété", "Pleine propriété"), new("nue-propriété", "Nue-propriété"), new("usufruit", "Usufruit"), new("non précisée", "Non précisée")];
        if (demande.Length + dossier.Length == 0 || await InscritsDuDossier.DossierAsync(baseGreffe, demande, dossier, ct) is not { } trouve)
            return await InscritsDuDossier.SansDossierAsync(baseGreffe, demande, dossier, listes, ct);
        string caseDe(string fonction) => EcrivainModificationRcs.CasePour(fonction, trouve.Type);
        listes["cases"] = [.. listes["fonctions"].Select(f => new CodeAChoisir(f.Code, caseDe(f.Code)))];
        return new ChoixEcran(trouve.Nom, new Dictionary<string, InscritAuDossier[]>
        {
            [InscritsDuDossier.Dirigeants] = await InscritsDuDossier.DirigeantsAsync(baseGreffe, trouve.Id, caseDe, ct),
            [InscritsDuDossier.Representants] = await InscritsDuDossier.RepresentantsAsync(baseGreffe, trouve.Id, caseDe, ct),
            [InscritsDuDossier.Etablissements] = await InscritsDuDossier.EtablissementsAsync(baseGreffe, trouve.Id, ct),
            [InscritsDuDossier.Exterieures] = await InscritsDuDossier.ExterieuresAsync(baseGreffe, trouve.Id, ct),
            [InscritsDuDossier.Beneficiaires] = await InscritsDuDossier.BeneficiairesAsync(baseGreffe, trouve.Id, ct),
        }, listes);
    }

    /// <summary>Les marches qu'une MB1 validée a faites : les obligatoires du descripteur (« Demande reçue », « Évènements », « Facturation ») et
    /// son dossier (« Dossier RCS », facultative à la saisie : la demande le porte). Index du descripteur : « Facturation » est la 19e
    /// marche, « Réclamation ou refus » la 22e (« Société », « Établissements » et « Bénéficiaires effectifs » sont entrées le 23/12/2026, lot 1 du plan-30d57fd7).</summary>
    internal static readonly int[] Obligatoires = [0, 1, 2, 18];

    /// <summary>La marche « Réclamation ou refus » du descripteur.</summary>
    internal const int MarcheReclamation = 21;

    private static LigneLue Ligne(SqlDataReader r) => Ligne(r, Obligatoires, MarcheReclamation);

    internal static LigneLue Ligne(SqlDataReader r, int[] obligatoires, int reclamation)
    {
        var etatV2 = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        var gestion = FormeLigne.NumeroGestion(FormeLigne.Texte(r, "NumeroGestion"));
        var (etat, faites) = Etat(etatV2, gestion.Length > 0, obligatoires, reclamation);
        var creee = FormeLigne.DateDe(r, "DMND_DATE_CREATION");
        var close = FormeLigne.DateDe(r, "DMND_DATE_VALIDATION") ?? creee;
        var quand = etat switch
        {
            "Validee" => $"modifiée le {FormeLigne.Date(close)}",
            "EnAttente" => etatV2 == "W" ? "en attente" : "en réclamation",
            "Rejetee" => $"refusée le {FormeLigne.Date(close)}",
            _ => creee is null ? "" : $"reçue le {FormeLigne.Date(creee)}",
        };
        var siren = FormeLigne.Siren(FormeLigne.Texte(r, "Siren"));
        var precisions = FormeLigne.Joindre($"Demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}",
            gestion.Length > 0 ? $"dossier {gestion}" : null, siren.Length > 0 ? $"SIREN {siren}" : null, quand);
        var nom = FormeLigne.Texte(r, "Denomination") is { Length: > 0 } denomination ? denomination
                : FormeLigne.Texte(r, "DMND_NOM") is { Length: > 0 } nomDemande ? nomDemande
                : $"Demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}";
        return new LigneLue(nom, precisions, LecteurImmatriculation.Origine(FormeLigne.Texte(r, "DMND_NUM_LIAISON")), etat, faites)
        {
            Id = FormeLigne.Texte(r, "DMND_ID_DMND"),
            // Ouvrir une demande a saisir pose son numero : l'agent ne le recopie pas.
            Saisies = etat is "AFaire" or "EnCours" ? new Dictionary<string, string> { [GesteEcran.Cle(EcrivainModificationRcs.EtapeDemande, EcrivainModificationRcs.ChampDemande)] = FormeLigne.Texte(r, "DMND_NUM_DEMANDE") } : new Dictionary<string, string>(),
        };
    }

    /// <summary>La regle d'etat (en tete du fichier).</summary>
    internal static (string Etat, int[] Faites) Etat(string etatV2, bool avecDossier, int[]? obligatoires = null, int reclamation = MarcheReclamation) => etatV2 switch
    {
        "A" or "Q" or "R" => ("AFaire", []),
        "V" or "T" => ("Validee", obligatoires ?? Obligatoires),
        "N" or "W" => ("EnAttente", [0, reclamation]),
        "O" => ("Rejetee", [0, reclamation]),
        _ => ("EnCours", avecDossier ? [0, 1] : [0]),
    };
}
