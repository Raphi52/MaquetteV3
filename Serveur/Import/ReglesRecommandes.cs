namespace RigV3.Serveur.Import;

/// <summary>
/// LES LETTRES RECOMMANDEES (lot 24 du plan-ed72ac5b, 01/01/2027). Base/migrations/EDI-024_recommandes.sql ; explique : docs/reconstruction/modele-v3/echanges.md.
/// RIG v2 ecrit l'envoi d'une lettre (LETTRE_RECOMMANDEE) et son suivi (LRAR_INFOS) a deux endroits, relies par le numero : une lettre, une ligne.
///
/// Mesure sur RIG_DEV entier le 01/01/2027 (lecture seule) : 56 489 envois et 285 869 suivis, 428 lettres aux deux endroits ; 42 envois sans numero ;
/// Les numeros tapes a la main ont des espaces : 271 de ces lettres ne portent qu'un numero d'essai, sans rapport avec la lettre suivie de ce numero (leur edition est d'un autre mois).
/// 210 206 statuts de La Poste, tous d'une lettre suivie, 56 d'un code que la liste n'a pas.
/// </summary>
public sealed class ReglesRecommandes : IReglesImport
{
    private const string Envoi = "LETTRE_RECOMMANDEE", Suivi = "LRAR_INFOS";

    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => [.. Recommandes.Listes.Select(t => t.Regle()), Envois, Suivis, Statuts];

    private static ColonneReprise DuSuivi(string v2, string v3, string sql = "inf.{0}")
        => new("", v3, new Conversion("son suivi (LRAR_INFOS), par le numero", sql.Replace("{0}", "LRARI_" + v2, StringComparison.Ordinal)));

    private static TableImport Envois => ReglesPersonnes.Regle("edi.LettreRecommandee", Envoi, new OrigineV2(Envoi, "LTREC_ID_LTREC",
        [
            new("LTREC_ID_LTREC", "Id"), new("LTREC_NUM_RECOMMANDE", "Numero", new Conversion("sans les espaces qui l'aeraient", "NULLIF(REPLACE({0}, ' ', ''), '')")), new("LTREC_DATE", "DateEnvoi", Conversion.JourSeul),
            new("LTREC_AVEC_ACCUSE_RECEPTION", "EstAvecAccuse"), new("LTREC_TAUX_RECOMMANDATION", "TauxRecommandation"),
            new("LTREC_ID_ADRBS", "IdAdresse"), new("LTREC_ID_DSRCS", "IdDossier", Conversion.LUnOuLAutre(("DOSSIER_RCS", "LTREC_ID_DSRCS"), ("NON_INSCRIT", "LTREC_ID_NINSC"))),
            new("LTREC_ID_ACTRC", "IdAction"), new("LTREC_ID_DMND", "IdDemande"), new("LTREC_ID_DMNED", "IdEdition"), new("LTREC_ID_CLLCT", "IdCollection"),
            new("LTREC_CIVILITE", "Civilite"), new("LTREC_NOM", "Nom"), new("LTREC_PRENOM", "Prenom"), new("LTREC_DENOMINATION", "Denomination"), new("LTREC_COMPLEMENT_NOM", "ComplementNom"),
            new("LTREC_REFERENCES_1", "Reference1"), new("LTREC_REFERENCES_2", "Reference2"), new("LTREC_REFERENCES_3", "Reference3"),
            DuSuivi("TYPE", "TypeLettre"), DuSuivi("SLN_CITATION", "EstCitation", "ISNULL(inf.{0}, 0)"), DuSuivi("TYPE_DATE", "TypeRetour", "NULLIF(inf.{0}, '')"), DuSuivi("DATE_RECEPTION", "DateRetour"),
            DuSuivi("MODE_TRAITEMENT", "ModeTraitement"), DuSuivi("DATE_VALIDATION_RIG", "DateValidation"), DuSuivi("UTIL_MODIF", "ModifiePar"), DuSuivi("ID_ENVELOPPE", "IdEnveloppe"),
            DuSuivi("SMARTDATA", "Timbre"), DuSuivi("ID_PLI_CIP", "IdPliCip", "RTRIM(inf.{0})"), DuSuivi("NUM_LRAR_RENVOYE", "NumeroRenvoi"),
        ])
        {
            Jointure = "LEFT JOIN dbo.LRAR_INFOS AS inf ON inf.LRARI_NUM_LRAR = LTREC_NUM_RECOMMANDE",
            ColonnesEcartees =
            [
                new("LTREC_ID_NINSC", "le non-inscrit est le dossier de la lettre (IdDossier)", ColonneEcartee.Toutes),
                .. EcartsDeListe.Ecarter("LTREC_", ("la sous-adresse : elle est dans l'adresse (rcs.Adresse)", "ID_SSADR_X"), ("une lettre, et non un paquet : vrai partout, RIG v2 n'envoie rien d'autre", "LETTRE")),
            ],
        }, ("IdAdresse", "ADRESSE_BASE"), ("IdDossier", LienImport.SelonLaLigne), ("IdAction", null), ("IdDemande", null), ("IdEdition", "DEMANDE_EDITION"), ("TypeRetour", null));

    private static TableImport Suivis => ReglesPersonnes.Regle("edi.LettreRecommandee", Suivi, new OrigineV2(Suivi, "LRARI_NUM_LRAR",
        [
            new("LRARI_NUM_LRAR", "Numero"), new("LRARI_TYPE", "TypeLettre"), new("", "EstAvecAccuse", new Conversion("avec avis, sauf une lettre simple (LR)", "CAST(CASE WHEN LRARI_TYPE = 'LR' THEN 0 ELSE 1 END AS bit)")),
            new("LRARI_SLN_CITATION", "EstCitation", new Conversion("sans reponse : non", "ISNULL({0}, 0)")), new("LRARI_TYPE_DATE", "TypeRetour", Conversion.VideEnNull), new("LRARI_DATE_RECEPTION", "DateRetour"),
            new("LRARI_MODE_TRAITEMENT", "ModeTraitement"), new("LRARI_DATE_VALIDATION_RIG", "DateValidation"), new("LRARI_UTIL_MODIF", "ModifiePar"), new("LRARI_ID_ENVELOPPE", "IdEnveloppe"),
            new("LRARI_SMARTDATA", "Timbre"), new("LRARI_ID_PLI_CIP", "IdPliCip", new Conversion("sans les blancs qui la completent", "RTRIM({0})")), new("LRARI_NUM_LRAR_RENVOYE", "NumeroRenvoi"),
        ])
        {
            Reunions =
            [
                new("SELECT CAST(ltr.LTREC_NUM_RECOMMANDE AS nvarchar(50)), CAST(MIN(ltr.LTREC_ID_LTREC) AS nvarchar(50)) FROM dbo.LETTRE_RECOMMANDEE AS ltr " +
                    "JOIN dbo.LRAR_INFOS AS sui ON sui.LRARI_NUM_LRAR = ltr.LTREC_NUM_RECOMMANDE GROUP BY ltr.LTREC_NUM_RECOMMANDE", "la meme lettre, dont l'envoi est dans LETTRE_RECOMMANDEE") { TableV2Gardee = Envoi },
            ],
            ColonnesEcartees = EcartsDeListe.Ecarter("LRARI_", ("date d'avant le type de retour : RIG v2 l'a deja traduite en type et en date de reception",
                "DATE_RECEPTION_NPAI_X DATE_NON_RECLAMEE_X DATE_PAS_ENVOYE_X DATE_REFUSE_X")),
        }, ("TypeRetour", null));

    private static TableImport Statuts => ReglesPersonnes.Regle("edi.StatutRecommande", null, new OrigineV2("LRAR_DEMAT", "LRDMT_ID_LRDMT",
        [
            new("LRDMT_ID_LRDMT", "Id"), new("LRDMT_NUM_LRAR", "IdLettreRecommandee"), new("LRDMT_CODE_STATUT", "CodeStatut"), new("LRDMT_DATE_DEPOT", "DateDepot", Conversion.JourSeul),
            new("LRDMT_DATE_HEURE_CHANGEMENT_STATUT", "DateStatut"), new("LRDMT_SITE_CHANGEMENT_STATUT", "Site"), new("LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL", "EnregistreLe"),
            new("LRDMT_DATE_HEURE_CREA_RIG", "RecuLe"),
        ]) { ColonnesEcartees = EcartsDeListe.Ecarter("LRDMT_", ("1 partout : RIG v2 n'ecrit la ligne qu'une fois le statut traite", "ETAT_TRAITEMENT")) },
        ("IdLettreRecommandee", Suivi), ("CodeStatut", null));
}

/// <summary>Les cartes des recommandes : l'import, et la reecriture du SQL.</summary>
public static class Recommandes
{
    public const string Schema = "edi";

    public sealed record Table(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        /// <summary>Le schema de la table neuve, quand elle sert a plus que les editions (soc.CourrielEnvoye).</summary>
        public string Rangee { get; init; } = Recommandes.Schema;

        public override string Schema => Rangee;
    }

    private static readonly Table TypeRetour = new("PARAM_LRAR_INFOS", "TypeRetourRecommande", "PRMLI_CODE", [("PRMLI_CODE", "Code"), ("PRMLI_LIBELLE", "Libelle"), ("PRMLI_A_GERER", "EstAGerer")])
    {
        EstListe = true, HorsListe = new([new("LRAR_INFOS", "LRARI_TYPE_DATE", "LRARI_TYPE_DATE <> ''"), new("SUIVI_ENVELOPPE_CODE_STATUT", "SVECS_TYPE_DATE_RIG", "SVECS_TYPE_DATE_RIG <> ''")]),
    };

    private static readonly Table CodeStatut = new("SUIVI_ENVELOPPE_CODE_STATUT", "CodeStatutPoste", "SVECS_CODE_STATUT",
        [("SVECS_CODE_STATUT", "Code"), ("SVECS_DESCRIPTION_STATUT", "Libelle"), ("SVECS_TYPE_DATE_RIG", "TypeRetour")])
    {
        EstListe = true, Liens = ["TypeRetour"], Ecartees = EcartsDeListe.Ecarter("SVECS_", ("la famille d'un statut : lue au centre d'editions, pas au greffe", "FAMILLE_STATUT")), Conversions = new() { ["SVECS_TYPE_DATE_RIG"] = Conversion.VideEnNull },
        HorsListe = new([new("LRAR_DEMAT", "LRDMT_CODE_STATUT")])
        {
            // Une attestation de distribution l'ecrit (LrarPreuves.cs).
            Connus = [new("LIVCFM", "Courrier distribué", "la V3 l'ecrit a l'arrivee d'un avis de reception")],
        },
    };

    public static readonly Table[] Listes = [TypeRetour, CodeStatut];

    /// <summary>Le suivi d'une lettre : les lignes que LRAR_INFOS avait.</summary>
    private static readonly Table LeSuivi = new("LRAR_INFOS", "LettreRecommandee", "LRARI_NUM_LRAR",
    [
        ("LRARI_NUM_LRAR", "Numero"), ("LRARI_TYPE", "TypeLettre"), ("LRARI_SLN_CITATION", "EstCitation"), ("LRARI_TYPE_DATE", "TypeRetour"), ("LRARI_DATE_RECEPTION", "DateRetour"), ("LRARI_MODE_TRAITEMENT", "ModeTraitement"),
        ("LRARI_DATE_VALIDATION_RIG", "DateValidation"), ("LRARI_UTIL_MODIF", "ModifiePar"), ("LRARI_ID_ENVELOPPE", "IdEnveloppe"), ("LRARI_SMARTDATA", "Timbre"), ("LRARI_ID_PLI_CIP", "IdPliCip"),
        ("LRARI_NUM_LRAR_RENVOYE", "NumeroRenvoi"),
    ]) { Filtre = "f.TypeLettre IS NOT NULL" };

    private static readonly Table LEnvoi = new("LETTRE_RECOMMANDEE", "LettreRecommandee", "LTREC_ID_LTREC",
    [
        ("LTREC_ID_LTREC", "Id"), ("LTREC_NUM_RECOMMANDE", "Numero"), ("LTREC_DATE", "DateEnvoi"), ("LTREC_AVEC_ACCUSE_RECEPTION", "EstAvecAccuse"), ("LTREC_TAUX_RECOMMANDATION", "TauxRecommandation"),
        ("LTREC_ID_ADRBS", "IdAdresse"), ("LTREC_ID_DSRCS", "IdDossier"), ("LTREC_ID_ACTRC", "IdAction"), ("LTREC_ID_DMND", "IdDemande"), ("LTREC_ID_DMNED", "IdEdition"), ("LTREC_ID_CLLCT", "IdCollection"),
        ("LTREC_CIVILITE", "Civilite"), ("LTREC_NOM", "Nom"), ("LTREC_PRENOM", "Prenom"), ("LTREC_DENOMINATION", "Denomination"), ("LTREC_COMPLEMENT_NOM", "ComplementNom"),
        ("LTREC_REFERENCES_1", "Reference1"), ("LTREC_REFERENCES_2", "Reference2"), ("LTREC_REFERENCES_3", "Reference3"),
    ]) { Filtre = "f.DateEnvoi IS NOT NULL" };

    private static readonly Table Statut = new("LRAR_DEMAT", "StatutRecommande", "LRDMT_ID_LRDMT",
    [
        ("LRDMT_ID_LRDMT", "Id"), ("LRDMT_NUM_LRAR", "IdLettreRecommandee"), ("LRDMT_CODE_STATUT", "CodeStatut"), ("LRDMT_DATE_DEPOT", "DateDepot"), ("LRDMT_DATE_HEURE_CHANGEMENT_STATUT", "DateStatut"),
        ("LRDMT_SITE_CHANGEMENT_STATUT", "Site"), ("LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL", "EnregistreLe"), ("LRDMT_DATE_HEURE_CREA_RIG", "RecuLe"),
    ]) { Rendues = new() { ["LRDMT_NUM_LRAR"] = "(SELECT ltr.Numero FROM edi.LettreRecommandee AS ltr WHERE ltr.Id = f.IdLettreRecommandee)" } };

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Table[] Tables = [.. Listes, LeSuivi, LEnvoi, Statut];
}
