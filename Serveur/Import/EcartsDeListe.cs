namespace RigV3.Serveur.Import;

/// <summary>
/// POURQUOI UNE COLONNE DE LISTE V2 N'EST PAS REPRISE (lot 16 du plan-ed72ac5b, 22/12/2026) : les listes de RIG v2 portent toutes les memes
/// familles de colonnes a cote du code et du libelle (modele-cible.md § 2.3). Une famille = une raison ; une colonne qui n'est qu'a une table a la
/// sienne, ecrite dans sa carte.
/// </summary>
internal static class EcartsDeListe
{
    public const string
        AncienCode = "code d'un ancien logiciel (Agora, Gagi, Paris) ou synonyme de saisie, qu'aucun ecran de la V3 ne lit",
        Partenaire = "equivalence ou envoi a un partenaire (INPI, Experian, Infogreffe...) : edi.EquivalenceCode et edi.Transmission les reprennent de la V2 (lot 24)",
        Suivi = "suivi de la tenue de la liste dans RIG v2 (cree, modifie, desactive) : la V3 journalise ses gestes dans soc.Journal",
        AideSaisie = "aide ou reglage de l'ecran de saisie de RIG v2",
        FormeEdition = "forme de libelle qu'aucun document de la V3 n'emploie",
        HoraireType = "horaire type et rang d'appel de RIG v2, sans lecteur : l'horaire type ne passe pas (modele-cible.md, CHAMBRE)";

    /// <summary>Les colonnes ecartees d'une table V2 : par raison, leurs noms sans le prefixe de la table, separes par des blancs. Ce qu'elles portent est
    /// accepte dans tout greffe : la raison ne depend pas de la valeur. Une colonne vide dans RIG_DEV et sans raison ici n'est PAS declaree : pleine dans
    /// un autre greffe, elle arrete l'import en se nommant.</summary>
    public static ColonneEcartee[] Ecarter(string prefixe, params (string Raison, string Colonnes)[] groupes)
        => [.. groupes.SelectMany(g => g.Colonnes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(c => new ColonneEcartee(prefixe + c, g.Raison, ColonneEcartee.Toutes)))];
}
