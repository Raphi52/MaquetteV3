using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES EDITIONS EN ATTENTE D'UNE AFFAIRE, lues dans la file des editions de la base du greffe (v2.DEMANDE_EDITION) pour le panneau
/// Editions de la vue du dossier (contrat : Contrats/Socle/EditionsAttente.cs ; route : ModuleEditionsAttente.cs). Plan « Panneau
/// Editions : lire les vraies editions en attente de l'affaire, Valider les » (plan-8b84ee34, fil chef conv-2338), lot 1, 03/12/2026.
/// LECTURE SEULE (LectureV2). Les colonnes et les jointures de la file sont celles du detail d'un lot differe (LecteurEditionsDifferees.cs :
/// DEMANDE_EDITION, DEMANDE, GROUPE_IMPRESSION) ; les valeurs qu'une demande d'edition recoit a sa creation : EditionsV2.cs.
///
/// ============================================================ PHASES x CANAUX (RIG v2)
/// Sources : D:\RigApplication\Source (fichiers non modifies localement, git status du 03/12/2026).
///   [PH]  Outils\DLL\RigMetier\Edition\DemandeEditionPourServices.cs:17-34 (codes) et :52-86 (PhaseEditionString, les libelles).
///   [SVC] Outils\Exe\SERVICES\ServiceEdition\MainThread.cs:129-137 (le service genere les editions en C, I et G ; P et GT ignorees),
///         :162-167 (il n'imprime un groupe en P que quand toutes ses editions sont en P) ; Traitement.cs:71-83 (GetEditionsATraiter).
///   [GEN] Outils\DLL\RigEditionLot2\OutilsGeneral\OutilsGeneral.cs:75-85 (SetPhaseGenere, fin de generation : AFF_AVANT_IMPRESSION -> G,
///         sinon IMPRESSION -> P, sinon E).
///   [SAV] Outils\DLL\RigMetier\Edition\DemandeEdition.cs:1124-1141 (RequeteSauve : G sans affichage -> P ; P sans impression -> E ; en
///         E, DMNED_ENVOI_PAR_MAIL pose le batch post-edition EditionLot2EnvoieMail).
///   [MEL] Outils\Exe\Batch\EditionLot2EnvoieMail\EditionLot2EnvoieMail.cs:117-137 (le courriel part APRES l'emission, a l'adresse
///         DMNED_ADRESSE_MAIL_DESTINATAIRE lue a ce moment).
///   [CFE] DemandeEdition.cs:2666-2691 (GetListeEnvoiCoffreFort : une demande n'est deposee au coffre que quand toutes ses editions au
///         coffre sont EMISES, « x.DMNED_PHASE_TRAITEMENT.Valeur != "E" » ecarte la demande) ; Outils\Exe\Batch\
///         EditionLot2EnvoiCoffreFort\EnvoiCoffreFort.cs:76-88 (DMNED_NOM_COFFRE_FORT lu a ce moment, vide -> EZ).
///   [TRD] Edi\DLL\EdiMetier\EdiFluxTRID\TRIDEdiSortantDETD.cs:115-118 (le flux Tribunal digital ne prend que les editions EMISES depuis
///         plus d'une heure, « DMNED_PHASE_TRAITEMENT = 'E' » et DETD_ID_TDE NULL) ; la cible est la ligne DEMANDE_EDITION_TRIBUNAL_DIGITAL
///         de l'edition (DETD_ID_DMNED : DemandeEdition.cs:2936-2944 ; SIREN ou IDENUM, IsEnvoiAuTribunalPossible :304-309).
///   [GRP] Outils\DLL\RigTableauEditionLot2\TableauEditionLot2Parametre.cs:193-246 (la validation range l'edition a imprimer dans le
///         groupe d'impression de SON lot et de SON imprimante, « non deja affecte ») ; Outils\Exe\Batch\EditionLot2ImpressionGroupe\
///         EditionLot2ImpressionGroupe.cs:112-119 (exemplaires lus a l'impression : 0 ou moins -> emise sans impression) et :124-127
///         (l'imprimante est celle DU GROUPE, GPIMP_NOM_IMPRIMANTE, pas DMNED_IMPRIMANTE).
///   [ENC] Les phases « en cours » : la demande est entre les mains d'un programme qui la reecrit EN ENTIER a la fin (DemandeEdition.Sauve) --
///         un changement ecrit pendant ce temps serait perdu. IT : RigEditionLot2\Extraction\PlugIn_E.cs:105 ; GT : Outils\Exe\RIG\
///         RigAffichageDoc\Traitement.cs:61 (affichee avant impression sur un poste) ; PT : EditionLot2ImpressionGroupe.cs:680 ; CT : son
///         libelle seul (« 2 - Création en cours... »), aucun code ne la pose.
///   [ERR] Une phase en erreur (…Z) repasse a sa lettre quand ses tentatives sont remises (declencheur T_DEMANDE_EDITION_MAJ_PHASE_TRAITEMENT,
///         BaseDeDonnées\RigDatabase\dbo\Tables\DEMANDE_EDITION.sql:350-375, la reprise de la file) : l'edition attend toujours, et
///         le changement vaut a sa reprise.
///   [DIF] PROC_EDT_DIFF, detail d'un lot differe : RIG\DLL\Processus\PROC_EDT_DIFF\EDT_DIFF_LOT\OPE_LISTE_LOT.cs:53-77
///         (_TraiterEditionsCochees, parmi les sources lues [DIF] et [TAB], le seul geste qui MODIFIE une edition deja en file : cochee « annuler », DMNED_IMPRESSION
///         = false, DMNED_NUM_GROUPE vide, et une edition en P passe en E ; recochee, DMNED_IMPRESSION = true, le groupe du lot lui est
///         rendu et une edition en E repasse en P) puis :83-87 (SauvegardeFinale, demande.Sauve() de chaque edition, appelee par
///         OPE_EDT_DIFF_LOT.cs:66). Les lignes de ce detail sont celles que lit LecteurEditionsDifferees.cs.
///   [TAB] PROC_TABLEAU_LOT3, tableau d'editions d'une demande : son bouton Valider (FORM_TABLOT3.cs:192-199 -> PROC_TABLEAU_LOT3.cs:133-172)
///         passe chaque edition a DemandeEdition.SauveIEdition (DemandeEdition.cs:3902) : une edition NOUVELLE est enregistree telle
///         quelle (:3918), une edition DEJA en base n'est pas modifiee, « reprise ou édition déjà sauvée, nécessite une nouvelle
///         demandeEdition » (:3979, CreateNouvelleDemandeEdition :431). Ses controles sont OPE_TAB_LOT3._VerifierLot2 (OPE_TAB_LOT3.cs:609,
///         repris par Pont/PlanTravailEditions.cs). FORM_TABLOT3.cs:215-237 (ParametreLot2.Valider) est sous « #if CODE_LOT2 », constante
///         que PROC_TABLEAU_LOT3.csproj ne definit pas (:25 et :35, DEBUG;TRACE) : ce code n'est pas compile.
///         Consequence pour l'ecriture (lot 2) : parmi les sources lues, seul [DIF] met a jour EN PLACE une edition en attente ; le
///         tableau [TAB] en cree une nouvelle. Non etabli pour les autres ecrans de RIG v2 qui remplissent DEMANDE_EDITION (ex.
///         PROC_CLOT\...\OPE_SELECT_PC.cs, PROC_ARRIVEE.cs), non lus sur ce point.
///   fix-ok: [DIF] et [TAB] ajoutes le 03/12/2026 a la demande du controle final (PROC_EDT_DIFF et PROC_TABLEAU_LOT3 n'etaient pas cites
///         directement) ; lignes relues dans D:\RigApplication\Source, dossiers sans modification locale (git status vide).
///
///   PHASE  LIBELLE DE RIG v2 [PH]                  EN ATTENTE   IMPRESSION        IMPRIMANTE   COFFRE-FORT  COURRIEL  TRIBUNAL
///                                                               case, exemplaires et LOT                              DIGITAL
///   C      2 - Création                            oui          oui [GEN]         oui (a)      oui [CFE]    oui [SAV] oui [TRD]
///   CZ     2 - ERREUR lors de la Création !!!      oui [ERR]    oui               oui (a)      oui          oui       oui
///   I      1 - Initialisation                      oui          oui [GEN]         oui (a)      oui          oui       oui
///   IZ     1 - ERREUR en Initialisation !!!        oui [ERR]    oui               oui (a)      oui          oui       oui
///   G      3 - Génération                          oui          oui [SAV]         oui (a)      oui          oui       oui
///   GZ     3 - ERREUR lors de la Génération !!!    oui [ERR]    oui               oui (a)      oui          oui       oui
///   P      4 - Impression                          oui          oui (b)           non (c)      oui          oui       oui
///   PZ     4 - ERREUR lors de l'Impression !!!     oui [ERR]    oui (b)           non (c)      oui          oui       oui
///   CT     2 - Création en cours...                oui, en cours non [ENC]        non          non          non       non
///   IT     1 - Initialisation en cours...          oui, en cours non [ENC]        non          non          non       non
///   GT     3 - Génération en cours...              oui, en cours non [ENC]        non          non          non       non
///   PT     4 - Impression en cours...              oui, en cours non [ENC]        non          non          non       non
///   E      5 - Emise / Terminée                    NON : emise, les canaux sont deja partis ou partent ([MEL], [CFE], [TRD])
///   EZ     5 - ERREUR                              NON : emise, l'envoi post-emission a echoue (coffre sans nom, courriel)
///   autre  GQ, A, V... (aucun code de RIG v2 ne les pose ; GQ n'est lu que par l'outil RIG_Client_EditionGestionAnomaliesLOT2) : NON
///   (a) tant que l'edition n'est dans aucun groupe d'impression (DMNED_NUM_GROUPE vide) [GRP] ; groupee, elle s'imprime sur l'imprimante
///       du groupe, dans le lot du groupe : imprimante et lot sont figes.
///   (b) les exemplaires sont lus a l'impression du groupe [GRP] ; decochee, une edition prete a imprimer passe emise a l'enregistrement
///       (« P sans impression -> E », [SAV]) -- c'est le geste « annuler » du detail d'un lot differe de RIG v2 [DIF].
///   (c) une edition en P est toujours dans un groupe ([SVC] :162-167).
///
/// ============================================================ LE RATTACHEMENT DE L'AFFAIRE A SES DEMANDES
/// RIG v2 : les editions d'un dossier RCS dans sa vue (PROC_VDOSSIER) sont celles des demandes du dossier, « DEMANDE INNER JOIN
/// DEMANDE_EDITION ... WHERE DMND_ID_DSRCS = <id du dossier> » (DemandeEdition.GetIEDITION_VGEDByDossierRCS, DemandeEdition.cs:3148-3157).
/// V3 : le dossier RCS est rec.DossierRcs (Id = DSSRC_ID_DSRCS, Serveur/Recopie/FichesV3.cs:52, :110), trouve par les deux numeros que
/// porte une affaire de la vue du dossier (Pont/PlanTravail.cs, Dossier(Numero, Siren)) et toute ligne du tableau « Ouvrir un dossier »
/// lu dans la base (Serveur/Socle/EcransMain/LectureDossiersOuverts.cs) : le NUMERO DE GESTION (DSSRC_NUM_GESTION) ET le SIREN
/// (DSSRC_SIREN ; un dossier sans SIREN se demande avec un SIREN vide). Pas le seul numero indicatif de la demande (DMND_NUM_INDICATIF) :
/// un texte libre de 14 caracteres que RIG v2 remplit aussi du role d'une instance (Instance.CreateDemande, cite par EditionsV2.cs) ou du
/// numero d'un non-inscrit (NonInscrit.cs:895, « ni ») ; la V2 ne le lit que pour les relances des surveillances (OPE_VGED.cs:537-541).
/// UNE AFFAIRE DE DEMONSTRATION (FondsDemo de Pont/PlanTravail.cs : 004151, 004176...) n'est rattachee a rien : son couple numero + SIREN
/// n'est pas un dossier de la base, et une demande qui porterait son numero en indicatif n'est pas lue (le banc le verifie).
/// A SAVOIR (lot 3) : avec le serveur, « Ouvrir » n'ouvre aucune affaire (Pont/EcranOuvertureDossierBase.cs, SansEcritureV2) ; les
/// affaires de la vue du dossier viennent encore de la demonstration et du registre local (Metier/AffairesOuvertes.cs).
///
/// NON REPRIS (nomme) : les editions sans demande (DMNED_ID_DMND vide, les registres judiciaires d'EditionsV2.DemandeEditionAsync) et
/// celles d'une affaire judiciaire (DMND_ID_AFFRE, demandes d'une instance) -- la vue du dossier n'ouvre avec le serveur que des dossiers
/// RCS ; l'agrafage, le recto verso, l'affichage avant impression et les numeros LR/LRAR, que le panneau ne montre pas.
/// </summary>
internal static class LecteurEditionsAttente
{
    /// <summary>Le nombre maximal de lignes rendues (celui des ecrans generes, ModuleEcransGeneres.Plafond).</summary>
    internal const int Plafond = ModuleEcransGeneres.Plafond;

    /// <summary>Les libelles des phases de RIG v2, au mot pres (PhaseEditionString, DemandeEditionPourServices.cs:52-86).</summary>
    internal static readonly IReadOnlyDictionary<string, string> Libelles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["I"] = "1 - Initialisation", ["IT"] = "1 - Initialisation en cours...", ["IZ"] = "1 - ERREUR en Initialisation !!!",
        ["C"] = "2 - Création", ["CT"] = "2 - Création en cours...", ["CZ"] = "2 - ERREUR lors de la Création !!!",
        ["G"] = "3 - Génération", ["GT"] = "3 - Génération en cours...", ["GZ"] = "3 - ERREUR lors de la Génération !!!",
        ["P"] = "4 - Impression", ["PT"] = "4 - Impression en cours...", ["PZ"] = "4 - ERREUR lors de l'Impression !!!",
        ["E"] = "5 - Emise / Terminée", ["EZ"] = "5 - ERREUR",
    };

    /// <summary>Les phases en attente ou un changement est encore pris en compte (tableau de l'en-tete).</summary>
    internal static readonly IReadOnlySet<string> PhasesModifiables = new HashSet<string>(StringComparer.Ordinal) { "C", "CZ", "I", "IZ", "G", "GZ", "P", "PZ" };

    /// <summary>Les phases en attente mais en cours de traitement : rien n'y est modifiable ([ENC] de l'en-tete).</summary>
    internal static readonly IReadOnlySet<string> PhasesEnCours = new HashSet<string>(StringComparer.Ordinal) { "CT", "IT", "GT", "PT" };

    /// <summary>Le SIREN tel que la base l'ecrit : ses chiffres (l'ecran l'espace, « 109 678 235 »).</summary>
    internal static string Siren(string? siren) => new((siren ?? "").Where(char.IsAsciiDigit).ToArray());

    /// <summary>Le dossier RCS de l'affaire : son numero de gestion ET son SIREN (en-tete, le rattachement) ; relu par l'ecriture des
    /// changements (EcrivainEditionsAttente.cs, lot 2).</summary>
    internal const string RequeteDossier = """
        SELECT TOP (1) s.Id FROM rec.DossierRcs AS s WHERE s.NumeroGestion = @numero AND ISNULL(s.Siren, '') = @siren ORDER BY s.Id
        """;

    /// <summary>Les demandes d'edition en attente du dossier (DMND_ID_DSRCS, GetIEDITION_VGEDByDossierRCS), avec le groupe d'impression
    /// de chacune (son lot et son imprimante, [GRP]) et sa ligne Tribunal digital (la premiere, DETD_ID_DMNED).</summary>
    private static readonly string RequeteEditions = $"""
        SELECT TOP (@plafond) e.DMNED_ID_DMNED, e.DMNED_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_CODE_PROSS,
               e.DMNED_DESIGNATION_DESTINATAIRE, e.DMNED_BLOC_ADRESSE_DESTINATAIRE, e.DMNED_TYPE_PAPIER, e.DMNED_LIBELLE_DOCUMENT,
               e.DMNED_PHASE_TRAITEMENT, e.DMNED_LOT, e.DMNED_NUM_GROUPE, g.GPIMP_NOM_LOT, g.GPIMP_NOM_IMPRIMANTE,
               e.DMNED_IMPRESSION, e.DMNED_NOMBRE_EXEMPLAIRE, e.DMNED_IMPRIMANTE,
               e.DMNED_ENVOI_AU_COFFRE, e.DMNED_NOM_COFFRE_FORT, e.DMNED_CODE_CFECP,
               e.DMNED_ENVOI_PAR_MAIL, e.DMNED_ADRESSE_MAIL_DESTINATAIRE,
               e.DMNED_TRIBUNAL_DIGITAL_NATURE_DOC, t.DETD_ID_DETD, t.DETD_SIREN, t.DETD_IDENUM_ID,
               COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = d.DMND_ID_DMND
        LEFT JOIN v2.GROUPE_IMPRESSION AS g ON g.GPIMP_NUM_GROUPE = e.DMNED_NUM_GROUPE
        OUTER APPLY (SELECT TOP (1) x.DETD_ID_DETD, x.DETD_SIREN, x.DETD_IDENUM_ID FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL AS x
                     WHERE x.DETD_ID_DMNED = e.DMNED_ID_DMNED ORDER BY x.DETD_ID_DETD) AS t
        WHERE d.DMND_ID_DSRCS = @dossier
          AND e.DMNED_PHASE_TRAITEMENT IN ({string.Join(", ", PhasesModifiables.Concat(PhasesEnCours).Order(StringComparer.Ordinal).Select(p => $"'{p}'"))})
        ORDER BY d.DMND_ID_DMND, e.DMNED_DESIGNATION_DESTINATAIRE, e.DMNED_ID_DMNED
        """;

    /// <summary>Les editions en attente de l'affaire <paramref name="numero"/> au SIREN <paramref name="siren"/> ; non rattachee (aucune
    /// ligne, le motif) si la base n'a pas ce dossier RCS.</summary>
    internal static async Task<EditionsAttenteLues> LireAsync(SqlConnection baseGreffe, string? numero, string? siren, CancellationToken ct,
                                                             int plafond = Plafond)
    {
        var n = (numero ?? "").Trim();
        var s = Siren(siren);
        int? dossier = null;
        if (n.Length > 0)
        {
            await using var r = await LectureV2.LireAsync(baseGreffe, RequeteDossier, ct, new SqlParameter("@numero", n), new SqlParameter("@siren", s));
            if (await r.ReadAsync(ct)) dossier = r.GetInt32(0);
        }
        if (dossier is not { } id) return new EditionsAttenteLues(n, false, [], 0, MotifNonRattachee(n, s));

        var lignes = new List<EditionAttenteLue>();
        var total = 0;
        await using (var r = await LectureV2.LireAsync(baseGreffe, RequeteEditions, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@dossier", id)))
        {
            while (await r.ReadAsync(ct))
            {
                total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
                lignes.Add(Ligne(r));
            }
        }
        return new EditionsAttenteLues(n, true, [.. lignes], total, null, await ImprimantesAsync(baseGreffe, ct), await CoffresFortsAsync(baseGreffe, ct));
    }

    /// <summary>La table v2.<paramref name="table"/> porte toutes les <paramref name="colonnes"/> (table ou vue de la base). Une base qui
    /// ne les a pas toutes -- un banc dont les jeux creent la table avec d'autres colonnes -- n'en lit rien : un SELECT qui nomme une
    /// colonne ou une table absente echoue.</summary>
    private static async Task<bool> ColonnesPresentesAsync(SqlConnection baseGreffe, CancellationToken ct, string table, params string[] colonnes)
    {
        var n = await LectureV2.ValeurAsync(baseGreffe, $"""
            SELECT COUNT(*) FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(N'v2.{table}')
              AND c.name IN ({string.Join(", ", colonnes.Select(c => $"N'{c}'"))})
            """, ct);
        return Convert.ToInt32(n, CultureInfo.InvariantCulture) == colonnes.Length;
    }

    /// <summary>
    /// Les imprimantes du greffe que le tableau des editions de RIG v2 propose et accepte, suggerees par le panneau pendant la saisie :
    /// TableauEditionLot3Parametre._ChargerImprimantes (RIG\DLL\RigAutomate\TABLEAU_parametres\TableauEditionLot3Parametre.cs:93-102),
    /// la liste que relit le controle _IsImprimanteExists (OPE_TAB_LOT3.cs:740-747) -- les imprimantes PostScript ACTIVES (IMPRIMANTE_PS,
    /// R_IMPRIMANTE_VALEUR : ImprimanteLot1.cs:32-35), puis toutes les imprimantes d'edition (IMPRIMANTE_EDITION, IMPED_NOM_LOGIQUE :
    /// ImprimanteLot2.cs:172-175). Sans doublon, la casse ignoree comme le controle (ToUpper). Une base sans ces tables (un banc) n'en a
    /// aucune : chacune se cherche avant d'etre lue (un SELECT qui nomme une table absente echoue).
    /// </summary>
    internal static async Task<string[]> ImprimantesAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT o.name FROM sys.objects AS o WHERE o.schema_id = SCHEMA_ID('v2') AND o.type IN ('U', 'V', 'SN')
              AND o.name IN ('IMPRIMANTE_PS', 'IMPRIMANTE_EDITION')
            """, ct))
            while (await r.ReadAsync(ct)) tables.Add(r.GetString(0));
        var imprimantes = new List<string>();
        async Task LireAsync(string table, string requete)
        {
            if (!tables.Contains(table)) return;
            await using var r = await LectureV2.LireAsync(baseGreffe, requete, ct);
            while (await r.ReadAsync(ct))
                if (FormeLigne.Texte(r, "Nom") is { Length: > 0 } nom && !imprimantes.Contains(nom, StringComparer.OrdinalIgnoreCase))
                    imprimantes.Add(nom);
        }
        await LireAsync("IMPRIMANTE_PS", "SELECT R_IMPRIMANTE_VALEUR AS Nom FROM v2.IMPRIMANTE_PS WHERE R_IMPRIMANTE_ACTIVATION = 1 ORDER BY R_IMPRIMANTE_VALEUR");
        await LireAsync("IMPRIMANTE_EDITION", "SELECT IMPED_NOM_LOGIQUE AS Nom FROM v2.IMPRIMANTE_EDITION ORDER BY IMPED_NOM_LOGIQUE");
        return [.. imprimantes];
    }

    /// <summary>
    /// Les coffres-forts que le greffe connait, proposes par le menu « Ajouter un coffre-fort » du panneau (demande du 05/12/2026) : ceux
    /// des destinataires institutionnels (DTINS_NOM_COFFRE, titulaire DTINS_LIBELLE) et des mandataires de procedure collective
    /// (MNDPC_NOM_COFFRE, titulaire civilite nom complement), la liste que l'outil de controle des coffres de RIG v2 relit
    /// (Judiciaire\Outils\VerifCoffreFort\frmVerifCoffre.cs:240-246). Un coffre par nom (la casse ignoree), ses titulaires sans doublon ;
    /// par nom. Une table qui n'a pas ses colonnes n'en donne aucun (ColonnesPresentesAsync).
    /// </summary>
    internal static async Task<CoffreFortGreffe[]> CoffresFortsAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        var coffres = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        async Task LireAsync(string table, string[] colonnes, string requete)
        {
            if (!await ColonnesPresentesAsync(baseGreffe, ct, table, colonnes)) return;
            await using var r = await LectureV2.LireAsync(baseGreffe, requete, ct);
            while (await r.ReadAsync(ct))
            {
                if (FormeLigne.Texte(r, "Nom") is not { Length: > 0 } nom) continue;
                if (!coffres.TryGetValue(nom, out var titulaires)) coffres[nom] = titulaires = [];
                var titulaire = string.Join(' ', FormeLigne.Texte(r, "Titulaire").Split(' ', StringSplitOptions.RemoveEmptyEntries));
                if (titulaire.Length > 0 && !titulaires.Contains(titulaire, StringComparer.OrdinalIgnoreCase)) titulaires.Add(titulaire);
            }
        }
        await LireAsync("DESTINATAIRE_INSTITUTIONNEL", ["DTINS_NOM_COFFRE", "DTINS_LIBELLE"], """
            SELECT DTINS_NOM_COFFRE AS Nom, DTINS_LIBELLE AS Titulaire FROM v2.DESTINATAIRE_INSTITUTIONNEL
            WHERE LTRIM(RTRIM(ISNULL(DTINS_NOM_COFFRE, ''))) <> '' ORDER BY DTINS_NOM_COFFRE, DTINS_LIBELLE
            """);
        await LireAsync("MANDATAIRE_PC", ["MNDPC_NOM_COFFRE", "MNDPC_CIVILITE", "MNDPC_NOM", "MNDPC_COMPLEMENT_NOM"], """
            SELECT MNDPC_NOM_COFFRE AS Nom, CONCAT(MNDPC_CIVILITE, ' ', MNDPC_NOM, ' ', MNDPC_COMPLEMENT_NOM) AS Titulaire FROM v2.MANDATAIRE_PC
            WHERE LTRIM(RTRIM(ISNULL(MNDPC_NOM_COFFRE, ''))) <> '' ORDER BY MNDPC_NOM_COFFRE, MNDPC_NOM
            """);
        return [.. coffres.OrderBy(c => c.Key, StringComparer.OrdinalIgnoreCase).Select(c => new CoffreFortGreffe(c.Key, [.. c.Value]))];
    }

    /// <summary>Pourquoi l'affaire <paramref name="numero"/> au SIREN <paramref name="siren"/> (ses chiffres) n'est rattachee a rien : le
    /// motif de la lecture, et le refus de l'ecriture des changements (EcrivainEditionsAttente.cs, lot 2).</summary>
    internal static string MotifNonRattachee(string numero, string siren)
        => $"Aucun dossier RCS de la base du greffe ne porte le numéro de gestion « {numero} » avec le SIREN « {siren} » : " +
           "l'affaire n'est rattachée à aucune demande d'édition.";

    /// <summary>Une demande d'edition, ses canaux et ce qui y est encore modifiable (tableau de l'en-tete).</summary>
    private static EditionAttenteLue Ligne(SqlDataReader r)
    {
        string T(string colonne) => FormeLigne.Texte(r, colonne);
        bool Coche(string colonne) => r[colonne] is bool b && b;
        var phase = T("DMNED_PHASE_TRAITEMENT");
        var modifiable = PhasesModifiables.Contains(phase);
        var groupe = T("DMNED_NUM_GROUPE");
        var groupee = groupe.Length > 0;
        var imprimante = groupee && T("GPIMP_NOM_IMPRIMANTE") is { Length: > 0 } duGroupe ? duGroupe : T("DMNED_IMPRIMANTE");
        var lot = T("DMNED_LOT") is { Length: > 0 } l ? l : T("GPIMP_NOM_LOT");
        int? exemplaires = r["DMNED_NOMBRE_EXEMPLAIRE"] is DBNull ? null : Convert.ToInt32(r["DMNED_NOMBRE_EXEMPLAIRE"], CultureInfo.InvariantCulture);
        var tribunal = r["DETD_ID_DETD"] is not DBNull;
        return new EditionAttenteLue(
            Convert.ToInt32(r["DMNED_ID_DMNED"], CultureInfo.InvariantCulture),
            r["DMNED_ID_DMND"] is DBNull ? null : Convert.ToInt32(r["DMNED_ID_DMND"], CultureInfo.InvariantCulture),
            T("DMND_NUM_DEMANDE"), T("DMND_CODE_PROSS"),
            new DestinataireAttente(T("DMNED_DESIGNATION_DESTINATAIRE"), T("DMNED_BLOC_ADRESSE_DESTINATAIRE"), T("DMNED_TYPE_PAPIER")),
            T("DMNED_LIBELLE_DOCUMENT"), phase, Libelles.GetValueOrDefault(phase, phase), PhasesEnCours.Contains(phase), lot, groupe,
            new ImpressionAttente(Coche("DMNED_IMPRESSION"), exemplaires, imprimante, modifiable, modifiable && !groupee),
            new CanalAttente(Coche("DMNED_ENVOI_AU_COFFRE"), T("DMNED_NOM_COFFRE_FORT"), T("DMNED_CODE_CFECP"), modifiable),
            new CanalAttente(Coche("DMNED_ENVOI_PAR_MAIL"), T("DMNED_ADRESSE_MAIL_DESTINATAIRE"), "", modifiable),
            new CanalAttente(tribunal, T("DETD_SIREN") is { Length: > 0 } sirenTd ? sirenTd : T("DETD_IDENUM_ID"),
                             T("DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"), modifiable));
    }
}
