namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// Les chambres des metiers, telles qu'un Kbis XML les nomme (RegistreDepot d'une declaration d'affectation du patrimoine deposee au repertoire des metiers) : code Infogreffe et libelle.
/// Nomenclature nationale, la meme pour tous les greffes : les 138 lignes « RM » de PARTENAIRE de RIG v2, lues le 24/12/2026 (RIG_DEV). Elle est ici parce que PARTENAIRE n'est pas reprise dans la V3
/// (modele-cible.tsv), alors que les 82 declarations deposees au repertoire des metiers du greffe 3801 portent un de ces codes.
/// </summary>
internal static class ChambresMetiers
{
    /// <summary>« codes : suite du libelle », apres « Chambre des Métiers et de l'Artisanat ».</summary>
    private const string Liste = """
        0101:de l'AIN;0201:de l'AISNE;0301:de l'ALLIER;0401:des ALPES DE HAUTE PROVENCE;0501:des HAUTES ALPES;0601:des ALPES MARITIMES;0701:de l'ARDECHE;0801:des ARDENNES;0901:de l'ARIEGE;1001:de l'AUBE;
        1101:de l'AUDE;1201:de l'AVEYRON;1301:des BOUCHES DU RHONE;1401:du CALVADOS;1501:du CANTAL;1601:de CHARENTE;1701:de CHARENTE MARITIME;1801:du CHER;1901:de CORREZE;2101:de COTE D'OR;
        2201,2202,2203:des COTES D'ARMOR;2301:de la CREUSE;2401:de DORDOGNE;2501:du DOUBS;2601,2602:de la DROME;2701:de l'EURE;2801:de l'EURE ET LOIR;2901,2902,2903,2904:du FINISTERE;
        2A01:de CORSE DU SUD;2B02:de HAUTE CORSE;3001,3002:du GARD;3101,3102:de HAUTE GARONNE;3201:du GERS;3301:de GIRONDE;3401,3402:de l'HERAULT;3501,3502,3503:d'ILLE ET VILAINE;3601:d'INDRE;
        3701:d'INDRE ET LOIRE;3801,3802:de l'ISERE;3901:du JURA;4001:des LANDES;4101:du LOIR ET CHER;4201,4202:de la LOIRE;4301:de la HAUTE LOIRE;4401:de la LOIRE ATLANTIQUE;4501:du LOIRET;4601:du LOT;
        4701:du LOT ET GARONNE;4801:de LOZERE;4901:du MAINE ET LOIRE;5001:de la MANCHE;5101:de la MARNE;5201:de HAUTE MARNE;5301:de MAYENNE;5401,5402,5403:de MEURTHE ET MOSELLE;5501,5502:de la MEUSE;
        5601,5602,5603,5604:du MORBIHAN;5701,5702,5703:de la MOSELLE;5801:de la NIEVRE;5901,5911,5912,5913,5914,5915:du NORD;6001:de l'OISE;6101:de l'ORNE;6201:du PAS DE CALAIS;6301:du PUY DE DOME;
        6401,6402:des PYRENEES ATLANTIQUES;6501:des HAUTE PYRENEES;6601:des PYRENEES ORIENTALES;6701:du BAS RHIN;6801,6802:du HAUT RHIN;6901:du RHONE;7001,7002,7003:de la HAUTE SAONE;7101:de SAONE ET LOIRE;
        7201:de la SARTHE;7301,7302:de SAVOIE;7401:de HAUTE SAVOIE;7501:de PARIS;7601,7602,7603:de SEINE MARITIME;7701:de SEINE ET MARNE;7702:du SUD SEINE ET MARNE;7801:des YVELINES;7901:des DEUX SEVRES;
        8001:de la SOMME;8101:du TARN;8201:du TARN ET GARONNE;8301:du VAR;8401:du VAUCLUSE;8501:de VENDEE;8601:de la VIENNE;8701:de HAUTE VIENNE;8801:des VOSGES;8901,8902:de l'YONNE;
        9001:du TERRITOIRE DE BELFORT;9101:de l'ESSONNE;9201:des HAUTS DE SEINE;9301:de SEINE ST DENIS;9401:du VAL DE MARNE;9501:du VAL D'OISE;9711,9712:de GUADELOUPE;9721:de MARTINIQUE;9731:de GUYANE;
        9741:de LA REUNION;9751:de ST PIERRE ET MIQUELON;9761:de MAYOTTE
        """;

    private static readonly Dictionary<string, string> Libelles = (from ligne in Liste.Split(';', StringSplitOptions.TrimEntries) let parties = ligne.Split(':') from code in parties[0].Split(',')
                                                                   select ("M" + code, "Chambre des Métiers et de l'Artisanat " + parties[1])).ToDictionary(c => c.Item1, c => c.Item2, StringComparer.OrdinalIgnoreCase);

    public static CodeKbis? Du(string code) => Libelles.TryGetValue(code.TrimEnd(), out var libelle) ? new CodeKbis(code, code.TrimEnd(), libelle, new LigneKbis([])) : null;
}
