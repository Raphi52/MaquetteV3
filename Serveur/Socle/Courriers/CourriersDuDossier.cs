using System.Globalization;
using System.Net;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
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
/// champ : son corps reste vide tant que le greffe ne l'y ajoute pas. L'edition est posee sans la demande du processus (COURRIER, COURRIER_D),
/// comme les etats et registres judiciaires (EditionsEtatsV2) : sa trace est le journal des gestes.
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
            _ => "SELECT d.NumeroGestion, e.Denomination, CONVERT(bit, 0) FROM rec.DossierRcs AS d " +
                 "LEFT JOIN rec.Entreprise AS e ON e.Id = d.IdEntreprise WHERE d.Id = @id",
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
        var autres = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["DMNED_LIBELLE_DOCUMENT"] = modele.Libelle, ["DMNED_DESIGNATION_DESTINATAIRE"] = designation,
            ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = bloc, ["DMNED_LIBELLE_SOURCE"] = designation,
            ["DMNED_CODE_ENTITE_SOURCE"] = d.Entite, ["DMNED_VALEUR_ID_SOURCE"] = d.Id,
        };
        var (id, refus) = await EditionsV2.DemandeEditionWordAsync(geste, null, modele.Parametre, ct, autres, flux);
        if (refus is not null) return IssueGeste.Refuser(refus);
        var production = await MoteurEditions.ProduireUneAsync(geste, codeGreffe, id, ct);
        if (production.Edition is null || production.Trace is null)
            return IssueGeste.Refuser(production.Motif ?? $"Le document du courrier « {modele.Libelle} » n'est pas produit.");
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        var objet = $"le courrier « {modele.Libelle} » de {d.Libelle} pour {designation}";
        var creation = new TraceGeste("demande", objet.Length > 120 ? objet[..120] : objet, idTexte, "a cree", null,
            new { Courrier = modele.Code, modele.Parametre, d.Entite, Dossier = d.Id, Destinataire = designation, modele.Libre });
        return new IssueGeste.Fait($"Courrier « {modele.Libelle} » produit pour {designation} ({production.Pages} page{(production.Pages > 1 ? "s" : "")}).",
                                   [creation, production.Trace], [idTexte])
        {
            Editions = [production.Edition],
        };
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
