using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Rédaction d'une décision » (PROC_REDA, Pont/EcranRedaction*.cs) : valider une décision -- ressort, contradictoire, sens général,
/// date et débats publics changés (bouton Valider de OPE_DECISION_JUDICIAIRE) --, puis la relire par le pont. Lot 8 du plan
/// « parcours complet » (28/11/2026). Le jeu cree les listes de la decision absentes des jeux des ecrans generes (le 500 « Invalid
/// object name 'v2.SENS_GENERAL' » du 28/11) et les colonnes lues, aux types de RIG_DEV, une instance JRCT et sa decision ;
/// identifiants 38004xx.
/// </summary>
public sealed class SondeRedaction : ISondeEcran
{
    private const int Decision = 3800401;

    public string Code => "PROC_REDA";

    public string? Jeu => """
        IF OBJECT_ID(N'v2.DECISION_JUDICIAIRE') IS NULL
            CREATE TABLE v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC int NOT NULL PRIMARY KEY, DCJDC_ID_INSTN int NOT NULL, DCJDC_NUM_ORDRE smallint NOT NULL);
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_TYPE_DECISION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_TYPE_DECISION varchar(10) NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ETAT_REDACTION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ETAT_REDACTION varchar(1) NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE datetime NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DATE_PREVUE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DATE_PREVUE datetime NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_SENS_GENERAL') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_SENS_GENERAL varchar(5) NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_RESSORT') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_RESSORT varchar(1) NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_AVANT_DIRE_DROIT') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_AVANT_DIRE_DROIT varchar(1) NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_CONTRADICTOIRE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_CONTRADICTOIRE varchar(1) NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_EXECUTION_PROVISOIRE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_EXECUTION_PROVISOIRE varchar(1) NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DEBAT_PUBLIC') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DEBAT_PUBLIC bit NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_DECISION_PUBLIQUE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_DECISION_PUBLIQUE bit NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_DELIBERER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_DELIBERER int NULL;
        IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_PRONONCER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_PRONONCER int NULL;
        IF OBJECT_ID(N'v2.SENS_GENERAL') IS NULL
            CREATE TABLE v2.SENS_GENERAL (R_SENSGENERA_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_SENSGENERA_LIBELLE_ECRAN varchar(35) NOT NULL);
        IF OBJECT_ID(N'v2.RESSORT') IS NULL
            CREATE TABLE v2.RESSORT (R_RESSORT_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_RESSORT_LIBELLE_ECRAN varchar(35) NOT NULL);
        IF OBJECT_ID(N'v2.AVANT_DIRE_DROIT') IS NULL
            CREATE TABLE v2.AVANT_DIRE_DROIT (R_AVANTDIRED_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_AVANTDIRED_LIBELLE_ECRAN varchar(35) NOT NULL);
        IF OBJECT_ID(N'v2.CONTRADICTOIRE') IS NULL
            CREATE TABLE v2.CONTRADICTOIRE (R_CONTRADICT_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CONTRADICT_LIBELLE_ECRAN varchar(35) NOT NULL);
        IF OBJECT_ID(N'v2.EXECUTION_PROVISOIRE') IS NULL
            CREATE TABLE v2.EXECUTION_PROVISOIRE (R_EXECUTIONP_VALEUR varchar(1) NOT NULL PRIMARY KEY, R_EXECUTIONP_LIBELLE_ECRAN varchar(35) NOT NULL);
        IF OBJECT_ID(N'v2.VIDIGED_DJ') IS NULL CREATE TABLE v2.VIDIGED_DJ (VGDDJ_ID_VGDDJ int NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.VIDIGED_DJ', 'VGDDJ_ID_DCJDC') IS NULL ALTER TABLE v2.VIDIGED_DJ ADD VGDDJ_ID_DCJDC int NULL;
        IF OBJECT_ID(N'v2.MESURE') IS NULL CREATE TABLE v2.MESURE (MSINS_ID_MSINS int NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.MESURE', 'MSINS_ID_DCJDC') IS NULL ALTER TABLE v2.MESURE ADD MSINS_ID_DCJDC int NULL;
        IF COL_LENGTH('v2.MESURE', 'MSINS_NUM_MESURE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_NUM_MESURE varchar(11) NULL;
        IF COL_LENGTH('v2.MESURE', 'MSINS_NUM_ORDRE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_NUM_ORDRE int NULL;
        EXEC sp_executesql N'
        IF NOT EXISTS (SELECT 1 FROM v2.SENS_GENERAL WHERE R_SENSGENERA_VALEUR = ''FAV'')
            INSERT INTO v2.SENS_GENERAL (R_SENSGENERA_VALEUR, R_SENSGENERA_LIBELLE_ECRAN) VALUES (''FAV'', ''Favorable'');
        IF NOT EXISTS (SELECT 1 FROM v2.SENS_GENERAL WHERE R_SENSGENERA_VALEUR = ''DEF'')
            INSERT INTO v2.SENS_GENERAL (R_SENSGENERA_VALEUR, R_SENSGENERA_LIBELLE_ECRAN) VALUES (''DEF'', ''Défavorable'');
        IF NOT EXISTS (SELECT 1 FROM v2.RESSORT WHERE R_RESSORT_VALEUR = ''P'')
            INSERT INTO v2.RESSORT (R_RESSORT_VALEUR, R_RESSORT_LIBELLE_ECRAN) VALUES (''P'', ''Premier ressort'');
        IF NOT EXISTS (SELECT 1 FROM v2.RESSORT WHERE R_RESSORT_VALEUR = ''D'')
            INSERT INTO v2.RESSORT (R_RESSORT_VALEUR, R_RESSORT_LIBELLE_ECRAN) VALUES (''D'', ''Dernier ressort'');
        IF NOT EXISTS (SELECT 1 FROM v2.AVANT_DIRE_DROIT WHERE R_AVANTDIRED_VALEUR = ''N'')
            INSERT INTO v2.AVANT_DIRE_DROIT (R_AVANTDIRED_VALEUR, R_AVANTDIRED_LIBELLE_ECRAN) VALUES (''N'', ''Non'');
        IF NOT EXISTS (SELECT 1 FROM v2.CONTRADICTOIRE WHERE R_CONTRADICT_VALEUR = ''O'')
            INSERT INTO v2.CONTRADICTOIRE (R_CONTRADICT_VALEUR, R_CONTRADICT_LIBELLE_ECRAN) VALUES (''O'', ''Oui'');
        IF NOT EXISTS (SELECT 1 FROM v2.CONTRADICTOIRE WHERE R_CONTRADICT_VALEUR = ''N'')
            INSERT INTO v2.CONTRADICTOIRE (R_CONTRADICT_VALEUR, R_CONTRADICT_LIBELLE_ECRAN) VALUES (''N'', ''Non'');
        IF NOT EXISTS (SELECT 1 FROM v2.EXECUTION_PROVISOIRE WHERE R_EXECUTIONP_VALEUR = ''0'')
            INSERT INTO v2.EXECUTION_PROVISOIRE (R_EXECUTIONP_VALEUR, R_EXECUTIONP_LIBELLE_ECRAN) VALUES (''0'', ''Non'');
        IF NOT EXISTS (SELECT 1 FROM jeu.TypeAffaireV2 WHERE R_CODEAFFAIR_VALEUR = ''CT38'')
            INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_INSTANCE)
                VALUES (''CT38'', ''JRCT'', ''Contentieux sonde lot 8'', ''07'');
        INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE) VALUES (3800451, ''2026J38004'', ''SONDE REDACTION'', ''CT38'');
        INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_RESSORT, DCJDC_AVANT_DIRE_DROIT,
                DCJDC_CONTRADICTOIRE, DCJDC_EXECUTION_PROVISOIRE, DCJDC_DEBAT_PUBLIC, DCJDC_DECISION_PUBLIQUE)
            VALUES (3800401, 3800451, 1, @aujourdhui, ''P'', ''N'', ''N'', ''0'', 0, 0);
        ', N'@aujourdhui datetime', @aujourdhui;
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var date = c.Jour.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var champs = new Dictionary<string, string>
        {
            ["Ressort"] = "D", ["Contradictoire"] = "O", ["Sens général"] = "FAV", ["Date"] = date, ["Débats publics"] = "1",
        };
        var r = await EcranRedaction.ValiderAsync(c.Client, c.Greffe, Decision, champs);
        if (!r.Fait) return new(false, false, $"Valider la décision {Decision} : {(r.SansEcrivain ? "démonstration" : "refusé")} « {r.Message} »");
        var vue = await EcranRedaction.DecisionsAsync(c.Client, c.Greffe);
        var d = vue.Decisions.FirstOrDefault(x => x.Id == Decision);
        var jour = c.Jour.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        return d is { Ressort: "Dernier ressort", Contradictoire: "Oui", SensGeneral: "Favorable", DebatsPublics: true, DecisionPublique: false } && d.Date == jour
            ? new(true, true, $"Valider la décision fait (« {r.Message} »), relue par le pont : {d.Ressort}, contradictoire {d.Contradictoire}, {d.SensGeneral}, rendue le {d.Date}, débats publics")
            : new(true, false, $"Valider la décision rendu fait, mais relue {(d is null ? "absente" : $"« {d.Ressort} / {d.Contradictoire} / {d.SensGeneral} / {d.Date} / {d.DebatsPublics} »")}");
    }
}
