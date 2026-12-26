namespace RigV3.Contrats.EcransGeneres;

// CE QUI EST DEJA INSCRIT AU DOSSIER, A CHOISIR AU LIEU DE LE RETAPER (lot 16 du plan-30d57fd7, 25/12/2026). RIG v2 charge les dirigeants du dossier et l'agent dit
// ce qui change pour chacun (ULT_CMPMNTOBS.cls:1553, MODIF_DIRIGEANT_CFE) ; une Saisie dont le lecteur implemente IChoixEcran (Serveur/Socle/EcransGeneres/InscritsDuDossier.cs)
// les montre de meme. Son descripteur dit ce que chaque ligne inscrite remplit (ChampEcran.Inscrits) et quelle liste donne les codes d'une colonne (ChampEcran.ListesColonnes).

/// <summary>Les lignes inscrites au dossier que vise une saisie, et les listes de codes de ses champs.</summary>
/// <param name="Dossier">Le dossier trouve (« 2020 B 00101 · DENOMINATION ») ; null tant que la demande ou le numero ne le donne pas.</param>
/// <param name="Inscrits">Par source : « dirigeants », « representants », « etablissements », « beneficiaires ».</param>
/// <param name="Listes">Par nom de liste : « fonctions », « formes », « pays »...</param>
public sealed record ChoixEcran(string? Dossier, IReadOnlyDictionary<string, InscritAuDossier[]> Inscrits, IReadOnlyDictionary<string, CodeAChoisir[]> Listes)
{
    /// <summary>Pourquoi rien n'est a choisir (pas de serveur, demande introuvable) ; null sinon.</summary>
    public string? Motif { get; init; }
}

/// <summary>Une ligne inscrite : ce qu'elle est (« Gerant »), son nom, ce qui la distingue, et ses donnees par cle (celles que GesteInscrit.Remplit nomme).</summary>
public sealed record InscritAuDossier(string Qualite, string Nom, string Detail, IReadOnlyDictionary<string, string> Donnees);

/// <summary>Un code de RIG v2 et son libelle.</summary>
public sealed record CodeAChoisir(string Code, string Libelle);
