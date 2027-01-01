namespace RigV3.Bancs;

/// <summary>
/// LES AVIS A LA BANQUE DE FRANCE, LES MENTIONS D'OFFICE ET LES NOTIFICATIONS EUROPEENNES, DANS UN JEU (lot 8 du plan-ed72ac5b, 01/01/2027 ; EDI-028) : jeu.AvisJugementV2 (EDI_BDF), jeu.AvisRegistreV2
/// (EDI_BDF_RCS), jeu.MentionOfficeV2 (EDI_MOF) et jeu.NotificationBrisV2 (BRIS_NOTIF), sous les noms et les types de RIG v2, a lire comme a ecrire. Une ligne garde le numero que le jeu lui donne ; les deux
/// avis sont la meme table : un jeu qui pose les deux leur donne des numeros differents. Un code d'evenement que pcol.TypeEvenement n'a pas y entre, inactif.
/// </summary>
internal static partial class LiensDuJeu
{
    private static (string V2, string Vue)[] LesAvis =>
        [("v2.EDI_BDF_RCS", "jeu.AvisRegistreV2"), ("v2.EDI_BDF", "jeu.AvisJugementV2"), ("v2.EDI_MOF", "jeu.MentionOfficeV2"), ("v2.BRIS_NOTIF", "jeu.NotificationBrisV2")];

    private sealed record Sous(string Vue, string Table, string Filtre, string Cle, (string V2, string Lue, string V3, string Ecrite)[] Colonnes, (string V3, string Valeur)[] Constantes, string Avant = "", string Ecartees = "")
    {
        /// <summary>Sa ligne complete celle d'une autre vue, deja posee, au lieu d'en ajouter une.</summary>
        public bool EstComplement { get; init; }

        /// <summary>La colonne de la table neuve qui porte le numero de RIG v2 : sa cle, ou un numero a elle, la cle etant alors donnee par la table.</summary>
        public string Numero { get; init; } = "Id";

        /// <summary>Ce qui se joue une fois les lignes posees (#poses).</summary>
        public string Apres { get; init; } = "";
    }

    private static string TypesDEvenement(string colonne)
        => $"INSERT INTO pcol.TypeEvenement (Code, Libelle, EstActif) SELECT DISTINCT i.{colonne}, i.{colonne}, 0 FROM inserted AS i WHERE i.{colonne} <> '' AND NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement AS c WHERE c.Code = i.{colonne});";

    private static (string, string, string, string) Texte(string v2, string v3, string type = "varchar(max)") => (v2, $"CAST(f.{v3} AS {type})", v3, $"NULLIF(RTRIM(i.{v2}), '')");
    private static (string, string, string, string) Moment(string v2, string v3) => (v2, $"CAST(f.{v3} AS datetime)", v3, $"i.{v2}");
    private static (string, string, string, string) Valeur(string v2, string v3) => (v2, $"f.{v3}", v3, $"i.{v2}");

    private static string DossierDuNumero(string colonne) => $"(SELECT MIN(d.Id) FROM rcs.Dossier AS d WHERE d.Genre = N'Rcs' AND d.NumeroGestion = i.{colonne})";

    private static readonly Sous[] Avis =
    [
        new("AvisRegistreV2", "AvisBanqueFrance", "f.Nature = N'Rcs'", "DBDRC_ID_DBDRC",
        [
            Texte("DBDRC_NUM_GESTION", "NumeroGestion", "varchar(10)"), Texte("DBDRC_NUM_SIREN", "Siren", "varchar(9)"), ("DBDRC_CODE_PROCESSUS", "CAST(f.CodeProcessus AS varchar(40))", "CodeProcessus", "ISNULL(i.DBDRC_CODE_PROCESSUS, '')"),
            ("DBDRC_ETAT", "CAST(CASE f.Etat WHEN N'ATraiter' THEN '1' WHEN N'AEnvoyer' THEN '2' WHEN N'Envoye' THEN '3' ELSE '2Z' END AS varchar(2))", "Etat", "CASE i.DBDRC_ETAT WHEN '1' THEN N'ATraiter' WHEN '2' THEN N'AEnvoyer' WHEN '3' THEN N'Envoye' ELSE N'Ecarte' END"),
            ("DBDRC_ID_TRANSMISSION", "CAST(f.NumeroFichier AS int)", "NumeroFichier", "i.DBDRC_ID_TRANSMISSION"), ("DBDRC_AVIS", "CAST(f.Texte AS varchar(max))", "Texte", "i.DBDRC_AVIS"), Moment("DBDRC_DATE_ENVOI", "EnvoyeLe"),
        ], [("Nature", "N'Rcs'"), ("IdDossier", DossierDuNumero("DBDRC_NUM_GESTION"))]),

        // L'avis envoye porte un numero de fichier : sans numero, il est a envoyer, comme RIG v2 le lisait.
        new("AvisJugementV2", "AvisBanqueFrance", "f.Nature = N'Jugement'", "EDIBDF_ID_EDIBDF",
        [
            Valeur("EDIBDF_NUMFICHIER", "NumeroFichier"), Moment("EDIBDF_DATE_INSERTION_DANS_FICHIER", "EnvoyeLe"), Moment("EDIBDF_DATE_INSERTION_TABLE", "CreeLe"), Texte("EDIBDF_NUM_GESTION", "NumeroGestion", "varchar(10)"),
            Texte("EDIBDF_TYPE_ENTITE", "TypeEntite", "varchar(1)"), Texte("EDIBDF_NUM_SIREN", "Siren", "varchar(9)"), Texte("EDIBDF_CODE_JGT_BDF", "CodeJugement", "varchar(3)"), Moment("EDIBDF_DATE_EFFET_JGT", "DateEffet"),
            Moment("EDIBDF_DATE_ECH_JGT", "DateEcheance"), Moment("EDIBDF_DATE_CESS_PAIEMENT", "DateCessationPaiement"), ("EDIBDF_NUM_PC", "CAST(f.NumeroProcedure AS varchar(10))", "NumeroProcedure", "ISNULL(i.EDIBDF_NUM_PC, '')"),
            ("EDIBDF_CODE_ACTION", "CAST(CASE f.EstAnnulation WHEN 1 THEN 'A' ELSE 'C' END AS varchar(1))", "EstAnnulation", "CASE i.EDIBDF_CODE_ACTION WHEN 'A' THEN 1 ELSE 0 END"),
            ("EDIBDF_NARRATIF_JGT", "CAST(f.Texte AS varchar(max))", "Texte", "i.EDIBDF_NARRATIF_JGT"), Texte("EDIBDF_CODE_EVE_PRO_RIG", "TypeEvenement", "varchar(10)"),
        ],
        [
            ("Nature", "N'Jugement'"), ("Etat", "CASE WHEN i.EDIBDF_NUMFICHIER IS NULL THEN N'AEnvoyer' ELSE N'Envoye' END"), ("IdDossier", DossierDuNumero("EDIBDF_NUM_GESTION")),
            ("IdProcedure", "(SELECT MIN(p.Id) FROM pcol.ProcedureCollective AS p WHERE p.NumeroProcedure = i.EDIBDF_NUM_PC)"),
        ], TypesDEvenement("EDIBDF_CODE_EVE_PRO_RIG")),

        new("MentionOfficeV2", "MentionTransmise", "1 = 1", "EDIMOF_ID_EDIMOF",
        [
            ("EDIMOF_NUM_PC", "CAST(f.NumeroProcedure AS varchar(10))", "NumeroProcedure", "ISNULL(i.EDIMOF_NUM_PC, '')"), ("EDIMOF_NUM_GESTION", "CAST(f.NumeroGestion AS varchar(10))", "NumeroGestion", "ISNULL(i.EDIMOF_NUM_GESTION, '')"),
            ("EDIMOF_ID_EVEPRO", "f.IdEvenement", "IdEvenement", "(SELECT e.Id FROM pcol.Evenement AS e WHERE e.Id = i.EDIMOF_ID_EVEPRO)"), ("EDIMOF_CODE_EVE_PRO", "CAST(f.TypeEvenement AS varchar(10))", "TypeEvenement", "i.EDIMOF_CODE_EVE_PRO"),
            Moment("EDIMOF_DATE_EFFET", "DateEffet"), Texte("EDIMOF_TYPE_MOF", "TypeMention", "varchar(2)"), ("EDIMOF_TEXTE_MOF", "CAST(f.Texte AS varchar(max))", "Texte", "ISNULL(i.EDIMOF_TEXTE_MOF, '')"),
            ("EDIMOF_XML_GENERE", "f.EstInscrite", "EstInscrite", "ISNULL(i.EDIMOF_XML_GENERE, 0)"), Moment("EDIMOF_DATE_JUGEMENT", "DateJugement"),
            ("EDIMOF_DUREE_MENTION", "CAST(f.DureeMois AS varchar(3))", "DureeMois", "TRY_CONVERT(int, NULLIF(i.EDIMOF_DUREE_MENTION, ''))"), ("EDIMOF_EP_SUPPRIME", "f.EstEvenementSupprime", "EstEvenementSupprime", "ISNULL(i.EDIMOF_EP_SUPPRIME, 0)"),
            Moment("EDIMOF_DATE_EXTRACTION", "InscriteLe"), Valeur("EDIMOF_ID_DMTNTF", "IdNotification"),
        ], [("IdDossier", DossierDuNumero("EDIMOF_NUM_GESTION"))], TypesDEvenement("EDIMOF_CODE_EVE_PRO"), ", CAST(0 AS bit) AS EDIMOF_VERIF_MO, CAST(NULL AS varchar(100)) AS EDIMOF_VERIF_MO_INFOS"),

        new("NotificationBrisV2", "NotificationBris", "1 = 1", "BRSNTF_ID_BRSNTF",
        [
            Moment("BRSNTF_DATE_CREATION", "RecueLe"), Texte("BRSNTF_IDENTIFIANT_BRIS", "IdentifiantBris", "varchar(50)"), Texte("BRSNTF_TYPE_FORMALITE", "TypeFormalite", "varchar(50)"), Valeur("BRSNTF_GUID_BRIS_PDF", "GuidDocument"),
            ("BRSNTF_ETAT_TRAITEMENT", "CAST(CASE f.Etat WHEN N'Recue' THEN '1' WHEN N'Traitee' THEN '2' WHEN N'Repondue' THEN '3' ELSE '8' END AS varchar(2))", "Etat", "CASE i.BRSNTF_ETAT_TRAITEMENT WHEN '1' THEN N'Recue' WHEN '2' THEN N'Traitee' WHEN '3' THEN N'Repondue' WHEN '8' THEN N'EnErreur' END"),
            Valeur("BRSNTF_ID_DMND", "IdDemande"), Texte("BRSNTF_CODE_ETAT_TRAITEMENT", "Resultat", "varchar(25)"), ("BRSNTF_MOTIF_REJET", "CAST(f.MotifRejet AS varchar(max))", "MotifRejet", "i.BRSNTF_MOTIF_REJET"),
        ], [], Ecartees: ", CAST(NULL AS datetime) AS BRSNTF_DATE_TRAITEMENT_RIG"),
    ];

    private static IEnumerable<string> AvisSousNomsV2()
    {
        foreach (var s in Avis.Concat(Recues).Concat(Notifications))
        {
            yield return $"IF OBJECT_ID(N'edi.{s.Table}') IS NOT NULL AND OBJECT_ID(N'jeu.{s.Vue}') IS NULL EXEC (N'{Echappe($"CREATE VIEW jeu.{s.Vue} AS SELECT f.{s.Numero} + 0 AS {s.Cle}, {string.Join(", ", s.Colonnes.Select(c => $"{c.Lue} AS {c.V2}"))}{s.Ecartees} FROM (SELECT 1 AS u) AS u LEFT JOIN edi.{s.Table} AS f ON 1 = 1 WHERE f.Id IS NOT NULL AND {s.Filtre}")}');";
            var ecrites = s.Colonnes.Select(c => (c.V3, Valeur: c.Ecrite)).Concat(s.Constantes).ToList();
            var corriger = $"{s.Avant} UPDATE f SET {string.Join(", ", ecrites.Where(c => c.V3 != "Nature").Select(c => $"{c.V3} = {c.Valeur}"))} FROM edi.{s.Table} AS f JOIN inserted AS i ON i.{s.Cle} = f.{s.Numero} AND {s.Filtre};";
            yield return Declencheur("Corriger" + s.Vue, s.Vue, "UPDATE", corriger);
            if (s.EstComplement)
            {
                yield return Declencheur("Poser" + s.Vue, s.Vue, "INSERT", $"IF EXISTS (SELECT 1 FROM inserted AS i WHERE NOT EXISTS (SELECT 1 FROM edi.{s.Table} AS f WHERE f.Id = i.{s.Cle})) THROW 51000, N'jeu.{s.Vue} : sa ligne se pose apres celle qu''elle complete', 1; {corriger}");
                yield return Declencheur("Retirer" + s.Vue, s.Vue, "DELETE", $"UPDATE edi.{s.Table} SET {string.Join(", ", ecrites.Select(c => $"{c.V3} = NULL"))} WHERE Id IN (SELECT {s.Cle} FROM deleted);");
                continue;
            }
            yield return Declencheur("Poser" + s.Vue, s.Vue, "INSERT", $"""
                {s.Avant}
                DECLARE @n int = (SELECT ISNULL(MAX({s.Numero}), 0) FROM edi.{s.Table});
                SELECT * INTO #poses FROM inserted;
                UPDATE #poses SET @n = {s.Cle} = @n + 1 WHERE {s.Cle} IS NULL OR {s.Cle} = 0;
                {(s.Numero == "Id" ? $"SET IDENTITY_INSERT edi.{s.Table} ON;" : "")}
                INSERT INTO edi.{s.Table} ({s.Numero}, {string.Join(", ", ecrites.Select(c => c.V3))}) SELECT i.{s.Cle}, {string.Join(", ", ecrites.Select(c => c.Valeur))} FROM #poses AS i;
                {(s.Numero == "Id" ? $"SET IDENTITY_INSERT edi.{s.Table} OFF;" : "")}
                {s.Apres}
                """);
            yield return Declencheur("Retirer" + s.Vue, s.Vue, "DELETE", $"DELETE f FROM edi.{s.Table} AS f WHERE f.{s.Numero} IN (SELECT {s.Cle} FROM deleted) AND {s.Filtre};");
        }
    }
}
