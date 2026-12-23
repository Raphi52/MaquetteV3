using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransMain.LectureDemandes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// CE QU'UNE RÉQUISITION COMMANDE EN DEHORS DES DOCUMENTS DU DOSSIER : ses actes déposés, les décisions d'une affaire, un navire. Lot 22 du plan-9ec7f16d,
/// 23/12/2026. Les listes se lisent (LectureV2) ; ce que l'agent a choisi se relit ici au « Terminer », dans la transaction du geste.
///
/// SOURCE : D:\RigApplication\Source\RCS\Exe\RIG_RECH_LET —
///   - frmCmdDAS.cs, « Commande d'actes et de bilans » : les dépôts non remplacés du dossier ou du non-inscrit, du plus récent au plus ancien, actes
///     (catégories A, D, E, F, N) et bilans (B, P, G, K, J) (ChargerTreeView :287-505) ; un acte se commande numérisé, ou commandable d'un dépôt pas encore
///     numérisé, jamais confidentiel pour le RNE ; le bilan confidentiel, simplifié et les bénéficiaires d'un dépôt confidentiel sont refusés
///     (AjouterLigneCommande :529-556) ; son code « NUM_ » ou « COUR_ » + STATUT, DIVERS, ORDONNANCE, CONFI ou BC/BM/BS donne son article et son libellé
///     (CODE_DOCUMENT), l'article d'un acte personnel ou d'un EIRL suit le type du dossier (:617-668) ; le commentaire de la facture (:671-690) ;
///   - frmNonDCA.cs : pas de certificat de non-dépôt à la clôture d'un exercice déposé (dtDateCloture_Validating) ;
///   - frmLDEC.cs : les décisions de l'affaire, sélectionnables quand leur état de diffusion est 3 ; frmRechLET.cs:4909-4955 : le navire choisi.
///   - les formalités (ChargerFormalites :89-283) : la liasse numérisée d'un passage au CFE, article 332, hors bordereau.
/// NON REPRIS, nommé : le document Word d'une modification d'office (type « WORD »), aucune des 313 copies commandées depuis 2025.
/// </summary>
public static class PiecesRequi
{
    private const string Bilans = "'B', 'P', 'G', 'K', 'J'";

    private static string Actes(bool nonInscrit) => $"""
        SELECT ad.Id, p.NumeroDepot, p.DateDepot, UPPER(p.CategorieDepot) AS Categorie, x.DateCloture, ad.TypeActe, ad.DateActe, ad.EstCommandable, ad.NombrePages,
               COALESCE(NULLIF(LTRIM(RTRIM(ad.Description)), ''), t.Libelle, ad.TypeActe) AS Libelle, CASE WHEN ad.GuidDocument IS NULL THEN 0 ELSE 1 END AS Numerise,
               MAX(CASE WHEN ad.GuidDocument IS NULL THEN 0 ELSE 1 END) OVER (PARTITION BY p.Id) AS DepotNumerise,
               p.EstConfidentiel, p.EstPresentationSimplifiee, p.EstResultatConfidentiel, ISNULL(rne.R_ABREGEPIEC_CONFIDENTIEL_RNE, 0) AS Rne, d.TypeRcs, ISNULL(d.EstEirl, 0) AS EstEirl
        FROM rcs.Action AS a
        JOIN rcs.Depot AS p ON p.Id = a.IdDepot
        JOIN rcs.ActeDepose AS ad ON ad.IdDepot = p.Id
        LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier
        LEFT JOIN rcs.Exercice AS x ON x.Id = p.IdExercice
        LEFT JOIN rcs.TypeActe AS t ON t.Code = ad.TypeActe
        LEFT JOIN v2.ABREGE_PIECE AS rne ON rne.R_ABREGEPIEC_VALEUR = ad.TypeActe
        WHERE a.{(nonInscrit ? "IdNonInscrit" : "IdDossier")} = @id AND p.NumeroDepotRemplace IS NULL AND UPPER(p.CategorieDepot) IN ('A', 'D', 'E', 'F', 'N', {Bilans})
        """;

    private const string Ordre = $" ORDER BY CASE WHEN UPPER(p.CategorieDepot) IN ({Bilans}) THEN 1 ELSE 0 END, p.DateDepot DESC, p.NumeroDepot DESC, ad.Ordre, ad.Id";

    private static bool Vrai(SqlDataReader r, string colonne) => r[colonne] is not DBNull && Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture) == 1;
    private static bool EstBilan(string categorie) => categorie is "B" or "P" or "G" or "K" or "J";
    private static DateTime? DateDe(string s) => DateTime.TryParseExact(s, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    private static string Jour(DateTime? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";

    /// <summary>Pourquoi l'acte lu ne se commande pas ; null : il se commande.</summary>
    private static string? RefusDe(SqlDataReader r)
    {
        var type = Chaine(r, "TypeActe").Trim().ToUpperInvariant();
        if (Vrai(r, "EstConfidentiel") && type == "BILA") return "Bilan confidentiel : il n'est diffusé qu'aux autorités et à la Banque de France.";
        if (Vrai(r, "EstPresentationSimplifiee") && type is "SIMPL" or "BILAS") return "Bilan à présentation simplifiée : il ne se commande pas.";
        if (Vrai(r, "EstConfidentiel") && type == "BEN") return "Document confidentiel : il n'est diffusé qu'aux autorités et à la Banque de France.";
        if (Vrai(r, "Rne")) return "Pièce confidentielle : elle ne se commande pas.";
        return Vrai(r, "Numerise") || (Vrai(r, "EstCommandable") && !Vrai(r, "DepotNumerise")) ? null : "Pas de document à copier.";
    }

    public static async Task<PiecesRequiLues> LireAsync(SqlConnection cn, PiecesRequiDemandees d, CancellationToken ct)
    {
        var pieces = new List<PieceRequiLue>();
        await using var r = await LectureV2.LireAsync(cn, Actes(d.NonInscrit) + Ordre, ct, new SqlParameter("@id", d.Id));
        while (await r.ReadAsync(ct))
        {
            var (cloture, pages) = (Jour(FormeLigne.DateDe(r, "DateCloture")), CriteresConsultation.EntierDe(r, "NombrePages"));
            pieces.Add(new(r.GetInt32(0), $"N° {Chaine(r, "NumeroDepot")} déposé le {Jour(FormeLigne.DateDe(r, "DateDepot"))}" + (cloture.Length > 0 ? $" - Clôture : {cloture}" : ""),
                Chaine(r, "Libelle") + (pages > 0 ? $" - {pages} page(s)" : "") + (Vrai(r, "EstResultatConfidentiel") && Chaine(r, "TypeActe") == "RESUL" ? " - compte de résultat confidentiel : demander l'attestation et la pièce d'identité" : ""),
                EstBilan(Chaine(r, "Categorie")), cloture.Length > 0 ? cloture : null, RefusDe(r)));
        }
        await r.DisposeAsync();
        if (d.NonInscrit) return new([.. pieces]);
        await using var f = await LectureV2.LireAsync(cn, Formalites + " ORDER BY i.DateFormalite DESC, i.Id", ct, new SqlParameter("@id", d.Id));
        while (await f.ReadAsync(ct))
            pieces.Add(new(f.GetInt32(0), $"Formalité n° {Chaine(f, "NumeroChrono")} du {Jour(FormeLigne.DateDe(f, "DateFormalite"))}" + (Chaine(f, "Liaison") is { Length: > 0 } l ? $" - n° liaison {l}" : ""),
                Chaine(f, "Libelle"), false, null, f["Guid"] is Guid ? null : "Pas de document à copier.", "FORM"));
        return new([.. pieces]);
    }

    /// <summary>Les formalités d'un dossier passées par un CFE, et la liasse numérisée de chacune.</summary>
    private const string Formalites = """
        SELECT c.PSSGC_ID_PSSCF AS Id, i.NumeroChrono, i.DateFormalite, COALESCE(NULLIF(c.PSSGC_NUM_LIAISON, ''), c.PSSGC_NUM_LIAISON_OLD) AS Liaison, c.PSSGC_VIDI_GUID_LIASSE AS Guid,
               COALESCE(NULLIF(LTRIM(RTRIM(t.R_TYPELIASSE_LIBELLE_ECRAN)), ''), 'Formalité') AS Libelle
        FROM rcs.Action AS a JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre JOIN v2.PASSAGE_CFE AS c ON c.PSSGC_ID_PSSCF = a.IdPassageCfe
        LEFT JOIN v2.TYPE_LIASSE_CFE AS t ON t.R_TYPELIASSE_VALEUR = c.PSSGC_TYPE_LIASSE_CFE WHERE a.IdDossier = @id
        """;

    public static async Task<DecisionsRequiLues> LireDecisionsAsync(SqlConnection cn, DecisionsRequiDemandees d, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(cn, """
            SELECT i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, j.DCJDC_ID_DCJDC, j.DCJDC_NUM_REPERTOIRE, j.DCJDC_DATE, j.DCJDC_TYPE_DECISION, t.R_TYPEDECISI_LIBELLE_ECRAN, j.DCJDC_ETAT_DIFFUSION
            FROM v2.INSTANCE AS i LEFT JOIN v2.DECISION_JUDICIAIRE AS j ON j.DCJDC_ID_INSTN = i.INSTN_ID_INSTN LEFT JOIN v2.TYPE_DECISION AS t ON t.R_TYPEDECISI_VALEUR = j.DCJDC_TYPE_DECISION
            WHERE i.INSTN_NUM_ROLE = @role ORDER BY j.DCJDC_DATE DESC, j.DCJDC_ID_DCJDC DESC
            """, ct, new SqlParameter("@role", System.Data.SqlDbType.VarChar, 20) { Value = Role(d.NumeroRole) });
        var (role, nom) = ("", "");
        var decisions = new List<DecisionRequiLue>();
        while (await r.ReadAsync(ct))
        {
            (role, nom) = (Chaine(r, "INSTN_NUM_ROLE"), Chaine(r, "INSTN_NOM_COURANT"));
            if (CriteresConsultation.EntierDe(r, "DCJDC_ID_DCJDC") is { } id)
                decisions.Add(new(id, Chaine(r, "DCJDC_NUM_REPERTOIRE"), Jour(FormeLigne.DateDe(r, "DCJDC_DATE")), string.Join(" - ", new[] { Chaine(r, "DCJDC_TYPE_DECISION"), Chaine(r, "R_TYPEDECISI_LIBELLE_ECRAN") }.Where(x => x.Length > 0)),
                    Chaine(r, "DCJDC_ETAT_DIFFUSION").Trim() == "3" ? null : "Son état de diffusion doit être à 3 pour la commander."));
        }
        return new(role, nom, [.. decisions]);
    }

    /// <summary>frmLDEC.cs, m_AutoCreeNumRole : « 24f12 » devient « 2024F00012 » ; un numéro complet reste tel quel.</summary>
    internal static string Role(string saisie)
    {
        var s = saisie.Replace(" ", "").ToUpperInvariant();
        var lettres = System.Text.RegularExpressions.Regex.Match(s, "^([0-9]{0,4})([A-Z]{1,2})([0-9]{1,5})$");
        if (s.Length >= 10 || !lettres.Success) return s;
        var annee = lettres.Groups[1].Value;
        annee = annee.Length switch { 0 => DateTime.Now.Year.ToString(CultureInfo.InvariantCulture), 1 => "202" + annee, 2 => "20" + annee, 3 => "2" + annee, _ => annee };
        return annee + lettres.Groups[2].Value + lettres.Groups[3].Value.PadLeft(5, '0');
    }

    public static async Task<NaviresRequiLus> LireNaviresAsync(SqlConnection cn, NaviresRequiDemandes d, CancellationToken ct)
    {
        var navires = new List<NavireRequiLu>();
        if (d.Texte.Trim().Length == 0) return new([]);
        await using var r = await LectureV2.LireAsync(cn, """
            SELECT TOP (50) NumeroEnregistrement, Nom FROM rec.Bateau
            WHERE EstDerniere = 1 AND NumeroEnregistrement <> '' AND (NumeroEnregistrement = @t OR Nom COLLATE SQL_Latin1_General_CP1_CI_AI LIKE '%' + @t + '%') ORDER BY Nom, NumeroEnregistrement
            """, ct, new SqlParameter("@t", System.Data.SqlDbType.VarChar, 70) { Value = d.Texte.Trim() });
        while (await r.ReadAsync(ct)) navires.Add(new(Chaine(r, "NumeroEnregistrement"), Chaine(r, "Nom")));
        return new([.. navires]);
    }

    // ------------------------------------------------------------------------- au « Terminer »

    /// <summary>Une pièce relue et chiffrée : son CMMDE_TYPE, le code qu'elle porte au bordereau, son article et le commentaire de la facture.</summary>
    internal sealed record Piece(string Type, int Quantite, int Acte, bool Numerisee, string TypeCommande, string CodeDocument, string Article, string Commentaire, string Cloture, string Courrier, Guid? Liasse = null);

    /// <summary>Les pièces commandées sur la cible, ou le premier refus.</summary>
    internal static async Task<(IReadOnlyList<Piece> Pieces, string? Refus)> ResoudreAsync(GesteEnCours geste, EcritureDocumentsRequi.Cible cible, IReadOnlyList<PieceCommandee> commandees, CancellationToken ct)
    {
        var pieces = new List<Piece>();
        var jour = Jour(geste.Maintenant);
        foreach (var c in commandees)
        {
            if (c.Quantite <= 0) return ([], "la quantité d'une pièce est nulle");
            var courrier = c.Courrier.Length > 0 ? c.Courrier : jour;
            if (c.Type is "NONDCA" or "CONFI")
            {
                var clotures = c.Cloture.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(DateDe).ToArray();
                if (cible.Dossier is null) return ([], "un non-inscrit ne dépose pas de comptes");
                if (clotures.Length == 0 || clotures.Any(d => d is null) || DateDe(courrier) is null) return ([], "la date de clôture ou de courrier du certificat est illisible");
                if (c.Type == "NONDCA")
                {
                    foreach (var cloture in clotures)
                    {
                        await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM rcs.Exercice WHERE IdDossier = @d AND EstDepose = 1 AND DateCloture = @c", ct,
                            new SqlParameter("@d", cible.Dossier), new SqlParameter("@c", System.Data.SqlDbType.Date) { Value = cloture });
                        if (await r.ReadAsync(ct)) return ([], $"des comptes ont été déposés à la clôture du {Jour(cloture)} : pas de certificat de non-dépôt à cette date");
                    }
                    pieces.Add(new("NONDCA", c.Quantite, 0, false, "DCAN", "", "101", "", string.Join(";", clotures.Select(Jour)), courrier));
                }
                else pieces.Add(new("CONFI", c.Quantite, 0, false, "DAS", "", "212BIS", $"Certificat confidentialité pour le DCA clôt le {c.Cloture}", string.Join(";", clotures.Select(Jour)), courrier));
                continue;
            }
            if (c.Type == "FORM")
            {
                if (cible.Dossier is null) return ([], "un non-inscrit n'a pas de formalité");
                await using var r = await geste.LireAsync(Formalites + " AND c.PSSGC_ID_PSSCF = @p", ct, new SqlParameter("@id", cible.Dossier), new SqlParameter("@p", c.Acte));
                if (!await r.ReadAsync(ct) || r["Guid"] is not Guid liasse) return ([], $"la formalité {c.Acte} n'a pas de liasse numérisée dans ce dossier");
                pieces.Add(new("FORM", c.Quantite, c.Acte, true, "DAS", "", "332", FormeLigne.Texte(r, "Libelle"), "", "", liasse));
                continue;
            }
            if (c.Type != "ACTE" || c.Format is not ("BC" or "BM" or "BS")) return ([], $"la pièce « {c.Type} {c.Format} » n'est pas reconnue");
            string prefixe, sorte, commentaire, article, categorie, type, typeRcs;
            bool numerise, eirl;
            await using (var r = await geste.LireAsync($"SELECT * FROM ({Actes(cible.Dossier is null)}) AS x WHERE x.Id = @acte", ct,
                                                       new SqlParameter("@id", cible.Dossier ?? cible.NonInscrit), new SqlParameter("@acte", c.Acte)))
            {
                if (!await r.ReadAsync(ct)) return ([], $"l'acte {c.Acte} n'est pas un dépôt en vigueur de cette commande");
                if (RefusDe(r) is { } refus) return ([], $"{Chaine(r, "Libelle")} : {char.ToLowerInvariant(refus[0])}{refus[1..]}".TrimEnd('.'));
                (categorie, type, typeRcs, numerise, eirl) = (Chaine(r, "Categorie"), Chaine(r, "TypeActe").Trim().ToUpperInvariant(), Chaine(r, "TypeRcs").Trim(), Vrai(r, "Numerise"), Vrai(r, "EstEirl"));
                prefixe = numerise ? "NUM_" : "COUR_";
                sorte = categorie switch
                {
                    "A" => Chaine(r, "Libelle").Contains("STATUT", StringComparison.OrdinalIgnoreCase) ? "STATUT" : "DIVERS",
                    "B" or "G" or "K" or "J" => type == "CONFI" ? "CONFI" : c.Format,
                    "P" => "ORDONNANCE",
                    _ => "DIVERS",
                };
                var cloture = Jour(FormeLigne.DateDe(r, "DateCloture"));
                commentaire = $" déposé le {Jour(FormeLigne.DateDe(r, "DateActe") ?? FormeLigne.DateDe(r, "DateDepot"))} n° {Chaine(r, "NumeroDepot")}" + (cloture.Length > 0 ? $" clôt le {cloture}" : "");
            }
            await using (var r = await geste.LireAsync("SELECT R_CODEDOCUME_LIBELLE_ECRAN, R_CODEDOCUME_CODE_TARIF FROM v2.CODE_DOCUMENT WHERE R_CODEDOCUME_VALEUR = @c", ct, new SqlParameter("@c", prefixe + sorte)))
            {
                if (!await r.ReadAsync(ct)) return ([], $"le document {prefixe}{sorte} n'est pas tarifé dans ce greffe");
                (article, commentaire) = (FormeLigne.Texte(r, "R_CODEDOCUME_CODE_TARIF").Trim(), FormeLigne.Texte(r, "R_CODEDOCUME_LIBELLE_ECRAN").Trim() + commentaire);
            }
            // Un document unilatéral d'un commerçant ou d'un agent, les comptes d'un EIRL : l'article de leur registre (:617-668).
            var personnel = type.Contains("DAP", StringComparison.Ordinal);
            if (personnel || (eirl && categorie is "G" or "K" or "J"))
                article = typeRcs switch { "A1" => "237", "A2" when personnel => "237", "I1" => "255", "I2" when personnel => "255", "AC" => "245", _ => article };
            pieces.Add(new("ACTE", c.Quantite, c.Acte, numerise, categorie == "B" ? "DCA" : "DAS", prefixe + sorte, article, commentaire, "", ""));
        }
        return (pieces, null);
    }

    /// <summary>L'affaire d'une décision commandée ; le refus quand elle n'est pas diffusable.</summary>
    internal sealed record Decision(int Id, int Instance, int? Affaire, string Role, string Repertoire, string Nom, string? Nature, string? Coffre);

    internal static async Task<(Decision? Decision, string? Refus)> LireDecisionAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT i.INSTN_ID_INSTN, i.INSTN_ID_AFFRE, i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, j.DCJDC_NUM_REPERTOIRE, j.DCJDC_ETAT_DIFFUSION,
                   t.R_TYPEDECISI_TRIBUNAL_DIGITAL_NATURE_DOC AS Nature, t.R_TYPEDECISI_TYPE_DECISION_COFFRE AS Coffre
            FROM v2.DECISION_JUDICIAIRE AS j JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = j.DCJDC_ID_INSTN LEFT JOIN v2.TYPE_DECISION AS t ON t.R_TYPEDECISI_VALEUR = j.DCJDC_TYPE_DECISION
            WHERE j.DCJDC_ID_DCJDC = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return (null, $"la décision {id} n'est pas dans la base du greffe");
        string? V(string colonne) => FormeLigne.Texte(r, colonne).Trim() is { Length: > 0 } v ? v : null;
        if (V("DCJDC_ETAT_DIFFUSION") != "3") return (null, $"la décision {V("DCJDC_NUM_REPERTOIRE")} n'est pas diffusable (son état de diffusion doit être à 3)");
        return (new(id, r.GetInt32(0), CriteresConsultation.EntierDe(r, "INSTN_ID_AFFRE"), V("INSTN_NUM_ROLE") ?? "", V("DCJDC_NUM_REPERTOIRE") ?? "", V("INSTN_NOM_COURANT") ?? "", V("Nature"), V("Coffre")), null);
    }

    /// <summary>Le navire d'un numéro d'enregistrement (Bateau.GetLastBateauByNumEnr).</summary>
    internal static async Task<(int Id, string Nom)?> LireNavireAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Id, Nom FROM rec.Bateau WHERE NumeroEnregistrement = @n AND EstDerniere = 1 ORDER BY Id DESC", ct, new SqlParameter("@n", numero));
        return await r.ReadAsync(ct) ? (r.GetInt32(0), FormeLigne.Texte(r, "Nom").Trim()) : null;
    }
}
