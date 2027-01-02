using RigV3.Serveur.Import;

namespace RigV3.Bancs;

/// <summary>
/// LES MAQUETTES, LES EDITIONS PREVUES, LES IMPRIMANTES ET LES INSTITUTIONS DANS UN JEU (lot 35 du plan-ed72ac5b, 01/01/2027 ; EDI-050 a EDI-052), sous les noms de RIG v2, a lire comme a ecrire : les noms, les
/// ecarts et les conversions viennent des cartes de l'import (Maquettes). Une colonne que la V3 n'a pas reprise se lit vide et s'ecrit sans effet.
/// </summary>
internal static partial class LiensDuJeu
{
    // Ce que la V3 exige et qu'un jeu peut taire : la valeur qu'il y prend. « {0} » : la cle de RIG v2.
    private static readonly Dictionary<string, string> SansValeur = new()
    {
        ["Libelle"] = "i.{0}", ["EstActif"] = "1", ["EstActive"] = "1", ["EstParDefaut"] = "0", ["NiveauFusion"] = "0", ["NiveauOccurrence"] = "1", ["NiveauPersistance"] = "0", ["RequeteOrigine"] = "''",
        ["Version"] = "''", ["Reference"] = "''", ["NumeroDocument|ElementFusion"] = "''", ["LargeurMaximale"] = "0", ["HauteurMaximale"] = "0", ["Rognage"] = "0", ["Famille"] = "'P'", ["CodeModele"] = "''",
        ["ModeSelection"] = "''", ["Bac"] = "''", ["Nom|VariableEdition"] = "''", ["Valeur"] = "''", ["Type|Institution"] = "''", ["EstReserveeAmitel"] = "0", ["EstRequete"] = "1", ["Ordre|CompositionModele"] = "0",
    };

    private static string VueDe(Recommandes.Table t) => t.V3 is "Imprimante" or "ModeleEdition" ? $"{t.V3}{(t.Filtre!.Contains("'Ligne'") ? "DeLigne" : "")}V2" : t.V3 + "V2";

    private static readonly (string V2, string Partenaire, string Vue, string Liste, string Code, string Libelle)[] DesEquivalences =
    [
        ("EXPERIAN_CORRESP_EDI", ReglesMaquettes.PortailJudiciaire, "EquivalencePortailV2", "EXPCE_TYPE", "EXPCE_CODE", "EXPCE_LIBELLE"),
        ("WEB_PARAMETRAGE", ReglesMaquettes.AssignationsDuSite, "EquivalenceSiteV2", "WBPRM_TYPE", "WBPRM_CODE", "WBPRM_LIBELLE"),
        ("TYPE_CFEC", ReglesMaquettes.CoffreFort, "EquivalenceCoffreV2", "N'TYPE_COFFRE'", "TP_CFEC_TYPE_COFFRE_EXPERIAN", "TP_CFEC_LIBELLE"),   // une seule liste, que RIG v2 ne nomme pas
    ];

    private static readonly (string V2, string V3)[] DesCourriels =
    [
        ("TYPE", "Type"), ("SUJET", "Sujet"), ("CORPS", "Corps"), ("CORPS_HTML", "CorpsHtml"), ("FROM", "Expediteur"), ("REPLY", "Reponse"), ("COPY_TO", "Copie"), ("LOT_1", "Lot1"), ("LOT_2", "Lot2"),
        ("ONLY_AMITEL", "ReserveAmitel"), ("LIBELLE_ECRAN", "LibelleEcran"), ("INSCRIPTION", "Inscription"), ("UTILISABLE_EN_SAISIE", "UtilisableEnSaisie"), ("COMPTA", "Comptabilite"),
        ("DEST_DEFAUT", "DestinataireDefaut"), ("IS_ENVOI_AUTOMATIQUE", "EnvoiAutomatique"), ("SIGNATURE_ACTIVE", "SignatureActive"), ("SIGNATURE", "Signature"),
    ];

    private static (string V2, string Vue)[] LesMaquettes =>
    [
        .. Maquettes.Tables.Select(t => ("v2." + t.V2, "jeu." + VueDe(t))), .. DesEquivalences.Select(e => ("v2." + e.V2, "jeu." + e.Vue)), ("v2.PARAM_EDITIONS", "jeu.ParamEditionsV2"), ("v2.EMAIL_MODEL", "jeu.ModeleMessageV2"),
        ("v2.PRECISER_SELECTION", "jeu.SelectionV2"), ("v2.EDI_DOSSIER", "jeu.DemandeRecueV2"),
    ];

    private static IEnumerable<string> MaquettesSousNomsV2()
        => Maquettes.Tables.SelectMany(MaquetteSousNomsV2).Concat(DesEquivalences.SelectMany(EquivalenceSousNomsV2)).Concat(NomDuGreffeSousNomsV2()).Concat(CourrielsSousNomsV2()).Concat(ChoixSousNomsV2());

    /// <summary>La V2 nomme la maquette par son code et l'imprimante par son nom, la V3 par leur numero : la vue rend ce que le jeu ecrit.</summary>
    private static string AuxCodesV2(string colonnes) => colonnes
        .Replace("f.IdMaquette AS ", "(SELECT m.Code FROM edi.Maquette AS m WHERE m.Id = f.IdMaquette) AS ", StringComparison.Ordinal)
        .Replace("f.IdImprimante AS ", "(SELECT m.Nom FROM edi.Imprimante AS m WHERE m.Id = f.IdImprimante) AS ", StringComparison.Ordinal);

    private static IEnumerable<string> MaquetteSousNomsV2(Recommandes.Table t)
    {
        var vue = VueDe(t);
        var numerotee = t.Colonnes.Any(c => c.V3 == "Id");
        var (cle, cleV3) = t.Colonnes.FirstOrDefault(c => c.V2 == t.CleV2, t.Colonnes[0]);
        string Ecrite((string V2, string V3) c)
        {
            if (c.V3 == "IdMaquette") return $"(SELECT m.Id FROM edi.Maquette AS m WHERE m.Code = i.{c.V2})";
            if (c.V3 == "IdImprimante") return $"(SELECT m.Id FROM edi.Imprimante AS m WHERE m.Genre = N'Edition' AND m.Nom = i.{c.V2})";
            var defaut = SansValeur.GetValueOrDefault(c.V3 + "|" + t.V3) ?? SansValeur.GetValueOrDefault(c.V3);
            var valeur = defaut is null ? $"i.{c.V2}" : $"ISNULL(i.{c.V2}, {defaut.Replace("{0}", cle, StringComparison.Ordinal)})";
            return t.Conversions.TryGetValue(c.V2, out var conversion) ? conversion.Sql(valeur) : valeur;
        }
        var genre = t.Filtre is { } f && f.Contains("Genre") ? f.Split('\'')[1] : null;
        var reprises = t.Colonnes.Where(c => c.V3 != "Id").Select(c => (c.V3, Ecrite(c))).ToArray();
        (string, string)[] posees = genre is null ? reprises : [.. reprises, ("Genre", $"N'{genre}'")];
        var ecartees = string.Concat(t.Ecartees.Select(c => $", CAST(NULL AS nvarchar(max)) AS {c.V2}"));
        var garde = (t.V3, reprises) switch
        {
            ("EditionParEvenement", _) => "INSERT INTO pcol.TypeEvenement (Code, EstActif) SELECT DISTINCT i.CEPED_CODE_EVE_PRO, 0 FROM inserted AS i WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement AS e WHERE e.Code = i.CEPED_CODE_EVE_PRO);",
            ("VariableEdition", _) => "IF OBJECT_ID(N'jeu.Demande') IS NOT NULL INSERT INTO jeu.Demande (Id) SELECT DISTINCT i.PSDVR_ID_DEMANDE FROM inserted AS i WHERE NOT EXISTS (SELECT 1 FROM rcs.Demande AS d WHERE d.Id = i.PSDVR_ID_DEMANDE);",
            _ => "",
        };
        var clef = numerotee ? $"f.Id = i.{cle}" : t.V3 == "PapierImprimante" ? $"f.IdImprimante = {Ecrite(t.Colonnes[0])} AND f.TypePapier = {Ecrite(t.Colonnes[1])}" : $"f.{cleV3} = i.{cle}";
        yield return VueEdition(vue, AuxCodesV2(SansIdentite(t)) + ecartees, t.V3, $"{(t.EstListe ? "f.Code" : "f.Id")} IS NOT NULL AND {t.FiltreSur("f")}", t.Schema);
        yield return Declencheur("Poser" + vue, vue, "INSERT", garde + (numerotee
            ? NumeroterPuisPoser(t.V3, cle, Noms(posees), Valeurs(posees), t.Schema)
            : $"INSERT INTO {t.Schema}.{t.V3} ({Noms(posees)}) SELECT {Valeurs(posees)} FROM inserted AS i;"));
        yield return Declencheur("Corriger" + vue, vue, "UPDATE", $"UPDATE f SET {Corriges([.. reprises.Where(c => numerotee || c.V3 != cleV3)])} FROM {t.Schema}.{t.V3} AS f JOIN inserted AS i ON {clef} AND {t.FiltreSur("f")};");
        yield return Declencheur("Retirer" + vue, vue, "DELETE", $"DELETE f FROM {t.Schema}.{t.V3} AS f JOIN deleted AS i ON {clef} AND {t.FiltreSur("f")};");
    }

    private static IEnumerable<string> EquivalenceSousNomsV2((string V2, string Partenaire, string Vue, string Liste, string Code, string Libelle) e)
    {
        var saisie = e.V2 == "EXPERIAN_CORRESP_EDI" ? ", CAST(NULL AS bit) AS EXPCE_UTILISABLE_SAISIE" : "";
        var nommee = e.Liste[0] != 'N';
        var liste = nommee ? "i." + e.Liste : e.Liste;
        var ligne = $"f.Partenaire = N'{e.Partenaire}' AND f.Liste = {liste} AND f.CodeGreffe = i.{e.Code}";
        yield return VueEdition(e.Vue, $"{(nommee ? $"f.Liste AS {e.Liste}, " : "")}f.CodeGreffe AS {e.Code}, f.CodePartenaire AS {e.Libelle}{saisie}", "EquivalenceCode", $"f.Partenaire = N'{e.Partenaire}'");
        yield return Declencheur("Poser" + e.Vue, e.Vue, "INSERT", $"INSERT INTO edi.EquivalenceCode (Partenaire, Liste, CodeGreffe, CodePartenaire) SELECT N'{e.Partenaire}', {liste}, i.{e.Code}, ISNULL(i.{e.Libelle}, '') FROM inserted AS i;");
        yield return Declencheur("Corriger" + e.Vue, e.Vue, "UPDATE", $"UPDATE f SET CodePartenaire = i.{e.Libelle} FROM edi.EquivalenceCode AS f JOIN inserted AS i ON {ligne};");
        yield return Declencheur("Retirer" + e.Vue, e.Vue, "DELETE", $"DELETE f FROM edi.EquivalenceCode AS f JOIN deleted AS i ON {ligne};");
    }

    /// <summary>PARAM_EDITIONS : la ligne du greffe, qu'un jeu cree si elle manque. Une vue vide tant qu'aucun nom n'y est dit.</summary>
    private static IEnumerable<string> NomDuGreffeSousNomsV2()
    {
        const string vue = "ParamEditionsV2";
        var valeurs = Corriges([.. Maquettes.DuGreffe.Select(c => (c.V3, "i." + c.V2))]);
        yield return VueEdition(vue, string.Join(", ", Maquettes.DuGreffe.Select(c => $"f.{c.V3} AS {c.V2}")), "InformationGreffe", $"COALESCE({string.Join(", ", Maquettes.DuGreffe.Select(c => $"f.{c.V3}"))}) IS NOT NULL", "ref");
        yield return Declencheur("Poser" + vue, vue, "INSERT", $"""
            IF NOT EXISTS (SELECT 1 FROM ref.InformationGreffe)
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM ref.Greffe) INSERT INTO ref.Greffe (Code) VALUES (N'0000');
                INSERT INTO ref.InformationGreffe (CodeGreffe) SELECT MIN(Code) FROM ref.Greffe;
            END;
            UPDATE f SET {valeurs} FROM ref.InformationGreffe AS f CROSS JOIN inserted AS i;
            """);
        yield return Declencheur("Corriger" + vue, vue, "UPDATE", $"UPDATE f SET {valeurs} FROM ref.InformationGreffe AS f CROSS JOIN inserted AS i;");
        yield return Declencheur("Retirer" + vue, vue, "DELETE", $"UPDATE ref.InformationGreffe SET {string.Join(", ", Maquettes.DuGreffe.Select(c => c.V3 + " = NULL"))};");
    }

    private static IEnumerable<string> CourrielsSousNomsV2()
    {
        const string vue = "ModeleMessageV2";
        static string Ecrite(string v2, string v3) => v3 switch
        {
            "Sujet" or "Corps" => $"ISNULL(i.EMAILMOD_{v2}, '')",
            "Lot1" or "Lot2" => $"ISNULL(i.EMAILMOD_{v2}, 1)",
            "CorpsHtml" or "ReserveAmitel" or "EnvoiAutomatique" or "SignatureActive" => $"ISNULL(i.EMAILMOD_{v2}, 0)",
            _ => $"i.EMAILMOD_{v2}",
        };
        (string, string)[] colonnes = [.. DesCourriels.Select(c => (c.V3, Ecrite(c.V2, c.V3)))];
        yield return VueEdition(vue, string.Join(", ", DesCourriels.Select(c => $"f.{c.V3} AS EMAILMOD_{c.V2}")), "ModeleMessage", "f.Type IS NOT NULL", "soc");
        yield return Declencheur("Poser" + vue, vue, "INSERT", $"INSERT INTO soc.ModeleMessage ({Noms(colonnes)}) SELECT {Valeurs(colonnes)} FROM inserted AS i;");
        yield return Declencheur("Corriger" + vue, vue, "UPDATE", $"UPDATE f SET {Corriges(colonnes[1..])} FROM soc.ModeleMessage AS f JOIN inserted AS i ON i.EMAILMOD_TYPE = f.Type;");
        yield return Declencheur("Retirer" + vue, vue, "DELETE", "DELETE FROM soc.ModeleMessage WHERE Type IN (SELECT EMAILMOD_TYPE FROM deleted);");
    }

    /// <summary>Les types choisis pour un etat (sur sa ligne d'edition) et les demandes arrivees par un echange (sur la demande).</summary>
    private static IEnumerable<string> ChoixSousNomsV2()
    {
        yield return """
            IF COL_LENGTH(N'edi.LigneEdition', N'Selection') IS NOT NULL AND OBJECT_ID(N'jeu.SelectionV2') IS NULL EXEC (N'
                CREATE VIEW jeu.SelectionV2 AS SELECT f.Id AS X_SLCTN_ID_LGEDT, CAST(c.value AS varchar(35)) AS X_SLCTN_TYPE FROM edi.LigneEdition AS f CROSS APPLY STRING_SPLIT(f.Selection, N'','') AS c WHERE f.Selection IS NOT NULL');
            """;
        yield return Declencheur("PoserSelectionV2", "SelectionV2", "INSERT", """
            UPDATE l SET Selection = CONCAT(l.Selection + N',', c.Types) FROM edi.LigneEdition AS l
            JOIN (SELECT i.X_SLCTN_ID_LGEDT AS Id, STRING_AGG(CAST(i.X_SLCTN_TYPE AS nvarchar(max)), N',') AS Types FROM inserted AS i WHERE i.X_SLCTN_TYPE <> 'ADRESSE' GROUP BY i.X_SLCTN_ID_LGEDT) AS c ON c.Id = l.Id;
            """);
        yield return Declencheur("RetirerSelectionV2", "SelectionV2", "DELETE", "UPDATE edi.LigneEdition SET Selection = NULL WHERE Id IN (SELECT X_SLCTN_ID_LGEDT FROM deleted);");
        yield return """
            IF COL_LENGTH(N'rcs.Demande', N'EstRecueParEchange') IS NOT NULL AND OBJECT_ID(N'jeu.DemandeRecueV2') IS NULL EXEC (N'
                CREATE VIEW jeu.DemandeRecueV2 AS SELECT f.Id + 0 AS EDIDO_ID_DMND FROM rcs.Demande AS f WHERE f.EstRecueParEchange = 1');
            """;
        yield return Declencheur("PoserDemandeRecueV2", "DemandeRecueV2", "INSERT", "UPDATE rcs.Demande SET EstRecueParEchange = 1 WHERE Id IN (SELECT EDIDO_ID_DMND FROM inserted);");
        yield return Declencheur("RetirerDemandeRecueV2", "DemandeRecueV2", "DELETE", "UPDATE rcs.Demande SET EstRecueParEchange = 0 WHERE Id IN (SELECT EDIDO_ID_DMND FROM deleted);");
    }
}
