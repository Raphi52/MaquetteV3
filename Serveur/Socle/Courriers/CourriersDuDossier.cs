using System.Globalization;
using System.Net;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Courriers;

/// <summary>
/// TRA-013 : ECRIRE UN COURRIER LIBRE OU UN COURRIER TYPE A PARTIR D'UN DOSSIER (lot 9 du plan-78e3a1ea, 20/12/2026). Mode d'emploi :
/// docs/reconstruction/transverse-courriers.md.
///
/// SOURCE (ancien RIG) :
///   - une affaire judiciaire : l'etape « Courrier Divers (Dont Réclamation) », OPE_COURRIER_RECLAMATION.cs (Rig_Etape_Instance\ENTITE_JUDICIAIRE
///     (ALL)\Saisie\ETP_COURRIER_RECLAMATION) -- le TYPE DE COURRIER est un modele ACTIF de COURRIER_JUDICIAIRE filtre sur le type d'entite
///     (SetFiltreEntite, :36) ; un modele sans destinataire (COUJU_WITH_DEST faux) va d'office au document interne « DI » (:208-210, :329-330) ;
///     l'edition prend le parametre COUJU_CODE_PRMED et le libelle COUJU_LIBELLE du modele, source l'entite (:280-317), au destinataire choisi ;
///     un modele sans parametre est refuse (:423-426, « n'a pas de Code de Paramètre Edition »). Le COURRIER LIBRE est le modele COU_LIBRE de
///     RIG_DEV (« Courrier libre », parametre COURR_LIBRE, maquette LOT2_COURRIER_LIBRE) : RIG v2 l'affiche avant impression et l'agent en
///     ecrit le corps dans Word ;
///   - un dossier RCS : PROC_COURRIER.cs (« Edition d'un courrier sur un dossier RCS ») et son courrier divers COURRIER_DIV (:20-27), au
///     destinataire saisi (OPE_DESTINATAIRE : designation et bloc adresse, :206-213), le parametre d'edition exige (« Le paramètre d'édition
///     {0} n'existe pas dans ce greffe. », _VerifierParametrageEditions, :150-155).
/// CE QUE FAIT LA V3 : le modele est relu ICI dans la base du greffe (v2.COURRIER_JUDICIAIRE, v2.PARAMETRE_EDITION, v2.MAQUETTE) ; l'edition est
/// posee par EditionsV2.DemandeEditionWordAsync puis PRODUITE en PDF par le moteur commun (MoteurEditions.ProduireUneAsync, lot 1), dans le
/// meme geste : un courrier qui ne se produit pas n'ecrit rien. Les donnees du dossier viennent de l'extracteur de son entite
/// (ExtracteursCourriers.cs, ExtracteurProcedureCollective du lot 1).
/// ECARTS NOMMES (a valider) : la V3 produit un PDF, que l'agent ne complete pas dans Word -- le texte du courrier libre est donc saisi a l'ecran et
/// va dans le flux (etape « Courrier », ULT « Texte », champ « Courrier-Courrier-Texte ») ; la maquette LOT2_COURRIER_LIBRE de RIG_DEV n'a pas ce
/// champ : son corps reste vide tant que le greffe ne l'y ajoute pas.
/// LA DEMANDE ET LE CANAL (lot 24, 21/12/2026 ; decision du chef, regle 6 : comme RIG v2) : l'edition est posee sur la demande COURRIER du
/// courrier, close et rattachee au dossier (DemandeAsync) -- sans elle, le courrier n'etait ni dans l'« Historique des pièces » du dossier
/// (LecturePiecesDossier.RequeteEditions), ni supprimable (« Documents produits », lot 12) ; et le canal (courrier ou courriel et son modele) est
/// choisi avant d'ecrire, comme le tableau d'edition lot 2 de RIG v2 le propose a la validation (CanalAsync) -- sans lui, « Envoyer par courriel »
/// restait grise (ReglesEnvoi.MotifNonEnvoyable : pas de modele). Mode d'emploi : docs/reconstruction/transverse-courriers.md.
/// LES COURRIERS CREES DANS L'APPLICATION (conv-3072, 22/12/2026) : ceux de l'ecran « Modèles de courriers » pour ce genre de dossier (CourriersNeufs,
/// edi.ModeleCourrier) sont proposes avec les autres, au meme destinataire et au meme canal ; leur document sort du moteur des modeles RIG .html
/// (MoteurModelesHtml), range en GED a la fin du geste (ProductionV3).
/// </summary>
internal static class CourriersDuDossier
{
    /// <summary>Le nom d'ecran du journal des gestes : le processus de RIG v2 qui edite un courrier.</summary>
    internal const string Ecran = "PROC_COURRIER";

    /// <summary>La section et les champs du geste, pour les refus champ par champ.</summary>
    internal const string Section = "Courrier", ChampModele = "Type de courrier", ChampDestinataire = "Destinataire",
                          ChampAdresse = "Adresse du destinataire", ChampTexte = "Texte du courrier";

    /// <summary>Le destinataire d'un courrier sans destinataire : le document interne de RIG v2 (« DI »), que le moteur n'imprime pas.</summary>
    internal const string DocumentInterne = "Document interne";

    /// <summary>Les dossiers dont la V3 ecrit les courriers, et les types d'entite de COURRIER_JUDICIAIRE qui valent pour eux.</summary>
    private static readonly IReadOnlyDictionary<string, string[]> Types = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        [RoutesCourriers.EntiteInstance] = ["INSTANCE"],
        [RoutesCourriers.EntiteProcedureCollective] = ["PROCEDURE_COLLECTIVE"],
        [RoutesCourriers.EntiteDossierRcs] = [],
    };

    /// <summary>Le dossier du courrier : son entite, son id, son numero et son nom ; les types de COURRIER_JUDICIAIRE qui valent pour lui.</summary>
    internal sealed record Dossier(string Entite, string Id, string Numero, string Nom, string[] TypesEntite)
    {
        internal string Libelle => Nom.Length == 0 ? Numero : $"{Numero} {Nom}";
    }

    /// <summary>Le refus d'un dossier : l'entite n'est pas reprise (400) ou le dossier n'est pas dans la base (404).</summary>
    internal sealed record RefusDossier(HttpStatusCode Statut, string Motif);

    /// <summary>Le dossier <paramref name="id"/> de l'entite <paramref name="entite"/>, ou pourquoi il n'y en a pas.</summary>
    internal static async Task<(Dossier? Dossier, RefusDossier? Refus)> DossierAsync(SqlConnection cn, SqlTransaction? tx, string? entite, string? id,
                                                                                  CancellationToken ct)
    {
        var code = entite?.Trim().ToUpperInvariant() ?? "";
        if (!Types.TryGetValue(code, out var types))
            return (null, new RefusDossier(HttpStatusCode.BadRequest,
                $"RIG v3 n'écrit pas encore les courriers d'un dossier « {code} » (dossiers repris : {string.Join(", ", Types.Keys)})."));
        if (!int.TryParse(id?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            return (null, new RefusDossier(HttpStatusCode.BadRequest, $"« {id} » n'est pas un identifiant de dossier de la base du greffe."));
        var sql = code switch
        {
            RoutesCourriers.EntiteInstance => "SELECT INSTN_NUM_ROLE, INSTN_NOM_COURANT, CONVERT(bit, CASE WHEN INSTN_ID_PREVE IS NULL THEN 0 ELSE 1 END) " +
                                              "FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @id",
            RoutesCourriers.EntiteProcedureCollective => "SELECT PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, CONVERT(bit, 0) FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @id",
            _ => "SELECT d.NumeroGestion, e.Denomination, CONVERT(bit, 0) FROM rcs.Dossier AS d " +
                 "LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE d.Id = @id",
        };
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", n);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return (null, new RefusDossier(HttpStatusCode.NotFound, $"Le dossier {code} {n} n'est pas dans la base du greffe."));
        string S(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
        // Une instance ouverte dans une prevention porte aussi les modeles INSTANCE_PREVENTION (eTypeEntiteJudiciaire de RIG v2).
        if (code == RoutesCourriers.EntiteInstance && r.GetBoolean(2)) types = [.. types, "INSTANCE_PREVENTION"];
        return (new Dossier(code, n.ToString(CultureInfo.InvariantCulture), S(0), S(1), types), null);
    }

    /// <summary>
    /// Les courriers que l'agent peut ecrire a partir de <paramref name="d"/>, dans l'ordre de la liste de RIG v2 (libelle) : chacun avec ce qui
    /// empeche la V3 de le produire, s'il y a lieu. Une affaire judiciaire : les modeles ACTIFS de son type d'entite ; un dossier RCS : COURRIER_DIV.
    /// Puis ceux que le greffe a crees dans l'application pour ce genre de dossier.
    /// </summary>
    internal static async Task<ModeleCourrierLu[]> ModelesAsync(SqlConnection cn, SqlTransaction? tx, Dossier d, CancellationToken ct)
    {
        var lus = new List<(string Code, string Libelle, string Parametre, bool AvecDestinataire)>();
        if (d.Entite == RoutesCourriers.EntiteDossierRcs)
        {
            await using var cmd = new SqlCommand("SELECT TOP (1) PRMED_LIBELLE FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @c", cn, tx);
            cmd.Parameters.AddWithValue("@c", RoutesCourriers.CodeCourrierDiversRcs);
            var libelle = Convert.ToString(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture)?.Trim();
            lus.Add((RoutesCourriers.CodeCourrierDiversRcs, string.IsNullOrEmpty(libelle) ? "Courrier divers" : libelle,
                     RoutesCourriers.CodeCourrierDiversRcs, true));
        }
        else if (d.TypesEntite.Length > 0)
            lus.AddRange((await ModelesAsync(cn, tx, d.TypesEntite, ct, rangesParLibelle: true))
                         .Select(m => (m.Code, m.Libelle, m.Parametre ?? "", m.AvecDestinataire)));
        var modeles = new List<ModeleCourrierLu>();
        foreach (var (code, libelle, parametre, avecDestinataire) in lus)
            modeles.Add(new ModeleCourrierLu(code, libelle, parametre, avecDestinataire, code == RoutesCourriers.CodeLibre,
                                             await NonProduitAsync(cn, tx, libelle, parametre, d.Entite, ct)));
        // Le courrier le plus ecrit depuis un dossier RCS : 438 depuis 2025, contre aucun COURRIER_DIV (lot 24 du plan-9ec7f16d). Le greffe doit avoir son modele (ModelesLotUn).
        if (d.Entite == RoutesCourriers.EntiteDossierRcs && await ModelesLotUn.ModeleAsync(cn, RoutesCourriers.CodeCourrierVide, ct, tx) is not null)
            modeles.Insert(0, new ModeleCourrierLu(RoutesCourriers.CodeCourrierVide, "Courrier vide", "", false, false, null));
        modeles.AddRange((await CourriersNeufs.ListerAsync(cn, tx, d.Entite, ct)).Select(n => new ModeleCourrierLu(n.Code, n.Libelle, "", true, false, null, Neuf: true)));
        return [.. modeles];
    }

    /// <summary>Un modele de v2.COURRIER_JUDICIAIRE tel que la base l'ecrit (COUJU_*) : <paramref name="Parametre"/> null quand il n'a pas de
    /// parametre d'edition.</summary>
    internal sealed record ModeleJudiciaire(string Code, string Libelle, string? Parametre, bool AvecDestinataire, bool Actif, string TypeEntite);

    /// <summary>
    /// LA LECTURE des modeles de v2.COURRIER_JUDICIAIRE, la seule de la V3 (lot 23 du plan-78e3a1ea) : les courriers d'un dossier ci-dessus,
    /// l'etape courrier de la fiche PROC_MPC (CourrierJudiciairePcV2) et celle de l'instance (EtapesMjudV2) la lisent ici. Les modeles ACTIFS
    /// des types d'entite <paramref name="types"/> ; avec <paramref name="code"/>, ce modele seul, quels que soient son type et son etat (de quoi
    /// dire pourquoi il n'est pas propose). Ranges par code, ou par libelle puis code (la liste des courriers d'un dossier). Table absente : aucun.
    /// </summary>
    internal static async Task<List<ModeleJudiciaire>> ModelesAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyList<string> types, CancellationToken ct,
                                                                    string? code = null, bool rangesParLibelle = false)
    {
        var modeles = new List<ModeleJudiciaire>();
        await using (var existe = new SqlCommand("SELECT OBJECT_ID(N'v2.COURRIER_JUDICIAIRE')", cn, tx))
            if (await existe.ExecuteScalarAsync(ct) is null or DBNull) return modeles;
        if (code is null && types.Count == 0) return modeles;
        var marques = types.Select((_, i) => $"@t{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT COUJU_CODE, COUJU_LIBELLE, COUJU_CODE_PRMED, CONVERT(bit, ISNULL(COUJU_WITH_DEST, 0)), CONVERT(bit, ISNULL(COUJU_ACTIF, 0)), COUJU_TYPE_ENTITE
            FROM v2.COURRIER_JUDICIAIRE
            WHERE {(code is null ? $"COUJU_ACTIF = 1 AND COUJU_TYPE_ENTITE IN ({string.Join(", ", marques)})" : "COUJU_CODE = @c")}
            ORDER BY {(rangesParLibelle ? "COUJU_LIBELLE, COUJU_CODE" : "COUJU_CODE")}
            """, cn, tx);
        for (var i = 0; i < marques.Length; i++) cmd.Parameters.AddWithValue(marques[i], types[i]);
        cmd.Parameters.AddWithValue("@c", (object?)code ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        string S(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
        while (await r.ReadAsync(ct))
            modeles.Add(new ModeleJudiciaire(S(0), S(1), S(2) is { Length: > 0 } parametre ? parametre : null, r.GetBoolean(3), r.GetBoolean(4), S(5)));
        return modeles;
    }

    /// <summary>
    /// Ce qui empeche la V3 de produire le courrier <paramref name="libelle"/> (parametre <paramref name="parametre"/>) d'un dossier
    /// <paramref name="entite"/> ; null s'il se produit. Les motifs de RIG v2 quand il en a un, ceux du moteur commun sinon.
    /// </summary>
    private static async Task<string?> NonProduitAsync(SqlConnection cn, SqlTransaction? tx, string libelle, string parametre, string entite,
                                                       CancellationToken ct)
    {
        if (parametre.Length == 0) return $"Le courrier « {libelle} » n'a pas de Code de Paramètre Edition.";
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) ISNULL(p.PRMED_TYPE_GENERATION, ''), ISNULL(p.PRMED_CODE_MAQUETTE, ''), ISNULL(m.MQTT_NUM_DOCUMENT_DOCX, ''),
                   CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM v2.GED_RIG AS g WHERE g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT_DOCX) THEN 1 ELSE 0 END)
            FROM v2.PARAMETRE_EDITION AS p
            OUTER APPLY (SELECT TOP (1) x.MQTT_NUM_DOCUMENT_DOCX FROM v2.MAQUETTE AS x WHERE x.MQTT_CODE_MAQUETTE = p.PRMED_CODE_MAQUETTE) AS m
            WHERE p.PRMED_CODE = @c
            """, cn, tx);
        cmd.Parameters.AddWithValue("@c", parametre);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return $"Le paramètre d'édition {parametre} n'existe pas dans ce greffe.";
        var type = r.GetString(0).Trim().ToUpperInvariant();
        var maquette = r.GetString(1).Trim();
        if (!MoteurEditions.TypesProduits.Contains(type))
            return type.Length == 0
                ? $"Le paramètre d'édition {parametre} n'a pas de type de génération : RIG v3 ne sait pas quel document produire."
                : $"Le type de génération {type} n'est pas produit par RIG v3 (seules les maquettes Word : {string.Join(", ", MoteurEditions.TypesProduits)}).";
        if (maquette.Length == 0) return $"Aucune maquette n'est associée au paramètre édition {parametre}.";
        if (r.GetString(2).Length == 0 || !r.GetBoolean(3))
            return $"On a pas trouve la maquette ({maquette}) : elle n'a pas de document Word (.docx) dans la GED du greffe.";
        if (ExtracteursEdition.De(entite) is null)
            return $"On a pas de flux de donnees : RIG v3 ne compose pas encore les données de l'entité « {entite} ».";
        return null;
    }

    /// <summary>
    /// ECRIT le courrier <paramref name="modele"/> du dossier <paramref name="d"/> dans la transaction de <paramref name="geste"/> : les controles
    /// de RIG v2 (destinataire et adresse exiges si le modele en a un ; le texte du courrier libre), l'edition du parametre du modele au libelle
    /// du modele, source le dossier, puis son document produit par le moteur commun. Refus : rien d'ecrit.
    /// </summary>
    internal static async Task<IssueGeste> EcrireAsync(GesteEnCours geste, string codeGreffe, Dossier d, ModeleCourrierLu modele, DemandeCourrier demande,
                                                       CancellationToken ct)
    {
        if (modele.Code == RoutesCourriers.CodeCourrierVide) return await EcrireVideAsync(geste, d, demande.Sans ?? [], ct);
        var designation = demande.Destinataire?.Trim() ?? "";
        var lignes = (demande.Adresse ?? "").Replace("\r", "", StringComparison.Ordinal).Split('\n')
                                             .Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        var erreurs = new List<ChampEnErreur>();
        if (modele.AvecDestinataire)
        {
            if (designation.Length == 0) erreurs.Add(IssueGeste.Champ(Section, ChampDestinataire, $"Le courrier « {modele.Libelle} » exige un destinataire."));
            if (lignes.Length == 0) erreurs.Add(IssueGeste.Champ(Section, ChampAdresse, "L'adresse du destinataire est obligatoire."));
        }
        if (modele.Libre && string.IsNullOrWhiteSpace(demande.Texte))
            erreurs.Add(IssueGeste.Champ(Section, ChampTexte, "Le texte du courrier libre est obligatoire."));
        var (canal, refusCanal) = await CanalAsync(geste, modele, demande, ct);
        erreurs.AddRange(refusCanal);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (!modele.AvecDestinataire)
        {
            designation = DocumentInterne;
            lignes = [];
        }
        // Le bloc adresse de RIG v2 : une ligne par ligne d'adresse, separees par « | » (EditionsEvenement.BlocAdresseAsync).
        var bloc = string.Join("|", lignes.Select(l => l.Replace("|", " ", StringComparison.Ordinal)));
        string? flux = null;
        if (modele.Libre)
        {
            var (xml, motif) = await FluxLibreAsync(geste, codeGreffe, d, demande.Texte!, designation, bloc, modele.Libelle, ct);
            if (xml is null) return IssueGeste.Refuser(motif!);
            flux = xml;
        }
        // LA DEMANDE DU COURRIER (lot 24), comme PROC_COURRIER de RIG v2 : creee au code COURRIER (MetierCodeProcessus), rattachee au dossier
        // (_RattacherDemande, PROC_COURRIER.cs:128-147 : DMND_ID_DSRCS, DMND_NUM_INDICATIF, DMND_NOM) et close par le moteur a la validation.
        var (demandeEcrite, traceDemande, refusDemande) = await DemandeAsync(geste, d, modele, ct);
        if (demandeEcrite is null) return IssueGeste.Refuser(refusDemande!);
        var autres = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["DMNED_LIBELLE_DOCUMENT"] = modele.Libelle, ["DMNED_DESIGNATION_DESTINATAIRE"] = designation,
            ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = bloc, ["DMNED_LIBELLE_SOURCE"] = designation,
            ["DMNED_CODE_ENTITE_SOURCE"] = d.Entite, ["DMNED_VALEUR_ID_SOURCE"] = d.Id,
        };
        // LE CANAL choisi avant d'ecrire (le tableau d'edition lot 2 de RIG v2, MetierTableauEdition de PROC_COURRIER) : par courriel, l'edition
        // porte l'envoi, son adresse et son modele (ceux que le batch d'envoi relit, EditionLot2EnvoieMail.cs:104-114), et n'est pas imprimee.
        if (canal is { } courriel)
        {
            autres["DMNED_ENVOI_PAR_MAIL"] = true;
            autres["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = courriel.Adresse;
            autres["DMNED_EMAIL_TYPE"] = courriel.Modele;
            autres["DMNED_IMPRESSION"] = false;
        }
        int id;
        EditionGeste edition;
        TraceGeste? traceProduction = null;
        var pages = "";
        if (modele.Neuf)
        {
            // Fabrique et range apres le geste (ModuleCourriers, ProductionV3.ProduireAsync) : le moteur relit la demande d'edition validee, son numero compris.
            autres["DMNED_CODE_MAQUETTE"] = modele.Code;
            autres["DMNED_CODE_PROCESSUS"] = CourriersNeufs.Processus;
            autres["DMNED_CODE_ENTITE_DESTINATAIRE"] = CourriersNeufs.DestinataireLibre;
            id = await EditionsV2.DemandeEditionAsync(geste, demandeEcrite.Id, EditionsV2.SansParametre(modele.Libelle, MoteurModelesHtml.TypeGeneration), modele.Libelle,
                                                      d.Entite, d.Id, null, null, ct, autres);
            edition = (await EditionsV2.DuGesteAsync(geste, [demandeEcrite.Id], ct)).First(x => x.IdEdition == id);
        }
        else
        {
            (id, var refus) = await EditionsV2.DemandeEditionWordAsync(geste, demandeEcrite.Id, modele.Parametre, ct, autres, flux);
            if (refus is not null) return IssueGeste.Refuser(refus);
            var production = await MoteurEditions.ProduireUneAsync(geste, codeGreffe, id, ct);
            if (production.Edition is null || production.Trace is null)
                return IssueGeste.Refuser(production.Motif ?? $"Le document du courrier « {modele.Libelle} » n'est pas produit.");
            (edition, traceProduction) = (production.Edition, production.Trace);
            pages = $" ({production.Pages} page{(production.Pages > 1 ? "s" : "")})";
        }
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        var objet = $"le courrier « {modele.Libelle} » de {d.Libelle} pour {designation}";
        var creation = new TraceGeste("demande", objet.Length > 120 ? objet[..120] : objet, idTexte, "a cree", null,
            new { Courrier = modele.Code, modele.Parametre, d.Entite, Dossier = d.Id, Destinataire = designation, modele.Libre,
                  Demande = demandeEcrite.Numero, Canal = canal is null ? RoutesCourriers.CanalCourrier : RoutesCourriers.CanalCourriel,
                  Courriel = canal?.Adresse, ModeleCourriel = canal?.Modele });
        var suite = canal is { } c
            ? $" Envoi par courriel à {c.Adresse} (modèle {c.Modele}) : « Envoyer par courriel » dans « Documents produits »."
            : "";
        return new IssueGeste.Fait($"Courrier « {modele.Libelle} » produit pour {designation}{pages} : " +
                                   $"demande {demandeEcrite.Numero} rattachée à {d.Libelle}.{suite}",
                                   traceProduction is null ? [traceDemande!, creation] : [traceDemande!, creation, traceProduction], [idTexte])
        {
            Editions = [edition],
        };
    }

    /// <summary>
    /// LE COURRIER VIDE d'un dossier RCS (processus VB6 COURRIER, lot 24 du plan-9ec7f16d, 24/12/2026) : la demande, son affaire et sa ligne d'edition ECOURRIER_1, a un destinataire sans adresse
    /// (RIG v2 calcule celle du dossier dans le document) ; <paramref name="sans"/> : ce que l'agent a decoche ; le document s'ouvre dans Word (FluxEditionsALaDemande.CourrierVideAsync). Une personne : RIG v2 nomme la demande « MR DUPONT  né ».
    /// </summary>
    private static async Task<IssueGeste> EcrireVideAsync(GesteEnCours geste, Dossier d, string[] sans, CancellationToken ct)
    {
        var retires = RoutesCourriers.ElementsCourrierVide.Select(e => e.Code).Intersect(sans).ToArray();
        var id = int.Parse(d.Id, CultureInfo.InvariantCulture);
        var nom = d.Nom;
        await using (var r = await geste.LireAsync("""
            SELECT p.Civilite, COALESCE(NULLIF(p.NomUsage, ''), p.Patronyme) AS Nom, c.EstSexeFeminin FROM rcs.InscritPhysique AS p LEFT JOIN ref.Civilite AS c ON c.Code = p.Civilite WHERE p.IdDossier = @d
            """, ct, new SqlParameter("@d", id)))
            if (await r.ReadAsync(ct)) nom = $"{FormeLigne.Texte(r, "Civilite").Trim()} {FormeLigne.Texte(r, "Nom").Trim()}  {(r["EstSexeFeminin"] is true ? "née" : "né")}".Trim();
        var destinataire = await EditionsALaDemande.DestinataireAsync(geste, new Dictionary<string, object?> { ["INFDS_FORMAT_NON_STRUCTURE"] = true, ["INFDS_CLIENT"] = true }, ct);
        var (posee, refus) = await EditionsALaDemande.PoserAsync(geste, new EditionsALaDemande.Demande(RoutesCourriers.ProcessusCourrier, nom.Length > 0 ? nom : d.Numero, Affaire: true, ModeArrivee: "PTT")
            { Indicatif = EditionsALaDemande.Couper(d.Numero, 14), Dossier = id }, destinataire, [new(RoutesCourriers.CodeCourrierVide, 1, "sceau-et-signature", retires.Length == 0 ? [] : [(FluxEditionsRcs.ParamSans, string.Join(",", retires))])], ct);
        if (posee is null) return IssueGeste.Refuser(refus!);
        return await EditionsALaDemande.EcritAsync(geste, $"Courrier vide de {d.Libelle} : demande {posee.Numero}. Son texte s'écrit dans Word.", [posee],
            [EditionsALaDemande.Trace($"le courrier vide de {d.Libelle}", posee, new { Dossier = d.Numero })], ct);
    }

    /// <summary>L'envoi par courriel choisi : les adresses nettoyees (« ; ») et le type de modele de v2.EMAIL_MODEL.</summary>
    internal sealed record Courriel(string Adresse, string Modele);

    /// <summary>Le champ du canal et ceux du courriel, pour les refus champ par champ.</summary>
    internal const string ChampCanal = "Canal", ChampCourriel = "Adresse du courriel", ChampModeleCourriel = "Modèle du courriel";

    /// <summary>
    /// LE CANAL du courrier (lot 24), controle avant toute ecriture : <see cref="RoutesCourriers.CanalCourrier"/> (ou rien) = imprime, aucun
    /// courriel (null) ; <see cref="RoutesCourriers.CanalCourriel"/> = les regles du tableau d'edition lot 2 de RIG v2 sur une edition par
    /// courriel, au mot pres (OPE_TAB_LOT3._VerifierLot2, :644-660, celles du panneau Éditions : EcrivainEditionsAttente) -- chaque adresse suit
    /// RegEx.Email, une adresse au moins, un modele de courriel du greffe. Un document interne n'a pas de destinataire : il ne part pas par
    /// courriel (RIG v2 n'en propose pas pour « DI », OPE_COURRIER_RECLAMATION.cs:208-210).
    /// </summary>
    private static async Task<(Courriel? Courriel, List<ChampEnErreur> Erreurs)> CanalAsync(GesteEnCours geste, ModeleCourrierLu modele, DemandeCourrier demande,
                                                                                         CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var canal = demande.Canal?.Trim().ToLowerInvariant() ?? "";
        if (canal.Length == 0 || canal == RoutesCourriers.CanalCourrier) return (null, erreurs);
        if (canal != RoutesCourriers.CanalCourriel)
        {
            erreurs.Add(IssueGeste.Champ(Section, ChampCanal,
                $"Canal « {demande.Canal} » inconnu : {RoutesCourriers.CanalCourrier} ou {RoutesCourriers.CanalCourriel}."));
            return (null, erreurs);
        }
        if (!modele.AvecDestinataire)
        {
            erreurs.Add(IssueGeste.Champ(Section, ChampCanal,
                $"Le courrier « {modele.Libelle} » va au document interne, sans destinataire : il ne part pas par courriel."));
            return (null, erreurs);
        }
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        if (new[] { "DMNED_ENVOI_PAR_MAIL", "DMNED_ADRESSE_MAIL_DESTINATAIRE", "DMNED_EMAIL_TYPE" }.Where(c => !colonnes.Contains(c)).ToArray() is { Length: > 0 } manque)
        {
            erreurs.Add(IssueGeste.Champ(Section, ChampCanal,
                $"La base du greffe ne porte pas l'envoi d'une édition par courriel (v2.DEMANDE_EDITION sans {string.Join(", ", manque)})."));
            return (null, erreurs);
        }
        var adresse = AdresseCourriel.Nettoyer(demande.Courriel);
        var type = demande.ModeleCourriel?.Trim() ?? "";
        if (AdresseCourriel.PremiereFausse(adresse) is { } faux) erreurs.Add(IssueGeste.Champ(Section, ChampCourriel, EcrivainEditionsAttente.CourrielIncorrect(faux)));
        if (adresse.Length == 0) erreurs.Add(IssueGeste.Champ(Section, ChampCourriel, EcrivainEditionsAttente.CourrielVide(adresse)));
        if (type.Length == 0) erreurs.Add(IssueGeste.Champ(Section, ChampModeleCourriel, EcrivainEditionsAttente.SansModeleCourriel(type)));
        else if (!await EcrivainEditionsAttente.ModeleExisteAsync(geste, type, ct))
            erreurs.Add(IssueGeste.Champ(Section, ChampModeleCourriel, EcrivainEditionsAttente.ModeleCourrielInconnu(type)));
        return (erreurs.Count == 0 ? new Courriel(adresse, type) : null, erreurs);
    }

    /// <summary>
    /// ECRIT LA DEMANDE COURRIER du courrier (lot 24) : close (DemandeClotureeV2 : numero DMD, arrivee AUT, categorie, ligne du rapport), au nom du
    /// dossier, rattachee comme RIG v2 rattache la demande d'un courrier. Un dossier RCS : DMND_ID_DSRCS et son numero de gestion
    /// (PROC_COURRIER._RattacherDemande, :134-139 ; le VB6 le faisait sur 66 069 des 66 107 demandes COURRIER de recette, contexte.md). Une
    /// instance ou une procedure collective : l'affaire de l'entite (DMND_ID_AFFRE, la ou la V3 retrouve les demandes judiciaires :
    /// LectureAffaires), son numero (role, numero de PC) en indicatif et son DOSSIER_DEMANDE (2J l'instance, avec 2P sa procedure collective ou 2R sa prevention,
    /// SauvegardeInstanceV2 ; 2P la procedure collective) : c'est par lui que la page de l'affaire retrouve ses courriers (LectureDossierJudiciaire) -- ecart nomme : RIG v2 n'ecrit ce courrier que dans la demande du
    /// processus judiciaire ouvert (MJUD, CJUD...), la barre de la V3 n'en a pas. Rend la demande, sa trace « a cree », ou le refus.
    /// </summary>
    private static async Task<(DemandeClotureeV2.Ecrite? Demande, TraceGeste? Trace, string? Refus)> DemandeAsync(GesteEnCours geste, Dossier d,
        ModeleCourrierLu modele, CancellationToken ct)
    {
        int? affaire = null;
        var dossiers = new List<(string Sequenceur, string Valeur)>();
        if (d.Entite == RoutesCourriers.EntiteInstance)
        {
            dossiers.Add((VerrouDemandeV2.SequenceurInstance, d.Id));
            await using var r = await geste.LireAsync("SELECT INSTN_ID_AFFRE, INSTN_ID_PRCLL, INSTN_ID_PREVE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @id", ct,
                                                      new SqlParameter("@id", int.Parse(d.Id, CultureInfo.InvariantCulture)));
            if (await r.ReadAsync(ct))
            {
                affaire = Entier(r, 0);
                if (Entier(r, 1) is { } pc) dossiers.Add((LecteurProceduresCollectives.SequenceurPc, pc.ToString(CultureInfo.InvariantCulture)));
                else if (Entier(r, 2) is { } prevention) dossiers.Add((LecteurProceduresCollectives.SequenceurPrevention, prevention.ToString(CultureInfo.InvariantCulture)));
            }
        }
        else if (d.Entite == RoutesCourriers.EntiteProcedureCollective)
        {
            dossiers.Add((LecteurProceduresCollectives.SequenceurPc, d.Id));
            await using var r = await geste.LireAsync("SELECT PRCLL_ID_AFFRE FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @id", ct,
                                                      new SqlParameter("@id", int.Parse(d.Id, CultureInfo.InvariantCulture)));
            if (await r.ReadAsync(ct)) affaire = Entier(r, 0);
        }
        var nom = d.Nom.Length > 0 ? d.Nom : d.Numero;
        var (ecrite, refus) = await DemandeClotureeV2.EcrireAsync(geste, RoutesCourriers.ProcessusCourrier, nom, affaire, ct);
        if (ecrite is null) return (null, null, refus);
        var rattachement = new List<string>();
        var parametres = new List<SqlParameter> { new("@d", ecrite.Id) };
        if (d.Entite == RoutesCourriers.EntiteDossierRcs && await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_ID_DSRCS", ct))
        {
            rattachement.Add("DMND_ID_DSRCS = @dossier");
            parametres.Add(new SqlParameter("@dossier", int.Parse(d.Id, CultureInfo.InvariantCulture)));
        }
        if (d.Numero.Length > 0 && await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_NUM_INDICATIF", ct))
        {
            rattachement.Add("DMND_NUM_INDICATIF = @indicatif");
            parametres.Add(new SqlParameter("@indicatif", d.Numero.Length > 14 ? d.Numero[..14] : d.Numero));
        }
        if (rattachement.Count > 0)
            await geste.EcrireAsync($"UPDATE v2.DEMANDE SET {string.Join(", ", rattachement)} WHERE DMND_ID_DMND = @d", ct, [.. parametres]);
        await EditionsV2.LierAsync(geste, ecrite.Id, null, dossiers, ct);
        var objet = $"la demande {ecrite.Numero} du courrier « {modele.Libelle} » de {d.Libelle}";
        return (ecrite, new TraceGeste("demande", objet.Length > 120 ? objet[..120] : objet, ecrite.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                                       new { ecrite.Numero, Processus = RoutesCourriers.ProcessusCourrier, d.Entite, Dossier = d.Id, Affaire = affaire,
                                             Indicatif = d.Numero, Etat = "V" }), null);

        static int? Entier(SqlDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Le flux du COURRIER LIBRE : les donnees du dossier (l'extracteur de son entite, comme le moteur les compose), l'etape « Courrier » qui porte
    /// le texte saisi (« Courrier-Courrier-Texte ») et l'objet, puis l'etape commune « Info general sur la demande ». Le texte est encode pour
    /// le decodage de la fusion (HttpUtility.UrlDecode, FusionMaquette) et ses sauts de ligne ecrits « ;cr;;lf; » comme RIG v2.
    /// </summary>
    private static async Task<(string? Xml, string? Motif)> FluxLibreAsync(GesteEnCours geste, string codeGreffe, Dossier d, string texte, string designation,
                                                                           string bloc, string libelle, CancellationToken ct)
    {
        var (etapes, motif) = await ExtracteursEdition.De(d.Entite)!.ExtraireAsync(geste.Base, geste.Transaction, d.Id, ct);
        if (etapes is null) return (null, motif);
        var parametres = await DonneesEdition.ParametresEditionAsync(geste.Base, geste.Transaction, ct);
        var greffe = await DonneesEdition.GreffeAsync(geste.Base, geste.Transaction, codeGreffe, geste.Maintenant, designation, bloc, null, ct);
        var corps = texte.Trim().Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", ";cr;;lf;", StringComparison.Ordinal);
        var document = DonneesEdition.Document(d.Entite);
        document.Add(etapes);
        document.Add(DonneesEdition.Etape("Courrier", DonneesEdition.Operation("Courrier", ("Texte", WebUtility.UrlEncode(corps)), ("Objet", libelle))));
        document.Add(ExtracteursEdition.InfoGeneral(parametres, greffe, codeGreffe, null, geste.Agent.NomAffiche, geste.Maintenant));
        return (DonneesEdition.Texte(document), null);
    }
}
