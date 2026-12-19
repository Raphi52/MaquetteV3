namespace RigV3.Serveur.Recopie;

/// <summary>
/// LES SCANNERS ET LES IMPRIMANTES D'EDITION DU GREFFE, RECOPIES TELS QUELS (lot 6 du plan-72560f4a, 19/12/2026 : la V3 vit sans la
/// base V2 du greffe). L'ecran « Parametres » (Serveur/Socle/EcransMain/EcritureActivationScanner.cs, EcritureDeclarationScanner.cs,
/// EcritureDeclarationImprimante.cs) les ecrit dans la base V3 SEULE (v2.SCANNER, v2.IMPRIMANTE_EDITION) ; il ecrivait jusque-la
/// les deux bases et refusait sans la base V2. Tant que la base RIG v2 du greffe existe, ses programmes les relisent : la numerisation
/// ne propose que les scanners ACTIVES (PROC_NUM\ETP_SCANNER_\OPE_SCANNER.cs:131-141), l'impression des editions ne connait que les
/// imprimantes d'IMPRIMANTE_EDITION. La recopie leur porte donc chaque changement de la V3 ; et elle fait remonter dans la V3 les
/// scanners que la numerisation de RIG v2 insere d'elle-meme (Composants_\Scanner.cs:26-36, CreateScanner, desactives).
///
/// Cles relues dans RIG_DEV (SQL-DEV\DEV) le 19/12/2026 : PK_SCANR_ID_SCANR (SCANR_ID_SCANR, identite : chaque base numerote sa ligne,
/// la correspondance les relie) et PK_IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE). Leur regle de TRANSFERT (la copie telle quelle dans
/// le schema v2) est celle des tables lues par la V3 (lot 5 du plan, Serveur/Recopie/ReglesLuesParLaV3.cs) : une table a une seule
/// regle de chaque sorte, celle-ci n'en declare donc aucune. Comme toute regle ajoutee, elle n'entre dans la recopie d'un greffe
/// qu'a sa prochaine mise en service (FichesRecopiees.ReglesEnServiceAsync), qui verifie que les deux tables sont suivies dans la V2.
/// </summary>
internal sealed class ReglesParametresGreffe : IReglesRecopie
{
    public const string Story = "SOC-PARAMETRES";

    public IEnumerable<RegleRecopie> Regles =>
    [
        RegleRecopie.TelleQuelle("SCANNER", Story, "scanner du greffe") with { ColonneNom = "SCANR_NOM" },
        RegleRecopie.TelleQuelle("IMPRIMANTE_EDITION", Story, "imprimante d'édition") with { ColonneNom = "IMPED_NOM_LOGIQUE" },
    ];
}
