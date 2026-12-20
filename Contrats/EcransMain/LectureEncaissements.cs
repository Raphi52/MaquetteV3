namespace RigV3.Contrats.EcransMain;

// « Encaissements » (PROC_ENCAISS, web/src/ecrans/EcranEncaissements.tsx), écran fait main lu dans la base du greffe (plan « RIG v3
// 100 % fonctionnel », lot 12, 27/11/2026 ; marche du lot 17). Le lecteur : Serveur/Socle/EcransMain/LectureEncaissements.cs.

/// <summary>L'adresse de la lecture : GET, l'encaissement de départ pour les factures d'un dossier (<see cref="EncaissementDeDepart"/>).</summary>
public static class RoutesEncaissements
{
    public const string Depart = "/ecrans-main/{greffe}/encaissements/{dossier}";

    /// <summary>
    /// POST un geste (<c>RigV3.Contrats.EcransGeneres.GesteEcran</c>, Type = Creer, Ids vide) : « Valider » la saisie d'un encaissement
    /// de RIG v2 (PROC_ENCAISS.DoSauveBeforeEtape) -- les champs par leur clé ci-dessous, une ventilation par clé
    /// <see cref="ChampVentilation"/> (« idAffaire|idClient|montant », montant en euros, point décimal). Rend un <c>ResultatGeste</c> dont
    /// Ids = [l'id de l'encaissement] (422 : le refus de RIG v2). Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12 ;
    /// l'écriture : EcritureEncaissements.cs.
    /// </summary>
    public const string Enregistrer = "/ecrans-main/{greffe}/encaissements";

    // Les champs de la saisie de RIG v2 (Saisie\OPE_FORM_SAISIE).
    public const string ChampPayeur = "Payeur";
    /// <summary>Le CODE du mode de paiement (R_MODEPAIEME_VALEUR : CH, VI…).</summary>
    public const string ChampMode = "Mode";
    /// <summary>aaaa-mm-jj ; vide : le jour.</summary>
    public const string ChampDate = "Date de virement";
    public const string ChampBanque = "Banque";
    public const string ChampTitre = "N° de titre";
    /// <summary>Le montant encaissé, en euros, point décimal.</summary>
    public const string ChampMontant = "Montant encaissé";
    public const string ChampCommentaire = "Commentaire";
    public const string ChampRecu = "Émettre un reçu";
    public const string ChampAdresseRecu = "Adresse du reçu";
    /// <summary>L'affaire d'où la saisie est ouverte (IdAffaireInitial de PROC_ENCAISS) : une ventilation au moins doit la viser.</summary>
    public const string ChampAffaireInitiale = "Affaire de départ";

    /// <summary>La clé de la ventilation n° <paramref name="n"/> (à partir de 1).</summary>
    public static string ChampVentilation(int n) => $"Ventilation {n}";
}

/// <summary>
/// Une ventilation de départ (Ventilation.CreateVentilation de PROC_ENCAISS) : l'affaire et son libellé, le client (nom, code
/// abrégé), le montant à ventiler (l'opposé du solde de l'affaire pour ce client, Affaire.GetSolde(client)), et les soldes que montre la
/// grille : celui de l'affaire (Affaire.GetSolde) et celui du client (Client.SoldeClient) -- signés comme dans RIG v2 (négatif = dû).
/// </summary>
public sealed record VentilationLue(int IdAffaire, string Affaire, int IdClient, string Client, string Abrege, decimal Montant,
    decimal SoldeAffaire, decimal SoldeClient);

/// <summary>L'encaissement de départ : le payeur (le nom du client de la première facture), le montant (la somme des ventilations), les
/// factures du dossier retenues, et les ventilations, une par couple (affaire, client) au solde non nul.</summary>
public sealed record EncaissementDeDepart(string Payeur, decimal Montant, string[] Factures, VentilationLue[] Ventilations,
    ModeEncaissement[] Modes, string AdresseRecu);

public sealed record ModeEncaissement(string Code, string Libelle);
