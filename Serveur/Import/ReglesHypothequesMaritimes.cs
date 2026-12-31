namespace RigV3.Serveur.Import;

/// <summary>CE QUE LE PORTAIL DES SÛRETÉS MOBILIÈRES A DÉJÀ REÇU D'UNE HYPOTHÈQUE MARITIME (EDI-219) : l'état, sa date et le numéro du portail, que RIG v2 tient sur l'inscription. Une inscription sans état n'a pas
/// de ligne ; une inscription supprimée (« Historise ») n'est plus dans INSCRIPTION.</summary>
public sealed class ReglesHypothequesMaritimes : IReglesImport
{
    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables =>
    [
        ReglesPersonnes.Regle("rcs.EnvoiHypothequeMaritime", "INSCRIPTION (envois)", new OrigineV2("INSCRIPTION", "INEDT_ID_INSCR",
            [new("INEDT_ID_INSCR", "IdSurete"), new("INEDT_ETAT_TRAITEMENT", "Etat"), new("INEDT_DATE_TRAITEMENT", "TraiteLe"), new("INEDT_UUID", "Uuid", Conversion.VideEnNull)])
            { EstComplement = true, Filtre = "INEDT_ETAT_TRAITEMENT <> ''" }, ("IdSurete", null)),
    ];
}
