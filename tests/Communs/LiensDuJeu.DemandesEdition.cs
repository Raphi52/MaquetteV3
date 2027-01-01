namespace RigV3.Bancs;

/// <summary>
/// UNE DEMANDE D'EDITION, SA LIGNE COMMANDEE, SON DESTINATAIRE, DANS UN JEU (lot 34 du plan-ed72ac5b, 01/01/2027 ; EDI-042) : jeu.DemandeEditionV2 (DEMANDE_EDITION), jeu.LigneEditionV2 (LIGNE_EDITION) et
/// jeu.InfoDestinataireV2 (INFO_DESTINATAIRE), sous les noms, les types et l'ordre de colonnes de RIG v2, a lire comme a ecrire. Une valeur que le jeu ne dit pas prend celle de RIG v2 ; une colonne que la V3
/// n'a pas reprise se lit comme RIG v2 la laisse et s'ecrit sans effet. Une demande que le jeu n'a pas posee entre vide, si sa cle est tenue.
/// Ses courriels et son suivi (EDI-043) : jeu.CourrielPrepareV2 (DEMANDE_EDITION_EMAIL), jeu.RenvoiCourrielV2 (DEMANDE_EDITION_EMAIL_RETRY), jeu.CourrielDemandeV2 (DEMANDE_EMAIL) et jeu.EvenementEditionV2
/// (DEMANDE_EDITION_HISTO). Les courriels ont une seule table dans la V3 : leurs numeros s'y suivent.
/// </summary>
internal static partial class LiensDuJeu
{
    // Chaque colonne : « nom V2 sans prefixe | type V2 | colonne V3 | valeur quand le jeu ne dit rien » ; sans colonne V3, la valeur qu'elle rend.
    private static readonly (string V2, string V3, string Prefixe, string Vue, string[] Colonnes)[] DesEditions =
    [
        ("DEMANDE_EDITION", "Edition", "DMNED_", "DemandeEditionV2",
        [
            "ID_DMNED|int|Id|", "CODE_ENTITE_SOURCE|varchar(16)|EntiteSource|", "VALEUR_ID_SOURCE|varchar(40)|ValeurSource|", "CODE_ENTITE_DESTINATAIRE|varchar(16)|EntiteDestinataire|",
            "VALEUR_ID_DESTINATAIRE|varchar(40)|ValeurDestinataire|", "NUM_DOCUMENT_EDITION|varchar(40)|NumeroDocument|", "NUM_DOCUMENT_FLUX|varchar(40)|NumeroDonnees|", "ID_DMND|int|IdDemande|",
            "ID_DMNED_REEDITEE|int|IdEditionRefaite|", "IMPRIMANTE|varchar(255)|NomImprimante|", "TYPE_DESTINATAIRE|varchar(10)|TypeDestinataire|", "MEDIA|varchar(10)||'IMPR'",
            "LOT|varchar(255)|NomFile|", "ETAT_EMISSION|varchar(5)||'N'", "TYPE_DOCUMENT|varchar(15)|TypeDocument|", "PHASE_TRAITEMENT|varchar(10)|Etat|'I'", "NUM_GROUPE|varchar(40)|NumeroGroupe|",
            "NUM_ORDRE_GROUPE|int|OrdreGroupe|", "UTILISATEUR|varchar(32)|CreePar|''", "DATE_PRE_EMISSION|datetime|PreEmiseLe|", "DATE_PRE_GENERATION|datetime|PreGenereeLe|",
            "NOMBRE_EXEMPLAIRE|smallint|NombreExemplaires|1", "DESIGNATION_DESTINATAIRE|varchar(255)|NomDestinataire|", "BLOC_ADRESSE_DESTINATAIRE|varchar(max)|BlocAdresse|",
            "ADRESSE_MAIL_DESTINATAIRE|varchar(1000)|CourrielDestinataire|", "IMPRESSION|bit|EstImprimee|1", "PAPIER_TRAME|bit||0", "TYPE_PAPIER|varchar(10)|TypePapier|",
            "AGRAFAGE|bit|EstAgrafee|0", "RECTO_VERSO|bit|EstRectoVerso|0", "TYPE_GENERATION|varchar(32)|TypeGeneration|''", "PARAMETRE_GENERATION|varchar(max)|Parametres|",
            "TRI_EDITION|varchar(32)||NULL", "AFF_AVANT_IMPRESSION|bit|EstAfficheeAvantImpression|0", "INTERLOCUTEUR|varchar(32)||f.CreePar", "LIBELLE_DOCUMENT|varchar(255)|LibelleDocument|''",
            "LIBELLE_ERREUR|varchar(255)||NULL", "NB_TENTATIVES|tinyint||NULL", "GROUPAGE_AUTOMATIQUE|bit|EstGroupeeAutomatiquement|1", "DATE_CREATION|datetime|CreeLe|", "RESUME|bit|EstResume|0",
            "NUM_LRAR|varchar(13)|NumeroRecommande|", "READ_ONLY|bit|EstLectureSeule|0", "LES_NUMEROS|varchar(255)|Numeros|", "PARAMETRAGE_COPIE_CONFORME|varchar(50)|CopieConforme|",
            "CODE_MAQUETTE|varchar(40)|CodeMaquette|", "CODE_PROCESSUS|varchar(40)|CodeProcessus|", "BATCH_POST_EDITION|varchar(80)|TraitementSuivant|",
            "ENVOI_PAR_MAIL|bit|EstEnvoyeeParCourriel|0", "EMAIL_TYPE|varchar(40)|TypeCourriel|", "EMAIL_SUJET|varchar(200)|SujetCourriel|", "EMAIL_CORPS|varchar(4000)|CorpsCourriel|",
            "ID_EMAIL_ENVOYE|int|IdCourriel|", "ID_DSRCS|int||NULL", "HAS_NUMLRAR|bit||0", "IS_NON_SUPPRESSIBLE|bit|EstNonSupprimable|0", "HAS_NUMLR|bit||0",
            "REFERENCE_DESTINATAIRE|varchar(max)|ReferenceDestinataire|", "LIBELLE_SOURCE|varchar(max)|LibelleSource|", "MASQUER_COFFRE_FORT|bit||0",
            "MAIL_ENVOYE_VALIDATION|bit|EstCourrielALaValidation|0", "ENVOI_AU_COFFRE|bit|EstEnvoyeeAuCoffre|0", "NOM_COFFRE_FORT|varchar(max)|NomCoffre|",
            "CODE_CFECP|varchar(50)|CodePieceCoffre|", "OBSERVATION|varchar(max)|Observation|", "ID_INFDS|int|IdDestinataire|", "ID_LGEDT|int|IdLigneEdition|", "ID_DETD_X|int||NULL",
            "TRIBUNAL_DIGITAL_NATURE_DOC|varchar(50)|NatureTribunalDigital|", "PLIEUSE_DATE_IMPRESSION|datetime|ImprimeeLe|", "PLIEUSE_DATE_AFFRANCHISSEMENT|datetime|AffranchieLe|",
            "PLIEUSE_DATE_REMISE|datetime|RemiseLe|", "NATURE_EDITION|varchar(32)|NatureEdition|", "MODE_ENVOI|int|ModeEnvoi|"
        ]),
        ("INFO_DESTINATAIRE", "DestinataireEdition", "INFDS_", "InfoDestinataireV2",
        [
            "ID_TRTED|int|IdImpression|", "ID_SSADR_X|int||NULL", "ID_ADRBS|int|IdAdresse|", "TRANSMISSION|varchar(3)|Transmission|''", "TELEADRESSE|varchar(512)||NULL",
            "DATE_EN_TETE|datetime|DateEnTete|", "CIVILITE|varchar(7)|Civilite|", "NOM_DESTINATAIRE|varchar(255)|Nom|", "COMPLEMENT_NOM|varchar(50)|ComplementNom|",
            "QUALIF_PROFESSION|varchar(5)||NULL", "REFERENCES_CLIENT|varchar(100)|ReferencesClient|", "ALATTENTION|varchar(100)|Attention|", "FORMAT_NON_STRUCTURE|bit|EstAdresseLibre|0",
            "BLOC_ADRESSE|varchar(800)|BlocAdresse|", "NUMERO_VOIE|varchar(7)|NumeroVoie|", "COMPLEMENT_NO|varchar(7)|ComplementNumero|", "TYPE_VOIE|varchar(3)|TypeVoie|",
            "NOM_VOIE|varchar(35)|NomVoie|", "COMPLEMENT_1|varchar(35)||NULL", "COMPLEMENT_2|varchar(70)||NULL", "BOITE_POSTALE|varchar(7)|BoitePostale|", "CODE_POSTAL|varchar(9)|CodePostal|",
            "LOCALITE_POSTALE|varchar(35)|Localite|", "CEDEX|varchar(3)|Cedex|", "DIVISION_TERRITOR|varchar(9)||NULL", "PAYS|varchar(3)|Pays|", "CLIENT|bit|EstClient|1",
            "TRI_DIFFERE|varchar(50)|TriDiffere|", "NUM_ORDRE|int||NULL", "LOT_PRET|bit|EstPret|0", "LOT_TRANSMIS|bit|EstTransmis|0", "ID_INFDS|int|Id|", "ID_CLIEN|int|IdClient|",
            "TYPE_ADRESSE|varchar(1)|TypeAdresse|", "MODE_ENVOI|int|ModeEnvoi|"
        ]),
        ("LIGNE_EDITION", "LigneEdition", "LGEDT_", "LigneEditionV2",
        [
            "ID_DMND|int|IdDemande|", "ID_INFDS|int|IdDestinataire|", "ID_DEST|int||NULL", "ID_UTLST|int|IdCompte|", "REGLE_DESTINATAIRE|varchar(10)|RegleDestinataire|",
            "CODE_MODELE_DOC|varchar(50)|CodeModele|''", "ARTICLE|varchar(15)||NULL", "TRANSMISSION|varchar(20)|Transmission|''", "DESTINATION_PHYSIQUE|varchar(50)|Destination|",
            "NUM_ORDRE|smallint|Ordre|0", "NOMBRE|smallint|NombreExemplaires|0", "DIFFERE|bit|EstDifferee|0", "TRAITEE|bit||0", "RETENTION|bit||0", "MODE_REPORTE|varchar(35)||NULL",
            "PERSONNALISATION|varchar(max)|Personnalisation|", "HORS_EDITION_MQT|bit||0", "EN_COURS|bit||0", "A_EDITER|bit|EstAEditer|0", "A_TRANSMETTRE|bit||0", "FICHIER_SOURCE|bit||0",
            "EMPLACEMENT|varchar(max)||NULL", "EMPLACEMENT_MAQUETTE|varchar(max)||NULL", "TENTATIVE|tinyint||NULL", "ETAT_EDT|varchar(1)|EtatEdition|", "ETAT_TRS|varchar(1)|EtatTransmission|",
            "DATE_EDT|datetime|EditeeLe|", "DATE_TRANSMISSION|datetime|TransmiseLe|", "INFO_DIAGNOSTIQUE|varchar(max)|Diagnostic|", "NUM_DIAGNOSTIQUE|int|NumeroDiagnostic|",
            "VOIE_BAC_TRS|varchar(1)||NULL", "SIGNATURE|varchar(255)||NULL", "SCEAU|varchar(255)|Sceau|", "MENTION|varchar(255)||NULL", "MENTION_CERTIF|varchar(255)||NULL",
            "TRI_EDITION_DIFFEREE|varchar(32)||NULL", "RUPTURE_TRI_DIFFEREE|tinyint||NULL", "NOMBRE_MODIF|bit|EstNombreModifiable|0", "WORD_VISIBLE|bit|EstWordVisible|0",
            "AXE_5|varchar(12)||NULL", "ETAT|varchar(1)|EstPrete|'1'", "ID_LGEDT|int|Id|", "RECTO_VERSO|bit|EstRectoVerso|0", "ID_EMAILENV|int|IdCourriel|", "EMAIL_TYPE|varchar(40)|TypeCourriel|",
            "ID_GED|int||NULL", "TYPE_FICHIER|int||NULL", "IMP_BAC|varchar(10)|Bac|", "CERTIFICAT_ELECTRONIQUE|bit|EstCertifiee|0", "EST_PDF|bit|EstPdf|0", "DATE_ARCHIVAGE|datetime||NULL",
            "SESSIONID|int||NULL", "NUM_GED_DONNEES|varchar(40)||NULL", "NUM_GED_DOCUMENT|varchar(40)|NumeroDocument|", "NOM_FILE_DIFFEREE|varchar(80)|NomFile|", "IMPRIMER|bit|EstImprimee|1",
            "TEXTE_PARAMETRE|varchar(max)|Parametres|", "ID_LGEDT_ORIGINALE|int||NULL", "NON_SUPPRESSIBLE|bit|EstNonSupprimable|0", "NON_MODIFIABLE|bit|EstNonModifiable|0",
            "VIDIGED_DONNEES_GUID|uniqueidentifier||NULL", "VIDIGED_DOCUMENT_GUID|uniqueidentifier|GuidDocument|", "VIDIGED_DONNEES_DATE|datetime||NULL", "VIDIGED_DOCUMENT_DATE|datetime||NULL",
            "BASE_VIDIGED_DOCUMENT|varchar(50)||NULL", "PLIEUSE_DATE_IMPRESSION|datetime|ImprimeeLe|", "PLIEUSE_DATE_AFFRANCHISSEMENT|datetime|AffranchieLe|",
            "PLIEUSE_DATE_REMISE|datetime|RemiseLe|", "PLIEUSE_PRIX_AFFRANCHISSEMENT|money|PrixAffranchissement|", "PLIEUSE_POIDS|int|Poids|", "PLIEUSE_NB_FEUILLE|int|NombreFeuilles|"
        ]),
    ];

    // Une table neuve que d'autres partagent : ce qui y est a elle (Filtre), et ce que ses lignes portent toutes (Fixes).
    private static readonly (string V2, string V3, string Prefixe, string Vue, string[] Colonnes, string Schema, string Filtre, (string V3, string Valeur)[] Fixes)[] LesDemandesEdition =
    [
        .. DesEditions.Select(t => (t.V2, t.V3, t.Prefixe, t.Vue, t.Colonnes, "edi", "f.Id IS NOT NULL", Array.Empty<(string, string)>())),
        ("DEMANDE_EDITION_EMAIL", "CourrielEnvoye", "DMEEE_", "CourrielPrepareV2",
        [
            "ID_DMEEE|int|Id|", "ID_DMNED|int|IdEdition|", "TYPE|varchar(40)|TypeModele|", "SUJET|varchar(200)|Sujet|", "CORPS|varchar(4000)|Corps|", "FROM|varchar(200)|Expediteur|", "COPY_TO|varchar(max)|Copie|",
            "CORPS_HTML|bit|CorpsHtml|0", "TO|varchar(max)|Destinataires|", "DATE_CREATION|datetime|PrepareLe|", "DATE_ENVOI|datetime|DateEnvoi|", "ERREUR|varchar(1000)|Erreur|", "RETRY|int|NombreRelances|",
            "DATE_RETRY|datetime|RelanceLe|", "IS_ENVOI_MAIL_FORMAT_ORIGINE|bit||0", "DATE_ANNULATION|datetime|AnnuleLe|", "AUTEUR_ANNULATION|varchar(50)|AnnulePar|"
        ], "soc", "f.IdEdition IS NOT NULL", []),
        ("DEMANDE_EDITION_EMAIL_RETRY", "TraceEnvoi", "DMEER_", "RenvoiCourrielV2",
        [
            "ID_DMEER|int|Id|", "ID_DMEEE|int|IdCourriel|", "EMAIL|varchar(128)|Destinataires|", "ERREUR|varchar(max)|ErreurMessage|", "DATE_CREATION|datetime|DateCreation|SYSDATETIME()",
            "DATE_ENVOI|datetime|EnvoyeLe|", "IS_A_RENVOYER|bit|EstARenvoyer|"
        ], "soc", "f.TableV2 IS NOT NULL", [("Suivi", "NEWID()"), ("Application", "N'RIG v2'"), ("Etape", "N'RELANCE'"), ("TableV2", "N'DEMANDE_EDITION_EMAIL_RETRY'")]),
        ("DEMANDE_EMAIL", "CourrielEnvoye", "DMNEE_", "CourrielDemandeV2",
        [
            "ID_DMNEE|int|Id|", "ID_DMND|int|IdDemande|", "TYPE|varchar(40)|TypeModele|", "SUJET|varchar(200)|Sujet|", "CORPS|varchar(4000)|Corps|", "CORPS_HTML|bit|CorpsHtml|0", "TO|varchar(max)|Destinataires|",
            "DATE_ENVOI|datetime|DateEnvoi|"
        ], "soc", "f.IdDemande IS NOT NULL", []),
        ("DEMANDE_EDITION_HISTO", "EditionSuivi", "DMNEH_", "EvenementEditionV2",
            ["ID_DMNEH|int|Id|", "ID_DMNED|int|IdEdition|", "SUJET|varchar(200)|Libelle|", "IMPRIME|bit|EstImprimee|0", "DATE_CREATION|datetime|SurvenuLe|SYSDATETIME()"],
            "edi", "f.Nature = N'Evenement'", [("Nature", "N'Evenement'")]),
    ];

    private static IEnumerable<string> DemandesEditionSousNomsV2()
    {
        foreach (var (v2, v3, prefixe, vue, lignes, schema, filtre, fixes) in LesDemandesEdition)
        {
            var colonnes = lignes.Select(l => l.Split('|')).Select(c => (V2: prefixe + c[0], Type: c[1], V3: c[2], Valeur: c[3])).ToArray();
            var cle = colonnes.Single(c => c.V3 == "Id").V2;
            string Lue((string V2, string Type, string V3, string Valeur) c) => c.V3 switch
            {
                "" => $"CAST({c.Valeur} AS {c.Type}) AS {c.V2}",
                "Id" => $"f.Id + 0 AS {c.V2}",
                "IdCompte" => $"ISNULL((SELECT a.IdV2 FROM soc.Compte AS a WHERE a.Id = f.IdCompte), f.IdCompte) AS {c.V2}",
                _ => $"CAST(f.{c.V3} AS {c.Type}) AS {c.V2}",
            };
            string Ecrite((string V2, string Type, string V3, string Valeur) c) => c.V3 switch
            {
                "IdCompte" => $"ISNULL((SELECT MIN(a.Id) FROM soc.Compte AS a WHERE a.IdV2 = i.{c.V2}), i.{c.V2})",
                "EstPrete" => $"CASE WHEN ISNULL(i.{c.V2}, '1') = '1' THEN 1 ELSE 0 END",
                _ => c.Valeur.Length == 0 ? $"i.{c.V2}" : $"ISNULL(i.{c.V2}, {c.Valeur})",
            };
            var reprises = colonnes.Where(c => c.V3 is not ("" or "Id")).Select(c => (c.V3, Ecrite(c))).ToArray();
            var demande = !colonnes.Any(c => c.V3 == "IdDemande") ? "" : $"""
                IF OBJECT_ID(N'jeu.Demande') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.foreign_keys AS k WHERE k.name = N'FK_{v3}_Demande' AND k.is_disabled = 0)
                    INSERT INTO jeu.Demande (Id) SELECT DISTINCT i.{prefixe}ID_DMND FROM inserted AS i WHERE i.{prefixe}ID_DMND IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Demande AS d WHERE d.Id = i.{prefixe}ID_DMND);
                """;
            yield return VueEdition(vue, string.Join(", ", colonnes.Select(Lue)), v3, filtre, schema);
            yield return Declencheur("Poser" + vue, vue, "INSERT", demande + NumeroterPuisPoser(v3, cle, Noms([.. reprises, .. fixes]), Valeurs([.. reprises, .. fixes]), schema));
            yield return Declencheur("Corriger" + vue, vue, "UPDATE", $"{demande} UPDATE f SET {Corriges(reprises)} FROM {schema}.{v3} AS f JOIN inserted AS i ON i.{cle} = f.Id;");
            yield return Declencheur("Retirer" + vue, vue, "DELETE", $"DELETE FROM {schema}.{v3} WHERE Id IN (SELECT {cle} FROM deleted);");
        }
    }
}
