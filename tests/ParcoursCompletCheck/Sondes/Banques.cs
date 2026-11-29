using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Gestion des banques » (PROC_GESTBANQ, Pont/EcranBanques.cs) : « Valider » le détail d'une banque de RIG v2 (OPE_BANQDETAIL.Valider,
/// OPE_BANQIDENTITE.DoVerifier, Banque.Sauve ; écriture : Serveur/Socle/EcransMain/EcritureBanques.cs) -- une banque créée (« Ajouter »)
/// puis modifiée, jouées par le pont (EnregistrerAsync) et relues par le pont (BanquesAsync) ; comparé à un SELECT de v2.BANQUE et aux
/// demandes closes « Création banque : … » et « Modification banque : … ». Le jumeau refusé : une seconde banque au même code (« Le code
/// saisi est déjà utilisé par une autre banque », OPE_BANQIDENTITE.cs:57).
///
/// LE JEU : la structure comptable commune (JeuComptable), qui ajoute aussi à v2.BANQUE les colonnes de RIG_DEV que la table du banc n'a
/// pas (BANQU_LIGNE_ADRESSE… : la lecture rendait 500 au 28/11/2026, « Invalid column name 'BANQU_LIGNE_ADRESSE' »). Lot 12 du plan
/// « RIG v3 complet, mesuré par le banc du parcours complet » (28/11/2026).
/// </summary>
public sealed class SondeBanques : ISondeEcran
{
    private const string CodeBanque = "S12BQ";

    public string Code => "PROC_GESTBANQ";

    public string? Jeu => JeuSonde.EnDeuxTemps(JeuComptable.Structure, JeuComptable.Donnees);

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(JeuComptable.Agent);
        var saisie = new BanqueSaisie(CodeBanque, "BANQUE DE LA SONDE 12", "3 rue de la Sonde", "Batiment C", "80000", "AMIENS", "512120", "", "", false, false, false);
        var cree = await EcranBanques.EnregistrerAsync(client, c.Greffe, null, saisie);
        if (!cree.Fait || cree.Ids is not [var texteId] || !int.TryParse(texteId, out var id))
            return new(false, false, $"Ajouter la banque {CodeBanque} : refusé « {cree.Message} »");
        var jumeau = await EcranBanques.EnregistrerAsync(client, c.Greffe, null, saisie with { Designation = "AUTRE BANQUE" });
        var modifiee = await EcranBanques.EnregistrerAsync(client, c.Greffe, id,
            saisie with { Designation = "BANQUE RENOMMEE PAR LA SONDE", ChequeTropPercu = true, MaquetteCheque = "LC_SONDE" });
        if (!modifiee.Fait) return new(false, false, $"Modifier la banque {CodeBanque} : refusé « {modifiee.Message} »");
        // « Valider » une seconde fois la même fiche, sans rien changer : RIG v2 la sauve et clôt une demande « Modification banque »
        // (OPE_BANQIDENTITE.cs:68-74, aucun test de changement). Refusée (« Aucune modification », message inventé), la sonde reste rouge.
        // fix-ok: mesuré le 29/11/2026, RIGV3_PARCOURS=PROC_GESTBANQ avant correction : « revalidée sans changement : refusé « Aucune
        // modification : rien n'est enregistré. » » (EcritureBanques.cs:135) ; 2 demandes au lieu de 3.
        var revalidee = await EcranBanques.EnregistrerAsync(client, c.Greffe, id,
            saisie with { Designation = "BANQUE RENOMMEE PAR LA SONDE", ChequeTropPercu = true, MaquetteCheque = "LC_SONDE" });

        var relues = await EcranBanques.BanquesAsync(client, c.Greffe);
        var lue = relues.Banques.FirstOrDefault(b => b.Code == CodeBanque);
        var nom = await c.Valeur($"SELECT BANQU_NOM FROM v2.BANQUE WHERE BANQU_ID_BANQU = {id}");
        var adresse = await c.Valeur($"SELECT CONCAT(BANQU_LIGNE_ADRESSE, '|', BANQU_SUITE_ADRESSE, '|', BANQU_CODE_POSTAL, '|', BANQU_LOCALITE_POSTALE) FROM v2.BANQUE WHERE BANQU_ID_BANQU = {id}");
        var lettre = await c.Valeur($"SELECT CONCAT(BANQU_POUR_LC, '|', BANQU_LC_MODELE, '|', BANQU_LC_COMPTEUR) FROM v2.BANQUE WHERE BANQU_ID_BANQU = {id}");
        var demandes = await c.Valeur($"SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'GESTBANQ' AND DMND_ETAT_DEMANDE = 'V' AND DMND_NOM IN ('Création banque : {CodeBanque}', 'Modification banque : {CodeBanque}')");
        var preuve = $"banque n°{id} relue par le pont : {(lue is null ? "absente" : $"{lue.Designation}, « {lue.Adresse.Replace('\n', '/')} », compte {lue.Compte}, lettre chèque {lue.MaquetteCheque} n°{lue.NumLettreCheque}")} ; " +
                     $"SELECT : « {nom} », {adresse}, {lettre}, {demandes} demande(s) ; même code refusé « {jumeau.Message} » ; " +
                     $"revalidée sans changement : {(revalidee.Fait ? "fait" : "refusé")} « {revalidee.Message} »";
        return relues.Mode == "serveur" && lue is { Designation: "BANQUE RENOMMEE PAR LA SONDE", Adresse: "3 rue de la Sonde\nBatiment C\n80000 AMIENS", Compte: "512120",
                                                    MaquetteCheque: "LC_SONDE", NumLettreCheque: "1", ChequeTropPercu: true }
               && nom == "BANQUE RENOMMEE PAR LA SONDE" && adresse == "3 rue de la Sonde|Batiment C|80000|AMIENS" && lettre == "1|LC_SONDE|1" && demandes == "3"
               && revalidee.Fait
               && !jumeau.Fait && jumeau.Message.StartsWith("Le code saisi est déjà utilisé", StringComparison.Ordinal)
            ? new(true, true, $"Ajouter puis modifier une banque fait (« {cree.Message} », « {modifiee.Message} ») : {preuve}")
            : new(true, false, $"Valider une banque rendu fait, mais relu faux : {preuve}");
    }
}
