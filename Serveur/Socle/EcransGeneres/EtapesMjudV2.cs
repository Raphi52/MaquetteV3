using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES DEUX ETAPES DE PROC_MJUD QUE XAFF N'A PAS (lot 42 du plan-0b5d53ce, 10/12/2026) : le courrier divers et la reclamation, ecrits par
/// EcrivainInstanceJudiciaire.cs dans la transaction et le journal des gestes du socle.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
/// 1. LE COURRIER DIVERS -- « Courrier Divers (Dont Réclamation) » (ETP_COURRIER_RECLAMATION, PROC_MJUD.Designer.cs:28, :72-79 ;
///    RIG\DLL\EtapeJudiciaire\Rig_Etape_Instance\ENTITE_JUDICIAIRE (ALL)\Saisie\ETP_COURRIER_RECLAMATION\OPE_COURRIER_RECLAMATION.cs), le meme
///    que celui de la PC (CourrierJudiciairePcV2.cs, lot 30), sur l'INSTANCE :
///    - les modeles proposes (ULT_COMBO_COURRIER_JUDICIAIRE.SetFiltreEntite, Rig_Ult_Metier\COMBO\JUDICIAIRE\ULT_COMBO_COURRIER_JUDICIAIRE.cs :
///      les types s'ajoutent) : ceux de l'INSTANCE, d'une INSTANCE_PREVENTION pour une instance de type PR, de la PROCEDURE_COLLECTIVE et de
///      la PREVENTION liees (OPE_COURRIER_RECLAMATION.cs:36-50) ; actifs ;
///    - le destinataire (RefreshListDestinataires, :78-101) : « DI », « AUTRE », ou un destinataire de la liste de l'instance (INS_ALL, et
///      PC_ALL / PRV_ALL de la PC ou de la prevention liee : EditionsEvenementV2.ListeAsync avec ses acteurs) ;
///    - la source de l'edition (:244-317) selon le type du modele : l'instance (« INSTANCE », INSTN_NUMERO_SOURCE), la PC liee (« PROC_COLL »)
///      ou la prevention liee (« PREVENTION ») ; un modele d'un autre type (INSTANCE_PREVENTION) : source vide, comme RIG v2 (default: break) ;
///      le libelle de la source : le nom de la demande (EntiteMere.NomDemande ; RIG_DEV, D2631000054 : DMNED_LIBELLE_SOURCE = DMND_NOM) ;
///    - l'edition : CourrierJudiciairePcV2.EcrireAsync (parametre du modele, imprimee, HAS_OBSERVATION et NUM_DEMANDE ; RIG_DEV, edition
///      4445220 « Courrier libre » de la MJUD D2631000054 : source INSTANCE, destinataire PART_POD 64023 « Me ROUGEOT Alain » et son bloc adresse).
/// 2. LA RECLAMATION -- « Réclamation / Refus » (ETP_RECLAM_REFUS, PROC_MJUD.Designer.cs:30, :90-99 ; RIG\DLL\EtapeRCS\Rig_Etape_Demande\
///    ETP_RECLAM_REFUS) :
///    - « Refuser » n'existe pas sur une instance existante (CanRefuser, ETP_RECLAM_REFUS.cs:104-108 : seulement sans entite judiciaire en
///      base ; EntiteJudiciaire = l'instance de MJUD, :28-31) ; « Mettre en attente » non plus (MetierMasqueBoutonAttendre, vrai par defaut,
///      :139-145) : seule « Réclamer » ;
///    - le motif : un CODE_MOTIF ouvert a la reclamation RCS (OPE_MOTIF_EVT.cs:264-276, le cas « default » des processus : R_CODEMOTIF_RCS_RECL)
///      -- ReclamationRefusV2.MotifAsync ;
///    - l'evenement attendu « JURECLAM » d'un processus judiciaire (ULT_COMBO_TYPE_EVENEMENT.cs:22-29, combo cache), son detail N et son motif
///      (ReclamationRefusV2.EcrireAsync) ;
///    - RIEN D'AUTRE n'est enregistre : une etape n'est traitee qu'a la validation (Etape.DoDoitEtreTraitee, RigAutomate\Etape.Moteur.cs:665-
///      672) ; la V3 refuse donc une reclamation accompagnee d'autres saisies, au lieu de les perdre ;
///    - la demande MJUD a l'etat « N » (Processus.Reclamer), qui verrouille l'instance (Demande.GetOldLock : etats W, I, N) ;
///    - la lettre (_ReclamationRefusJudiciaire, ETP_RECLAM_REFUS.cs:337-447) : MJUD_RECL, « lettre de réclamation », source l'instance, au
///      postulant du demandeur sinon au demandeur (entite PART_AVD, :353-371 -- l'entite PART_AVD de la liste de l'instance) ; avec la case
///      LRAR (chkLRAR, OPE_MOTIF_EVT.cs:34-36) : MJUD_RECL_LRAR, « lettre de réclamation - LRAR », MODE_ENVOI LRAR, et l'imprime JLRAR (:384-439)
///      au meme destinataire, libelle « <LIBELLE_DOCUMENT de MJUD_RECL_LRAR> - Imprimé LR La Poste », ses lots « USER » remplaces par le compte
///      et vides s'ils ne sont pas des lots actifs (:388-410) ;
///    - LA REPRISE de la demande reclamee : RIG v2 la rouvre depuis la liste des demandes (Instance.Lock la laisse passer, c'est la sienne) ;
///      ouvrir MJUD sur l'instance reste bloque (le verrou, VerrouDemandeV2). La V3 garde ce verrou sur toute la fiche, sauf l'etape
///      « Réclamation ou refus » quand son seul verrou est cette demande MJUD « N » : une saisie dans cette etape la reprend. Valider exige la date de
///      reception (OPE_MOTIF_EVT : la case « survenu » de chaque motif, :215-219 -- la V3 les passe survenus) : la date sur le dernier detail,
///      les motifs survenus (ReclamationRefusV2.ReceptionAsync), la demande « V » (DepotsRcsV2.ReprendreDemandeAsync), sa date de validation et
///      la ligne du rapport de cette session (CreationV2.LigneRapportAsync). Reclamer a nouveau : un detail N de plus, la date de reception
///      sur le precedent, une nouvelle lettre.
/// Mesure (copie de dev rigv3_rep_RIGDEV_v3_20261204_110028, 10/12/2026) : 43 demandes MJUD, 11 courriers divers (3801_FICHE_INSTANCE 9, la
/// derniere le 06/11/2026 ; LOT2_COURRIER_LIBRE 2) ; aucun evenement attendu JURECLAM (0 sur 448) : la reclamation de MJUD n'y est pas jouee.
/// </summary>
internal static class EtapesMjudV2
{
    // =============================================================================================== L'INSTANCE

    /// <summary>Ce que les deux etapes lisent de l'instance.</summary>
    internal sealed record InstanceMjud(int Id, string Role, string TypeInstance, string? NumeroSource, int? IdPc, int? IdPrevention);

    internal static async Task<InstanceMjud?> InstanceAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var c = new SqlCommand("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(N'v2.INSTANCE')", cn, tx))
        await using (var r = await c.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) cols.Add(r.GetString(0));
        string C(string col, string type = "int") => cols.Contains(col) ? $"i.{col}" : $"CAST(NULL AS {type})";
        await using var cmd = new SqlCommand($"""
            SELECT i.INSTN_NUM_ROLE, {C("INSTN_TYPE_INSTANCE", "varchar(2)")} AS TypeInstance, {C("INSTN_NUMERO_SOURCE", "varchar(36)")} AS Source,
                   {C("INSTN_ID_PRCLL")} AS Pc, {C("INSTN_ID_PREVE")} AS Prevention
            FROM v2.INSTANCE AS i WHERE i.INSTN_ID_INSTN = @id
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        if (!await l.ReadAsync(ct)) return null;
        int? Id(string col) => l[col] is DBNull ? null : Convert.ToInt32(l[col], CultureInfo.InvariantCulture);
        return new InstanceMjud(id, FormeLigne.Texte(l, "INSTN_NUM_ROLE").Trim(), FormeLigne.Texte(l, "TypeInstance").Trim(),
            l["Source"] is string s && s.Trim().Length > 0 ? s.Trim() : null, Id("Pc"), Id("Prevention"));
    }

    // =============================================================================================== 1. LE COURRIER DIVERS

    /// <summary>Les types de modele proposes pour l'instance (SetFiltreEntite, dans l'ordre ou RIG v2 les ajoute).</summary>
    private static List<string> TypesModeles(InstanceMjud i)
    {
        var types = new List<string> { "INSTANCE" };
        if (i.TypeInstance == "PR") types.Add("INSTANCE_PREVENTION");
        if (i.IdPc is not null) types.Add("PROCEDURE_COLLECTIVE");
        if (i.IdPrevention is not null) types.Add("PREVENTION");
        return types;
    }

    /// <summary>Les modeles proposes (actifs, d'un type de l'instance) ; <paramref name="code"/> : ce modele, quels que soient son type et son etat.
    /// Table absente : aucun.</summary>
    internal static async Task<List<CourrierJudiciairePcV2.Modele>> ModelesAsync(SqlConnection cn, SqlTransaction? tx, InstanceMjud i, CancellationToken ct,
        string? code = null)
    {
        var modeles = new List<CourrierJudiciairePcV2.Modele>();
        await using (var existe = new SqlCommand("SELECT OBJECT_ID(N'v2.COURRIER_JUDICIAIRE')", cn, tx))
            if (await existe.ExecuteScalarAsync(ct) is null or DBNull) return modeles;
        var types = TypesModeles(i);
        await using var cmd = new SqlCommand($"""
            SELECT COUJU_CODE, COUJU_LIBELLE, COUJU_CODE_PRMED, CONVERT(bit, ISNULL(COUJU_WITH_DEST, 0)) AS AvecDest,
                   CONVERT(bit, ISNULL(COUJU_ACTIF, 0)) AS Actif, COUJU_TYPE_ENTITE
            FROM v2.COURRIER_JUDICIAIRE
            WHERE {(code is null ? $"COUJU_ACTIF = 1 AND COUJU_TYPE_ENTITE IN ({string.Join(", ", types.Select((_, k) => $"@t{k}"))})" : "COUJU_CODE = @c")}
            ORDER BY COUJU_CODE
            """, cn, tx);
        for (var k = 0; k < types.Count; k++) cmd.Parameters.AddWithValue($"@t{k}", types[k]);
        cmd.Parameters.Add(new SqlParameter("@c", (object?)code ?? DBNull.Value));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            modeles.Add(new CourrierJudiciairePcV2.Modele(FormeLigne.Texte(r, "COUJU_CODE").Trim(), FormeLigne.Texte(r, "COUJU_LIBELLE").Trim(),
                r["COUJU_CODE_PRMED"] is string prmed && prmed.Trim().Length > 0 ? prmed.Trim() : null, r["AvecDest"] is true, r["Actif"] is true,
                FormeLigne.Texte(r, "COUJU_TYPE_ENTITE").Trim()));
        return modeles;
    }

    /// <summary>Les lignes du tableau « Courriers proposés » : « Code », « Courrier », « Destinataire ».</summary>
    internal static async Task<string[][]> LignesModelesAsync(SqlConnection cn, InstanceMjud i, CancellationToken ct)
        => [.. (await ModelesAsync(cn, null, i, ct)).Select(m => new[] { m.Code, m.Libelle, m.AvecDestinataire ? "à choisir" : "document interne" })];

    private static IssueGeste Rouge(string section, string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(section, libelle, message)]);

    private static string Saisi(GesteEnCours geste, string section, string champ) => (geste.Valeur(section, champ) ?? "").Trim();

    /// <summary>
    /// LE COURRIER SAISI, controle avant toute ecriture (chaque refus met son champ en rouge) -- les controles de la PC
    /// (CourrierJudiciairePcV2.PreparerAsync) sur les modeles et la liste de l'instance. Rend (null, null) quand rien n'est saisi. Le libelle de
    /// la source (le nom de la demande) se pose a l'ecriture, la demande ecrite.
    /// </summary>
    internal static async Task<(CourrierJudiciairePcV2.CourrierPrevu? Prevu, IssueGeste? Refus)> PreparerCourrierAsync(GesteEnCours geste, InstanceMjud i,
        CancellationToken ct)
    {
        const string s = CourrierJudiciairePcV2.Section;
        var code = Saisi(geste, s, CourrierJudiciairePcV2.ChampCourrier);
        var destinataire = Saisi(geste, s, CourrierJudiciairePcV2.ChampDestinataire);
        var designationAutre = Saisi(geste, s, CourrierJudiciairePcV2.ChampDesignationAutre);
        var adresseAutre = Saisi(geste, s, CourrierJudiciairePcV2.ChampAdresseAutre);
        var courrielAutre = Saisi(geste, s, CourrierJudiciairePcV2.ChampCourrielAutre);
        var autre = destinataire.Equals(CourrierJudiciairePcV2.Autre, StringComparison.OrdinalIgnoreCase);
        // Les champs du destinataire « AUTRE » ne sont visibles que pour lui (OPE_COURRIER_RECLAMATION.cs:214-218).
        if (!autre && new[] { (CourrierJudiciairePcV2.ChampDesignationAutre, designationAutre), (CourrierJudiciairePcV2.ChampAdresseAutre, adresseAutre),
                              (CourrierJudiciairePcV2.ChampCourrielAutre, courrielAutre) }.FirstOrDefault(c => c.Item2.Length > 0) is { Item1: { } champAutre })
            return (null, Rouge(s, champAutre, $"« {champAutre} » ne vaut que pour le destinataire « {CourrierJudiciairePcV2.Autre} » (RIG v2 : « Autre destinataire ») : " +
                                               $"videz-le, ou choisissez « {CourrierJudiciairePcV2.Autre} » dans « {CourrierJudiciairePcV2.ChampDestinataire} »."));
        if (code.Length == 0 && destinataire.Length == 0) return (null, null);
        if (code.Length == 0)
            return (null, Rouge(s, CourrierJudiciairePcV2.ChampCourrier, $"« {CourrierJudiciairePcV2.ChampCourrier} » est obligatoire pour éditer un courrier " +
                                                                          $"(RIG v2 : « Type courrier ») : choisissez-le, ou videz « {CourrierJudiciairePcV2.ChampDestinataire} »."));
        var proposes = await ModelesAsync(geste.Base, geste.Transaction, i, ct);
        var liste = proposes.Count == 0 ? "aucun." : string.Join(", ", proposes.Select(m => m.Code)) + ".";
        if ((await ModelesAsync(geste.Base, geste.Transaction, i, ct, code)).FirstOrDefault() is not { } modele)
            return (null, Rouge(s, CourrierJudiciairePcV2.ChampCourrier,
                $"Le courrier « {code} » n'existe pas dans la base du greffe (COURRIER_JUDICIAIRE). Courriers proposés pour l'instance {i.Role} : {liste}"));
        if (!modele.Actif || !TypesModeles(i).Contains(modele.TypeEntite))
            return (null, Rouge(s, CourrierJudiciairePcV2.ChampCourrier,
                $"Le courrier « {modele.Code} » n'est pas proposé pour l'instance {i.Role} ({(modele.Actif ? $"courrier d'une entité {modele.TypeEntite}" : "courrier inactif")}). " +
                $"Courriers proposés : {liste}"));
        if (modele.Parametre is null)
            return (null, Rouge(s, CourrierJudiciairePcV2.ChampCourrier,
                $"Le paramétrage du courrier judiciaire {modele.Code} - {modele.Libelle} n'a pas de code de paramètre d'édition : RIG v2 ne l'édite pas. Merci de contacter AMITEL."));
        if (await EditionsV2.ParametreAsync(geste, modele.Parametre, ct) is not { } parametre)
            return (null, Rouge(s, CourrierJudiciairePcV2.ChampCourrier,
                $"Le paramètre d'édition {modele.Parametre} du courrier {modele.Code} n'existe pas dans la base du greffe : RIG v2 ne peut pas éditer ce courrier."));

        EditionsEvenementV2.Destinataire? retenu = null;
        string? corps = null;
        if (!modele.AvecDestinataire)
        {
            if (destinataire.Length > 0 && !destinataire.Equals(CourrierJudiciairePcV2.DocumentInterne, StringComparison.OrdinalIgnoreCase))
                return (null, Rouge(s, CourrierJudiciairePcV2.ChampDestinataire,
                    $"Le courrier {modele.Code} n'a pas de destinataire (COUJU_WITH_DEST) : RIG v2 l'adresse au document interne (« {CourrierJudiciairePcV2.DocumentInterne} »). Videz ce champ."));
        }
        else if (destinataire.Length == 0)
            return (null, Rouge(s, CourrierJudiciairePcV2.ChampDestinataire,
                $"Le destinataire du courrier {modele.Code} est obligatoire : « {CourrierJudiciairePcV2.DocumentInterne} » (document interne), « {CourrierJudiciairePcV2.Autre} » " +
                "ou un destinataire de la liste de l'instance (« PART_POD », « PART_D », « CODE/valeur »)."));
        else if (autre)
        {
            // Le destinataire « AUTRE » (:331-358) : designation et adresse obligatoires (Designer:94, :104) ; courriels facultatifs (ULT_TEXT_MULTIMAIL).
            if (designationAutre.Length == 0)
                return (null, Rouge(s, CourrierJudiciairePcV2.ChampDesignationAutre,
                    $"« {CourrierJudiciairePcV2.ChampDesignationAutre} » est obligatoire pour le destinataire « {CourrierJudiciairePcV2.Autre} » (RIG v2 : « Désignation »)."));
            var lignesAdresse = adresseAutre.Split(['\n', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (lignesAdresse.Length == 0)
                return (null, Rouge(s, CourrierJudiciairePcV2.ChampAdresseAutre,
                    $"« {CourrierJudiciairePcV2.ChampAdresseAutre} » est obligatoire pour le destinataire « {CourrierJudiciairePcV2.Autre} » (RIG v2 : « Adresse ») : une ligne " +
                    "par ligne de l'adresse, le code postal et la localité sur la dernière."));
            var courriels = courrielAutre.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (courriels.FirstOrDefault(m => !System.Text.RegularExpressions.Regex.IsMatch(m, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) is { } invalide)
                return (null, Rouge(s, CourrierJudiciairePcV2.ChampCourrielAutre,
                    $"« {CourrierJudiciairePcV2.ChampCourrielAutre} » : l'adresse « {invalide} » n'est pas une adresse de courriel valide."));
            retenu = new EditionsEvenementV2.Destinataire
            {
                ParDefaut = "1", Libelle = designationAutre, Adresse = string.Join("|", lignesAdresse), Email = string.Join(";", courriels),
            };
            // L'envoi par courriel (:346-361) : le corps, lu avant toute ecriture.
            if (courriels.Length > 0)
                corps = "Bonjour, \r\n \r\nVous trouverez en pièce jointe le Document '" + modele.Libelle + "'\r\n  \r\nLe Greffier.\r\n \r\n"
                        + (await CourrierJudiciairePcV2.SignatureJudiciaireAsync(geste, ct)).Replace("<br>", "\r\n").Replace("<br />", "\r\n");
        }
        else if (!destinataire.Equals(CourrierJudiciairePcV2.DocumentInterne, StringComparison.OrdinalIgnoreCase))
        {
            var (lu, refus) = await DestinataireAsync(geste, i, destinataire, ct);
            if (lu is null) return (null, Rouge(s, CourrierJudiciairePcV2.ChampDestinataire, refus!));
            retenu = lu;
        }

        var (codeSource, valeurSource) = await SourceAsync(geste, i, modele.TypeEntite, ct);
        return (new CourrierJudiciairePcV2.CourrierPrevu(modele, parametre, retenu, codeSource, valeurSource, null, corps), null);
    }

    /// <summary>Un destinataire de la liste de l'instance, saisi « CODE » ou « CODE/valeur » (la liste a choix unique de RIG v2) ; le refus nomme
    /// les codes de la liste, ou les « CODE/valeur » d'un code ambigu.</summary>
    private static async Task<(EditionsEvenementV2.Destinataire? Destinataire, string? Refus)> DestinataireAsync(GesteEnCours geste, InstanceMjud i, string saisie,
        CancellationToken ct)
    {
        if (DepotsPcV2.Lignes(saisie).Skip(1).Any()) return (null, "Un seul destinataire par courrier (RIG v2 : une liste à choix unique).");
        var liste = await EditionsEvenementV2.ListeAsync(geste, new EditionsEvenementV2.Instance(i.Id, i.Role, i.NumeroSource, null, null, null),
                                                         new EditionsEvenementV2.Acteurs(true), ct);
        var barre = saisie.IndexOf('/', StringComparison.Ordinal);
        var code = (barre < 0 ? saisie : saisie[..barre]).Trim();
        var valeur = barre < 0 ? null : saisie[(barre + 1)..].Trim();
        var trouves = liste.Where(e => e.Code.Equals(code, StringComparison.OrdinalIgnoreCase)
                                       && (valeur is null || e.Valeur.Equals(valeur, StringComparison.OrdinalIgnoreCase))).ToList();
        if (trouves.Count > 1 && trouves.Select(e => (e.Code, e.Valeur)).Distinct().Count() > 1)
            return (null, $"Plusieurs destinataires « {code.ToUpperInvariant()} » dans la liste de l'instance {i.Role} : précisez lequel -- " +
                          string.Join(", ", trouves.Select(e => $"{e.Code}/{e.Valeur} ({e.Libelle})")) + ".");
        if (trouves.Count == 0)
            return (null, $"Aucun destinataire « {saisie} » dans la liste de l'instance {i.Role} (ses destinataires : " +
                          string.Join(", ", liste.Select(e => e.Code).Distinct()) + ").");
        var retenu = trouves[0].Copie();
        retenu.ParDefaut = "1";
        return (retenu, null);
    }

    /// <summary>La source de l'edition selon le type du modele (OPE_COURRIER_RECLAMATION.cs:244-317) : l'instance, la PC liee ou la prevention
    /// liee et leur numero source ; un autre type : source vide (RIG v2 n'en pose pas).</summary>
    private static async Task<(string Code, string? Valeur)> SourceAsync(GesteEnCours geste, InstanceMjud i, string typeModele, CancellationToken ct)
    {
        async Task<string?> NumeroSourceAsync(string table, string colId, string colSource, int id)
        {
            if (!(await EditionsV2.ColonnesAsync(geste, table, ct)).Contains(colSource)) return null;
            return await RelancesRsurv.Scalaire(geste, $"SELECT {colSource} FROM {table} WHERE {colId} = @id", ct, new SqlParameter("@id", id))
                is string s && s.Trim().Length > 0 ? s.Trim() : null;
        }
        return typeModele switch
        {
            "INSTANCE" => ("INSTANCE", i.NumeroSource),
            "PROCEDURE_COLLECTIVE" when i.IdPc is { } pc => ("PROC_COLL", await NumeroSourceAsync("v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", "PRCLL_NUMERO_SOURCE", pc)),
            "PREVENTION" when i.IdPrevention is { } pv => ("PREVENTION", await NumeroSourceAsync("v2.PREVENTION", "PREVE_ID_PREVE", "PREVE_NUMERO_SOURCE", pv)),
            _ => ("", null),
        };
    }

    /// <summary>
    /// ECRIT le courrier sur la demande MJUD <paramref name="idDemande"/> (CourrierJudiciairePcV2.EcrireAsync), le libelle de la source = le nom
    /// de la demande (DMND_NOM). Rend sa precision et sa trace.
    /// </summary>
    internal static async Task<(string Precision, TraceGeste Trace)> EcrireCourrierAsync(GesteEnCours geste, CourrierJudiciairePcV2.CourrierPrevu prevu,
        int idDemande, string numeroDemande, CancellationToken ct)
    {
        var nom = await RelancesRsurv.Scalaire(geste, "SELECT DMND_NOM FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@d", idDemande))
            is string n && n.Trim().Length > 0 ? n.Trim() : null;
        var c = prevu with { LibelleSource = nom };
        var id = await CourrierJudiciairePcV2.EcrireAsync(geste, c, idDemande, numeroDemande, ct);
        return ($"courrier {c.Modele.Code} - {c.Modele.Libelle} à {c.Destinataire?.Libelle ?? "document interne"} dans la liste des éditions",
                CourrierJudiciairePcV2.Trace(id, c, numeroDemande));
    }

    // =============================================================================================== 2. LA RECLAMATION

    /// <summary>La case LRAR de l'etape (chkLRAR, OPE_MOTIF_EVT.cs:34-36), au libelle des autres ecrans du plan.</summary>
    internal const string ChampRecommande = "Envoi en recommandé";

    /// <summary>Le champ en lecture qui nomme la demande reclamee a reprendre (le verrou de RIG v2), vide sans elle.</summary>
    internal const string ChampDemandeReclamee = "Demande en réclamation";

    /// <summary>Le type de l'evenement attendu d'un processus judiciaire (ULT_COMBO_TYPE_EVENEMENT.cs:22-29).</summary>
    internal const string TypeEvenement = "JURECLAM";

    internal static readonly string[] SaisiesReclamation = [.. ReclamationRefusV2.Saisies, GesteEcran.Cle(ReclamationRefusV2.Etape, ChampRecommande)];

    /// <summary>La demande MJUD reclamee de l'instance, seule a la verrouiller : son id, son numero, son evenement attendu JURECLAM.</summary>
    internal sealed record DemandeReclamee(int Id, string Numero, int? Evenement);

    /// <summary>
    /// La demande que l'ecran reprend : le verrou de l'instance (VerrouDemandeV2 : en cours, W, I ou N) est UNE seule demande, MJUD, a l'etat
    /// « N » et pas en cours. Null sinon (le verrou garde son message).
    /// </summary>
    internal static async Task<DemandeReclamee?> DemandeReclameeAsync(SqlConnection cn, SqlTransaction? tx, int idInstance, CancellationToken ct)
    {
        var lues = new List<(int Id, string Numero, string Etat, string Processus, bool EnCours)>();
        await using (var cmd = new SqlCommand($"""
            SELECT TOP (2) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_ETAT_DEMANDE, d.DMND_CODE_PROSS, CONVERT(bit, ISNULL(d.DMND_EN_COURS, 0)) AS EnCours
            FROM v2.DEMANDE AS d{(tx is null ? "" : " WITH (UPDLOCK, HOLDLOCK)")}
            JOIN v2.DOSSIER_DEMANDE AS dd ON dd.DSSDM_ID_DMND = d.DMND_ID_DMND
            WHERE dd.DSSDM_VALEUR_SEQUENCEUR = @v AND dd.DSSDM_CODE_SEQUENCEUR = @s
              AND (d.DMND_EN_COURS = 1 OR d.DMND_ETAT_DEMANDE IN ('W', 'I', 'N'))
            ORDER BY d.DMND_ID_DMND
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@v", idInstance.ToString(CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@s", VerrouDemandeV2.SequenceurInstance);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                lues.Add((r.GetInt32(0), FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim(), FormeLigne.Texte(r, "DMND_ETAT_DEMANDE").Trim(),
                          FormeLigne.Texte(r, "DMND_CODE_PROSS").Trim(), r["EnCours"] is true));
        }
        if (lues is not [var seule] || seule.Etat != "N" || seule.Processus != "MJUD" || seule.EnCours) return null;
        int? evenement = null;
        await using (var e = new SqlCommand("""
            SELECT TOP (1) EVNAT_ID_EVNAT FROM v2.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = @d AND EVNAT_TYPE_EVENEMENT = @t ORDER BY EVNAT_ID_EVNAT
            """, cn, tx))
        {
            await using var existe = new SqlCommand("SELECT OBJECT_ID(N'v2.EVENEMENT_ATTENDU')", cn, tx);
            if (await existe.ExecuteScalarAsync(ct) is not (null or DBNull))
            {
                e.Parameters.AddWithValue("@d", seule.Id);
                e.Parameters.AddWithValue("@t", TypeEvenement);
                evenement = await e.ExecuteScalarAsync(ct) is int id ? id : null;
            }
        }
        return new DemandeReclamee(seule.Id, seule.Numero, evenement);
    }

    /// <summary>La reclamation saisie et controlee (le motif, la date de reception, la lettre recommandee).</summary>
    internal sealed record ReclamationPrevue(ReclamationRefusV2.MotifSaisi Motif, DateTime? Reception, bool Recommande, EditionsEvenementV2.Destinataire Destinataire,
                                             EditionsV2.ParametreEdition Lettre, EditionsV2.ParametreEdition? Jlrar);

    /// <summary>La decision saisie : « Réclamer » ou vide (valider), et ce qui l'accompagne.</summary>
    internal sealed record DecisionSaisie(bool Reclamer, DateTime? Reception);

    /// <summary>
    /// LA DECISION SAISIE, controlee champ par champ avant toute ecriture (les erreurs s'ajoutent a <paramref name="erreurs"/>) : « Refuser » et
    /// « Mettre en attente » n'existent pas sur MJUD ; sans « Réclamer », un motif saisi n'a pas d'effet dans RIG v2 (l'etape n'est traitee qu'avec
    /// un evenement attendu, ETP_RECLAM_REFUS.cs:285-298) -- la V3 le dit ; la date de reception ne vaut que pour reprendre une demande reclamee,
    /// et y est obligatoire pour valider.
    /// </summary>
    internal static DecisionSaisie Decision(GesteEnCours geste, DemandeReclamee? reprise, List<ChampEnErreur> erreurs)
    {
        const string e = ReclamationRefusV2.Etape;
        var decision = ReclamationRefusV2.Decision(geste);
        var motifSaisi = new[] { ReclamationRefusV2.ChampCodeMotif, ReclamationRefusV2.ChampMotif, ReclamationRefusV2.ChampMontantManquant }
            .FirstOrDefault(c => Saisi(geste, e, c).Length > 0);
        var recommande = Saisi(geste, e, ChampRecommande) is "oui" or "true" or "1";
        DateTime? reception = null;
        var texteReception = Saisi(geste, e, ReclamationRefusV2.ChampDateReception);
        if (texteReception.Length > 0)
        {
            if (DateTime.TryParseExact(texteReception, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) reception = d;
            else erreurs.Add(IssueGeste.Champ(e, ReclamationRefusV2.ChampDateReception, $"« {ReclamationRefusV2.ChampDateReception} » : date illisible ({texteReception})."));
        }
        if (decision is ReclamationRefusV2.Refuser or ReclamationRefusV2.Attendre)
            erreurs.Add(IssueGeste.Champ(e, ReclamationRefusV2.ChampDecision, decision == ReclamationRefusV2.Refuser
                ? "RIG v2 ne propose pas « Refuser » sur une instance existante (ETP_RECLAM_REFUS.cs:104-108) : « Réclamer », ou validez sans décision."
                : "RIG v2 ne propose pas « Mettre en attente » sur MJUD (MetierMasqueBoutonAttendre) : « Réclamer », ou validez sans décision."));
        else if (decision.Length > 0 && decision != ReclamationRefusV2.Reclamer)
            erreurs.Add(IssueGeste.Champ(e, ReclamationRefusV2.ChampDecision, $"« {decision} » n'est pas une décision de MJUD : « {ReclamationRefusV2.Reclamer} », ou vide pour valider."));
        var reclamer = decision == ReclamationRefusV2.Reclamer;
        if (!reclamer && decision.Length == 0)
        {
            if (motifSaisi is { } champ)
                erreurs.Add(IssueGeste.Champ(e, champ, $"Un motif ne s'enregistre qu'avec « {ReclamationRefusV2.Reclamer} » (RIG v2 n'active le bouton qu'avec un motif) : " +
                                                       $"choisissez « {ReclamationRefusV2.Reclamer} » dans « {ReclamationRefusV2.ChampDecision} », ou videz ce champ."));
            if (recommande)
                erreurs.Add(IssueGeste.Champ(e, ChampRecommande, $"« {ChampRecommande} » ne vaut que pour une lettre de réclamation : choisissez « {ReclamationRefusV2.Reclamer} », ou décochez."));
            if (reprise is not null && reception is null && texteReception.Length == 0)
                erreurs.Add(IssueGeste.Champ(e, ReclamationRefusV2.ChampDateReception,
                    $"La demande {reprise.Numero} est en réclamation : la date de réception de la réponse est obligatoire pour la valider (RIG v2 : la case « survenu » de chaque motif)."));
        }
        if (reprise is null && texteReception.Length > 0)
            erreurs.Add(IssueGeste.Champ(e, ReclamationRefusV2.ChampDateReception,
                "La date de réception ne vaut que pour reprendre une demande MJUD en réclamation : l'instance n'en a pas. Videz ce champ."));
        return new DecisionSaisie(reclamer, reception);
    }

    /// <summary>
    /// LA RECLAMATION, preparee avant toute ecriture : le motif (ReclamationRefusV2.MotifAsync, colonnes RCS), le destinataire de la lettre
    /// (l'entite PART_AVD de la liste de l'instance : le postulant du demandeur, sinon le demandeur, :353-371), le parametre de la lettre
    /// (MJUD_RECL ou MJUD_RECL_LRAR) et celui de l'imprime JLRAR. Chaque refus met son champ en rouge.
    /// </summary>
    internal static async Task<(ReclamationPrevue? Prevue, IReadOnlyList<ChampEnErreur> Erreurs)> PreparerReclamationAsync(GesteEnCours geste, InstanceMjud i,
        DateTime? reception, CancellationToken ct)
    {
        const string e = ReclamationRefusV2.Etape;
        var (motif, erreurs) = await ReclamationRefusV2.MotifAsync(geste, "R_CODEMOTIF_RCS_RECL", "R_CODEMOTIF_RCS_REF", ct);
        if (motif is null) return (null, erreurs);
        var recommande = Saisi(geste, e, ChampRecommande) is "oui" or "true" or "1";
        if (await DemandeurAsync(geste, i, ct) is not { } destinataire)
            return (null, [IssueGeste.Champ(e, ReclamationRefusV2.ChampDecision,
                $"L'instance {i.Role} n'a pas de demandeur : RIG v2 adresse la lettre de réclamation au postulant du demandeur, sinon au demandeur.")]);
        var codeLettre = recommande ? "MJUD_RECL_LRAR" : "MJUD_RECL";
        if (await EditionsV2.ParametreAsync(geste, codeLettre, ct) is not { } lettre)
            return (null, [IssueGeste.Champ(e, recommande ? ChampRecommande : ReclamationRefusV2.ChampDecision,
                $"Le paramètre d'édition {codeLettre} n'existe pas dans la base du greffe : RIG v2 n'édite pas la lettre de réclamation ({codeLettre}).")]);
        EditionsV2.ParametreEdition? jlrar = null;
        if (recommande && await EditionsV2.ParametreAsync(geste, "JLRAR", ct) is { } j) jlrar = j;
        return (new ReclamationPrevue(motif, reception, recommande, destinataire, lettre, jlrar), []);
    }

    /// <summary>
    /// Le destinataire de la lettre de reclamation (:353-371) : le premier demandeur (ETP_DEMANDEUR) -- son postulant s'il en a un (nom complet,
    /// adresse, identite = son id), sinon lui (nom complet, adresse, identite = son numero source, vide s'il n'en a pas) --, sous le code PART_AVD.
    /// Le nom, l'adresse et le courriel sont ceux de la liste de l'instance (EditionsEvenementV2.ActeursInstanceAsync : PART_POD, PART_D) ; une
    /// partie sans numero source n'y est pas : son nom (Partie.NomComplet, Partie.cs:329-336 : l'abrege d'edition de la civilite, sauf PM et ND)
    /// et son adresse se lisent ici. Null sans demandeur.
    /// </summary>
    private static async Task<EditionsEvenementV2.Destinataire?> DemandeurAsync(GesteEnCours geste, InstanceMjud i, CancellationToken ct)
    {
        var col = await EditionsV2.ColonnesAsync(geste, "v2.PARTIE", ct);
        string C(string c, string type = "int") => col.Contains(c) ? $"p.{c}" : $"CAST(NULL AS {type})";
        var abrege = (await EditionsV2.ColonnesAsync(geste, "v2.CIVILITE", ct)).Contains("R_CIVILITE_ABREGE_EDIT")
            ? "(SELECT TOP (1) c.R_CIVILITE_ABREGE_EDIT FROM v2.CIVILITE AS c WHERE c.R_CIVILITE_VALEUR = p.PRT_CIVILITE)" : "CAST(NULL AS varchar(10))";
        int? postulant, adresse;
        string source, civilite, designation, abregeCiv, courriel;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) {C("PRT_ID_MNDTR_POS")} AS Pos, {C("PRT_NUMERO_SOURCE", "varchar(36)")} AS Source, p.PRT_CIVILITE, p.PRT_DESIGNATION,
                   {abrege} AS Abrege, {C("PRT_ID_ADRBS")} AS Adresse, {C("PRT_ADRESSE_MAIL", "varchar(128)")} AS Courriel
            FROM v2.PARTIE AS p WHERE p.PRT_ID_INSTN = @i AND LEFT(p.PRT_QUALIF_PARTIE, 1) = 'D' ORDER BY p.PRT_NUM_ORDRE, p.PRT_ID_PRT
            """, ct, new SqlParameter("@i", i.Id)))
        {
            if (!await r.ReadAsync(ct)) return null;
            postulant = r["Pos"] is DBNull ? null : Convert.ToInt32(r["Pos"], CultureInfo.InvariantCulture);
            adresse = r["Adresse"] is DBNull ? null : Convert.ToInt32(r["Adresse"], CultureInfo.InvariantCulture);
            (source, civilite, designation, abregeCiv, courriel) = (FormeLigne.Texte(r, "Source").Trim(), FormeLigne.Texte(r, "PRT_CIVILITE").Trim(),
                FormeLigne.Texte(r, "PRT_DESIGNATION").Trim(), FormeLigne.Texte(r, "Abrege").Trim(), FormeLigne.Texte(r, "Courriel").Trim());
        }
        var liste = await EditionsEvenementV2.ActeursInstanceAsync(geste, i.Id, ct);
        var code = postulant is not null ? "PART_POD" : "PART_D";
        var valeur = postulant?.ToString(CultureInfo.InvariantCulture) ?? source;
        if (valeur.Length > 0 && liste.FirstOrDefault(d => d.Code == code && d.Valeur == valeur) is { } lu)
            return new EditionsEvenementV2.Destinataire
            {
                ParDefaut = "1", Code = "PART_AVD", Valeur = lu.Valeur, Libelle = lu.Libelle, Adresse = lu.Adresse, Email = lu.Email, Cle = lu.Valeur,
            };
        var nom = civilite is not ("" or "PM" or "ND") && abregeCiv.Length > 0 ? $"{abregeCiv} {designation}" : designation;
        return new EditionsEvenementV2.Destinataire
        {
            ParDefaut = "1", Code = "PART_AVD", Valeur = source, Libelle = nom, Email = courriel, Cle = source,
            Adresse = adresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "",
        };
    }

    /// <summary>Le lot d'une edition (:388-410) : « USER » remplace par le compte, en majuscules ; vide s'il n'est pas un lot actif (v2.LOT).</summary>
    private static async Task<string?> LotAsync(GesteEnCours geste, string? lot, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(lot)) return null;
        var nom = lot.Replace("USER", geste.Agent.CompteWindows, StringComparison.Ordinal).ToUpperInvariant();
        var cols = await EditionsV2.ColonnesAsync(geste, "v2.LOT", ct);
        if (!cols.Contains("LOT_NOM")) return null;
        return await RelancesRsurv.Scalaire(geste, cols.Contains("LOT_ACTIF") ? "SELECT 1 FROM v2.LOT WHERE LOT_NOM = @l AND LOT_ACTIF = 1" : "SELECT 1 FROM v2.LOT WHERE LOT_NOM = @l",
                   ct, new SqlParameter("@l", nom)) is null or DBNull ? null : nom;
    }

    /// <summary>Le parametre texte <paramref name="colonne"/> d'un parametre d'edition (PRMED_LOT, PRMED_LOT_LRAR...), null s'il manque.</summary>
    private static async Task<string?> ParametreTexteAsync(GesteEnCours geste, string code, string colonne, CancellationToken ct)
        => (await EditionsV2.ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct)).Contains(colonne)
           && await RelancesRsurv.Scalaire(geste, $"SELECT {colonne} FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @c", ct, new SqlParameter("@c", code)) is string v
           && v.Trim().Length > 0 ? v.Trim() : null;

    /// <summary>
    /// ECRIT la reclamation de la demande <paramref name="idDemande"/> : l'evenement attendu JURECLAM, son detail N et le motif
    /// (ReclamationRefusV2.EcrireAsync, la date de reception sur le detail precedent d'une nouvelle reclamation), puis la lettre et, en
    /// recommande, l'imprime JLRAR (:337-447). Rend les precisions et les traces.
    /// </summary>
    internal static async Task<(List<string> Precisions, List<TraceGeste> Traces)> EcrireReclamationAsync(GesteEnCours geste, InstanceMjud i, ReclamationPrevue r,
        int idDemande, string numeroDemande, CancellationToken ct)
    {
        var precisions = new List<string>();
        var traces = new List<TraceGeste>();
        var ecrite = await ReclamationRefusV2.EcrireAsync(geste, idDemande, TypeEvenement, "N", r.Motif, r.Reception, ct);
        precisions.Add($"réclamation (motif {r.Motif.Code}) sur l'événement attendu {TypeEvenement}");
        traces.Add(new("demande", $"la réclamation de la demande {numeroDemande}", ecrite.IdEvenement.ToString(CultureInfo.InvariantCulture),
            ecrite.EvenementCree ? "a cree" : "a modifie", null,
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Evenement"] = TypeEvenement, ["Motif"] = r.Motif.Code, ["Demande"] = numeroDemande }));

        // La lettre (:342-379) : CLE 1, source l'instance, au PART_AVD ; en LRAR, MODE_ENVOI et le lot LOT_LRAR de son parametre (:386-396).
        var nom = await RelancesRsurv.Scalaire(geste, "SELECT DMND_NOM FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@d", idDemande))
            is string n && n.Trim().Length > 0 ? n.Trim() : null;
        var generation = new Dictionary<string, string>
        {
            ["CLE"] = "1", ["HAS_OBSERVATION"] = await DepotsPcV2.ObservationAsync(geste, r.Lettre.Code, ct), ["NUM_DEMANDE"] = numeroDemande,
        };
        string? lotLettre = await LotAsync(geste, await ParametreTexteAsync(geste, r.Lettre.Code, "PRMED_LOT", ct), ct);
        if (r.Recommande)
        {
            generation["MODE_ENVOI"] = "LRAR";
            if (await ParametreTexteAsync(geste, r.Lettre.Code, "PRMED_LOT_LRAR", ct) is { } lotLrar) lotLettre = await LotAsync(geste, lotLrar, ct);
        }
        var colonnes = Destinataire(r.Destinataire);
        colonnes["DMNED_PARAMETRE_GENERATION"] = DepotsPcV2.Generation(generation);
        colonnes["DMNED_LIBELLE_SOURCE"] = nom;
        var libelle = r.Recommande ? "lettre de réclamation - LRAR" : "lettre de réclamation";
        var idLettre = await EditionsV2.DemandeEditionAsync(geste, idDemande, r.Lettre, libelle, "INSTANCE", i.NumeroSource, lotLettre, null, ct, colonnes);
        precisions.Add($"{libelle} à {r.Destinataire.Libelle} dans la liste des éditions");
        traces.Add(new("demande", $"la {libelle}", idLettre.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Edition"] = r.Lettre.Code, ["Destinataire"] = r.Destinataire.Libelle, ["Demande"] = numeroDemande }));

        // L'imprime JLRAR (:398-439) : source l'instance, libelle « LIBELLE_DOCUMENT de la lettre - Imprimé LR La Poste », lot LOT_ILRAR sinon le sien.
        if (r.Recommande && r.Jlrar is { } jlrar)
        {
            var lotJ = await ParametreTexteAsync(geste, r.Lettre.Code, "PRMED_LOT_ILRAR", ct) ?? await ParametreTexteAsync(geste, jlrar.Code, "PRMED_LOT", ct);
            var libelleJ = (await ParametreTexteAsync(geste, r.Lettre.Code, "PRMED_LIBELLE_DOCUMENT", ct) ?? "") + " - Imprimé LR La Poste";
            var colJ = Destinataire(r.Destinataire);
            colJ["DMNED_PARAMETRE_GENERATION"] = DepotsPcV2.Generation(new Dictionary<string, string>
            {
                ["ID_DEMANDE"] = idDemande.ToString(CultureInfo.InvariantCulture), ["NUM_DEMANDE"] = numeroDemande,
                ["HAS_OBSERVATION"] = await DepotsPcV2.ObservationAsync(geste, jlrar.Code, ct),
            });
            colJ["DMNED_LIBELLE_SOURCE"] = nom;
            var idJ = await EditionsV2.DemandeEditionAsync(geste, idDemande, jlrar, libelleJ, "INSTANCE", i.NumeroSource, await LotAsync(geste, lotJ, ct), null, ct, colJ);
            precisions.Add($"imprimé {jlrar.Code} dans la liste des éditions");
            traces.Add(new("demande", $"l'imprimé {jlrar.Code}", idJ.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["Edition"] = jlrar.Code, ["Demande"] = numeroDemande }));
        }
        return (precisions, traces);
    }

    /// <summary>Les colonnes du destinataire d'une edition (l'ENTITE de la liste : code, valeur, nom, adresse, courriel).</summary>
    private static Dictionary<string, object?> Destinataire(EditionsEvenementV2.Destinataire d) => new()
    {
        ["DMNED_TYPE_DESTINATAIRE"] = "ENTITE", ["DMNED_CODE_ENTITE_DESTINATAIRE"] = d.Code, ["DMNED_VALEUR_ID_DESTINATAIRE"] = d.Valeur.Length == 0 ? null : d.Valeur,
        ["DMNED_DESIGNATION_DESTINATAIRE"] = d.Libelle, ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = d.Adresse.Length == 0 ? null : d.Adresse,
        ["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = d.Email.Length == 0 ? null : d.Email, ["DMNED_ENVOI_AU_COFFRE"] = false,
    };

    /// <summary>
    /// LA REPRISE VALIDEE de la demande reclamee : la date de reception sur son dernier detail et ses motifs survenus (ReceptionAsync), la demande
    /// « V » (DepotsRcsV2.ReprendreDemandeAsync), sa date de validation et la ligne du rapport de cette session close a « V ».
    /// </summary>
    internal static async Task<(SauvegardeInstanceV2.DemandeValidee? Demande, string? Refus)> ValiderRepriseAsync(GesteEnCours geste, DemandeReclamee reprise,
        DateTime reception, CancellationToken ct)
    {
        if (reprise.Evenement is { } evenement) await ReclamationRefusV2.ReceptionAsync(geste, evenement, reception, survenus: true, ct);
        var (demande, refus) = await DepotsRcsV2.ReprendreDemandeAsync(geste, reprise.Id, "V", ct);
        if (demande is null) return (null, refus);
        if ((await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct)).Contains("DMND_DATE_VALIDATION"))
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_DATE_VALIDATION = @m WHERE DMND_ID_DMND = @d AND DMND_DATE_VALIDATION IS NULL", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@d", reprise.Id));
        await CreationV2.LigneRapportAsync(geste, reprise.Id, "V", ct);
        return (new SauvegardeInstanceV2.DemandeValidee(demande.Id, demande.Numero, demande.IdAffaire == 0 ? null : demande.IdAffaire), null);
    }

    /// <summary>La demande reclamee reclamee a nouveau : elle reste « N » (DepotsRcsV2.ReprendreDemandeAsync), la ligne du rapport de cette session
    /// close a « N ».</summary>
    internal static async Task<(SauvegardeInstanceV2.DemandeValidee? Demande, string? Refus)> ReclamerARepriseAsync(GesteEnCours geste, DemandeReclamee reprise,
        CancellationToken ct)
    {
        var (demande, refus) = await DepotsRcsV2.ReprendreDemandeAsync(geste, reprise.Id, "N", ct);
        if (demande is null) return (null, refus);
        await CreationV2.LigneRapportAsync(geste, reprise.Id, "N", ct);
        return (new SauvegardeInstanceV2.DemandeValidee(demande.Id, demande.Numero, demande.IdAffaire == 0 ? null : demande.IdAffaire), null);
    }
}
