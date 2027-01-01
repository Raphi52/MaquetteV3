namespace RigV3.Bancs;

/// <summary>
/// UNE LETTRE RECOMMANDEE, SON SUIVI, LES STATUTS DE LA POSTE, DANS UN JEU (lot 24 du plan-ed72ac5b, 01/01/2027 ; EDI-024) : jeu.EnvoiRecommandeV2 (LETTRE_RECOMMANDEE), jeu.LettreSuivieV2 (LRAR_INFOS) et
/// jeu.StatutRecommandeV2 (LRAR_DEMAT), sous les noms, les types et l'ordre de colonnes de RIG v2, a lire comme a ecrire : un banc compare les deux mondes colonne par colonne. Les trois sont la meme lettre
/// d'edi.LettreRecommandee, reconnue a son numero : son envoi se pose avant son suivi, et son suivi avant ses statuts. Un code que sa liste n'a pas y entre inactif.
/// </summary>
internal static partial class LiensDuJeu
{
    private static (string V2, string Vue)[] LesRecommandes => [("v2.LRAR_INFOS", "jeu.LettreSuivieV2"), ("v2.LRAR_DEMAT", "jeu.StatutRecommandeV2"), ("v2.LETTRE_RECOMMANDEE", "jeu.EnvoiRecommandeV2")];

    private static string VueRecommande(string vue, string colonnes, string source, string filtre)
        => $"IF OBJECT_ID(N'edi.LettreRecommandee') IS NOT NULL AND OBJECT_ID(N'jeu.{vue}') IS NULL EXEC (N'{Echappe($"CREATE VIEW jeu.{vue} AS SELECT {colonnes} FROM (SELECT 1 AS u) AS u LEFT JOIN {source} ON 1 = 1 WHERE {filtre}")}');";

    private static string CodesRecommandes(string liste, string colonne)
        => $"INSERT INTO edi.{liste} (Code, Libelle, EstActif) SELECT DISTINCT i.{colonne}, i.{colonne}, 0 FROM inserted AS i WHERE i.{colonne} <> '' AND NOT EXISTS (SELECT 1 FROM edi.{liste} AS c WHERE c.Code = i.{colonne});";

    private static readonly (string V2, string V3)[] Suivi =
    [
        ("LRARI_TYPE", "TypeLettre"), ("LRARI_DATE_RECEPTION", "DateRetour"), ("NULLIF(i.LRARI_TYPE_DATE, '')", "TypeRetour"), ("ISNULL(i.LRARI_SLN_CITATION, 0)", "EstCitation"), ("LRARI_ID_ENVELOPPE", "IdEnveloppe"),
        ("LRARI_SMARTDATA", "Timbre"), ("RTRIM(i.LRARI_ID_PLI_CIP)", "IdPliCip"), ("LRARI_MODE_TRAITEMENT", "ModeTraitement"), ("LRARI_DATE_VALIDATION_RIG", "DateValidation"), ("LRARI_UTIL_MODIF", "ModifiePar"),
        ("LRARI_NUM_LRAR_RENVOYE", "NumeroRenvoi"),
    ];

    private static string DuJeu(string v2) => v2.Contains('(') ? v2 : "i." + v2;

    private static string[] RecommandesSousNomsV2()
    {
        var corriger = $"UPDATE l SET {string.Join(", ", Suivi.Select(c => $"{c.V3} = {DuJeu(c.V2)}"))} FROM edi.LettreRecommandee AS l JOIN inserted AS i ON i.LRARI_NUM_LRAR = l.Numero";
        const string envoi = "DateEnvoi, EstAvecAccuse, TauxRecommandation, IdAdresse, IdDossier, IdAction, IdDemande, IdEdition, IdCollection, Civilite, Nom, Prenom, Denomination, ComplementNom, Reference1, Reference2, Reference3";
        return
        [
            VueRecommande("LettreSuivieV2", """
                CAST(f.Numero AS varchar(13)) AS LRARI_NUM_LRAR, CAST(f.DateRetour AS datetime) AS LRARI_DATE_RECEPTION, CAST(f.TypeLettre AS varchar(15)) AS LRARI_TYPE, CAST(NULL AS datetime) AS LRARI_DATE_RECEPTION_NPAI_X,
                CAST(NULL AS datetime) AS LRARI_DATE_NON_RECLAMEE_X, CAST(NULL AS datetime) AS LRARI_DATE_PAS_ENVOYE_X, CAST(NULL AS datetime) AS LRARI_DATE_REFUSE_X, CAST(f.TypeRetour AS varchar(20)) AS LRARI_TYPE_DATE,
                f.EstCitation AS LRARI_SLN_CITATION, f.IdEnveloppe AS LRARI_ID_ENVELOPPE, CAST(f.Timbre AS varchar(80)) AS LRARI_SMARTDATA, CAST(f.IdPliCip AS char(14)) AS LRARI_ID_PLI_CIP,
                CAST(f.ModeTraitement AS varchar(40)) AS LRARI_MODE_TRAITEMENT, CAST(f.DateValidation AS datetime) AS LRARI_DATE_VALIDATION_RIG, CAST(f.ModifiePar AS varchar(max)) AS LRARI_UTIL_MODIF,
                CAST(f.NumeroRenvoi AS varchar(13)) AS LRARI_NUM_LRAR_RENVOYE
                """, "edi.LettreRecommandee AS f", "f.TypeLettre IS NOT NULL"),
            Declencheur("PoserLettreSuivieV2", "LettreSuivieV2", "INSERT", $"""
                {CodesRecommandes("TypeRetourRecommande", "LRARI_TYPE_DATE")}
                {corriger} WHERE l.TypeLettre IS NULL AND l.Id = (SELECT MIN(x.Id) FROM edi.LettreRecommandee AS x WHERE x.Numero = l.Numero);
                INSERT INTO edi.LettreRecommandee (Numero, EstAvecAccuse, {string.Join(", ", Suivi.Select(c => c.V3))})
                SELECT i.LRARI_NUM_LRAR, CASE WHEN i.LRARI_TYPE = 'LR' THEN 0 ELSE 1 END, {string.Join(", ", Suivi.Select(c => DuJeu(c.V2)))} FROM inserted AS i
                WHERE NOT EXISTS (SELECT 1 FROM edi.LettreRecommandee AS x WHERE x.Numero = i.LRARI_NUM_LRAR AND x.TypeLettre IS NOT NULL);
                """),
            Declencheur("CorrigerLettreSuivieV2", "LettreSuivieV2", "UPDATE", $"{CodesRecommandes("TypeRetourRecommande", "LRARI_TYPE_DATE")} {corriger} WHERE l.TypeLettre IS NOT NULL;"),
            // Son envoi, s'il en a un, reste.
            Declencheur("RetirerLettreSuivieV2", "LettreSuivieV2", "DELETE", """
                DELETE s FROM edi.StatutRecommande AS s JOIN edi.LettreRecommandee AS l ON l.Id = s.IdLettreRecommandee JOIN deleted AS d ON d.LRARI_NUM_LRAR = l.Numero WHERE l.TypeLettre IS NOT NULL;
                UPDATE l SET TypeLettre = NULL, TypeRetour = NULL, DateRetour = NULL, IdEnveloppe = NULL FROM edi.LettreRecommandee AS l JOIN deleted AS d ON d.LRARI_NUM_LRAR = l.Numero WHERE l.TypeLettre IS NOT NULL AND l.DateEnvoi IS NOT NULL;
                DELETE l FROM edi.LettreRecommandee AS l JOIN deleted AS d ON d.LRARI_NUM_LRAR = l.Numero WHERE l.TypeLettre IS NOT NULL;
                """),

            VueRecommande("StatutRecommandeV2", """
                f.Id + 0 AS LRDMT_ID_LRDMT, CAST(f.DateDepot AS datetime) AS LRDMT_DATE_DEPOT, CAST(f.CodeStatut AS varchar(40)) AS LRDMT_CODE_STATUT, CAST(f.DateStatut AS datetime) AS LRDMT_DATE_HEURE_CHANGEMENT_STATUT,
                CAST(f.Site AS varchar(30)) AS LRDMT_SITE_CHANGEMENT_STATUT, CAST(f.EnregistreLe AS datetime) AS LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL, CAST(f.RecuLe AS datetime) AS LRDMT_DATE_HEURE_CREA_RIG,
                1 AS LRDMT_ETAT_TRAITEMENT, CAST(NULL AS datetime) AS LRDMT_DATE_TRAITEMENT, CAST(NULL AS varchar(max)) AS LRDMT_LIBELLE_ERREUR,
                CAST((SELECT l.Numero FROM edi.LettreRecommandee AS l WHERE l.Id = f.IdLettreRecommandee) AS varchar(13)) AS LRDMT_NUM_LRAR
                """, "edi.StatutRecommande AS f", "f.Id IS NOT NULL"),
            Declencheur("PoserStatutRecommandeV2", "StatutRecommandeV2", "INSERT", $"""
                IF EXISTS (SELECT 1 FROM inserted AS i WHERE NOT EXISTS (SELECT 1 FROM edi.LettreRecommandee AS l WHERE l.Numero = i.LRDMT_NUM_LRAR AND l.TypeLettre IS NOT NULL))
                    THROW 51000, N'jeu.StatutRecommandeV2 : la lettre se pose avant ses statuts', 1;
                {CodesRecommandes("CodeStatutPoste", "LRDMT_CODE_STATUT")}
                INSERT INTO edi.StatutRecommande (IdLettreRecommandee, CodeStatut, DateDepot, DateStatut, Site, EnregistreLe, RecuLe)
                SELECT l.Id, i.LRDMT_CODE_STATUT, i.LRDMT_DATE_DEPOT, i.LRDMT_DATE_HEURE_CHANGEMENT_STATUT, i.LRDMT_SITE_CHANGEMENT_STATUT, i.LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL, i.LRDMT_DATE_HEURE_CREA_RIG
                FROM inserted AS i JOIN edi.LettreRecommandee AS l ON l.Numero = i.LRDMT_NUM_LRAR AND l.TypeLettre IS NOT NULL ORDER BY i.LRDMT_ID_LRDMT;
                """),
            Declencheur("RetirerStatutRecommandeV2", "StatutRecommandeV2", "DELETE", "DELETE FROM edi.StatutRecommande WHERE Id IN (SELECT LRDMT_ID_LRDMT FROM deleted);"),

            // Le dossier d'un non-inscrit se lit sous son numero V2, comme RIG v2 l'ecrit.
            VueRecommande("EnvoiRecommandeV2", """
                f.Id + 0 AS LTREC_ID_LTREC, f.DateEnvoi AS LTREC_DATE, CAST(f.Numero AS varchar(20)) AS LTREC_NUM_RECOMMANDE, CAST(1 AS bit) AS LTREC_LETTRE, f.EstAvecAccuse AS LTREC_AVEC_ACCUSE_RECEPTION,
                f.TauxRecommandation AS LTREC_TAUX_RECOMMANDATION, f.IdAdresse AS LTREC_ID_ADRBS, CASE WHEN n.NumeroNonInscrit IS NULL THEN f.IdDossier END AS LTREC_ID_DSRCS, n.NumeroNonInscrit AS LTREC_ID_NINSC,
                f.IdAction AS LTREC_ID_ACTRC, f.IdDemande AS LTREC_ID_DMND, f.IdEdition AS LTREC_ID_DMNED, f.IdCollection AS LTREC_ID_CLLCT, f.Civilite AS LTREC_CIVILITE, f.Nom AS LTREC_NOM, f.Prenom AS LTREC_PRENOM,
                f.Denomination AS LTREC_DENOMINATION, f.ComplementNom AS LTREC_COMPLEMENT_NOM, f.Reference1 AS LTREC_REFERENCES_1, f.Reference2 AS LTREC_REFERENCES_2, f.Reference3 AS LTREC_REFERENCES_3
                """, "(edi.LettreRecommandee AS f LEFT JOIN rcs.Dossier AS n ON n.Id = f.IdDossier)", "f.DateEnvoi IS NOT NULL"),
            Declencheur("PoserEnvoiRecommandeV2", "EnvoiRecommandeV2", "INSERT", $"""
                IF EXISTS (SELECT 1 FROM inserted AS i JOIN edi.LettreRecommandee AS l ON l.Numero = REPLACE(i.LTREC_NUM_RECOMMANDE, ' ', '') WHERE l.TypeLettre IS NOT NULL AND l.DateEnvoi IS NULL)
                    THROW 51000, N'jeu.EnvoiRecommandeV2 : l''envoi d''une lettre se pose avant son suivi', 1;
                DECLARE @n int = (SELECT ISNULL(MAX(Id), 0) FROM edi.LettreRecommandee);
                SELECT * INTO #lEnvoi FROM inserted;
                UPDATE #lEnvoi SET @n = LTREC_ID_LTREC = @n + 1 WHERE LTREC_ID_LTREC IS NULL;
                SET IDENTITY_INSERT edi.LettreRecommandee ON;
                INSERT INTO edi.LettreRecommandee (Id, Numero, {envoi})
                SELECT i.LTREC_ID_LTREC, NULLIF(REPLACE(i.LTREC_NUM_RECOMMANDE, ' ', ''), ''), ISNULL(i.LTREC_DATE, '20260101'), ISNULL(i.LTREC_AVEC_ACCUSE_RECEPTION, 1), i.LTREC_TAUX_RECOMMANDATION, i.LTREC_ID_ADRBS,
                    ISNULL(i.LTREC_ID_DSRCS, (SELECT d.Id FROM rcs.Dossier AS d WHERE d.NumeroNonInscrit = i.LTREC_ID_NINSC)), i.LTREC_ID_ACTRC, i.LTREC_ID_DMND, i.LTREC_ID_DMNED, i.LTREC_ID_CLLCT, i.LTREC_CIVILITE, i.LTREC_NOM,
                    i.LTREC_PRENOM, i.LTREC_DENOMINATION, i.LTREC_COMPLEMENT_NOM, i.LTREC_REFERENCES_1, i.LTREC_REFERENCES_2, i.LTREC_REFERENCES_3 FROM #lEnvoi AS i;
                SET IDENTITY_INSERT edi.LettreRecommandee OFF;
                """),
        ];
    }
}
