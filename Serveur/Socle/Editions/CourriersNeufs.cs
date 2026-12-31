using RigV3.Serveur.Socle.EcransGeneres;
using System.Data;
using System.Globalization;
using System.Text;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES COURRIERS CREES DANS L'APPLICATION (ecran « Modèles de courriers », conv-3072, 22/12/2026) : le greffe ecrit un courrier neuf, depuis une page
/// blanche ou depuis la copie d'un modele, sans RIG v2 ni Word. Il ne vit que dans la V3 (edi.ModeleCourrier, EDI-076), a les memes versions, passages
/// communs et champs que les autres (<see cref="ModelesCourriers"/>), et le meme moteur le fabrique (<see cref="MoteurModelesHtml"/>).
///
/// SES DONNEES viennent du DOSSIER d'ou il est ecrit, pas d'une formalite : <see cref="Entites"/> dit de quel genre de dossier il part, et
/// <see cref="FluxAsync"/> en extrait les memes etapes, operations et champs que les modeles repris de RIG v2 -- un champ d'un modele copie se remplit donc
/// tout seul, sauf ceux d'un evenement precis (la piece deposee, la relance), que le courrier neuf laisse vides et que l'essai de l'ecran signale.
///
/// UTILISABLE TOUT DE SUITE : sitot cree, il est parmi les courriers proposes sur chaque dossier de son genre (<see cref="Courriers.CourriersDuDossier"/>), et
/// l'ecran des modeles le remplit avec n'importe quel dossier du greffe (<see cref="ProposerAsync"/>).
/// </summary>
internal static class CourriersNeufs
{
    /// <summary>DMNED_CODE_PROCESSUS des editions de ces courriers : la V3 seule les fabrique, aucun processus de RIG v2 n'a ce code.</summary>
    public const string Processus = "COURRIER_V3";

    /// <summary>Le code du destinataire saisi librement (DMNED_CODE_ENTITE_DESTINATAIRE) : aucune fiche ne dit sa civilite.</summary>
    public const string DestinataireLibre = "LIBRE";

    /// <summary>Les genres de dossiers d'ou part un courrier : ceux dont la V3 ecrit deja les courriers.</summary>
    public static readonly string[] Entites = [RoutesCourriers.EntiteInstance, RoutesCourriers.EntiteProcedureCollective, RoutesCourriers.EntiteDossierRcs];

    /// <summary>Un courrier cree dans l'application. <paramref name="CodeOrigine"/> : le modele repris de RIG v2 dont il garde l'en-tete et les images ; null pour
    /// une page blanche.</summary>
    internal sealed record Neuf(string Code, string Libelle, string Entite, string? CodeOrigine, string Corps, string Auteur, DateTime CreeLe, bool Retire);

    private const string Colonnes = """
        SELECT n.Code, n.Libelle, n.EntiteSource, n.CodeOrigine, n.Corps, LTRIM(RTRIM(ISNULL(c.Prenom, N'') + N' ' + ISNULL(c.Nom, N''))), n.CreeLe,
               CONVERT(bit, CASE WHEN n.RetireLe IS NULL THEN 0 ELSE 1 END)
        FROM edi.ModeleCourrier AS n JOIN soc.Compte AS c ON c.Id = n.IdCompte
        """;

    // --- La lecture -------------------------------------------------------------------------------------------------

    public static async Task<Neuf?> LireAsync(SqlConnection cn, string code, CancellationToken ct)
        => (await LireAsync(cn, null, " WHERE n.Code = @p", code.Trim(), ct)).FirstOrDefault();

    /// <summary>Les courriers crees dans l'application, par libelle ; <paramref name="entite"/> : ceux de ce genre de dossier qui servent encore.</summary>
    public static Task<List<Neuf>> ListerAsync(SqlConnection cn, SqlTransaction? tx, string? entite, CancellationToken ct)
        => LireAsync(cn, tx, (entite is null ? "" : " WHERE n.EntiteSource = @p AND n.RetireLe IS NULL") + " ORDER BY n.Libelle, n.Code", entite, ct);

    private static async Task<List<Neuf>> LireAsync(SqlConnection cn, SqlTransaction? tx, string suite, string? parametre, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(Colonnes + suite, cn, tx);
        cmd.Parameters.Add("@p", SqlDbType.NVarChar, 40).Value = (object?)parametre ?? DBNull.Value;
        var lus = new List<Neuf>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lus.Add(new Neuf(r.GetString(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), r.GetString(4), r.GetString(5), r.GetDateTime(6), r.GetBoolean(7)));
        return lus;
    }

    /// <summary>Le courrier <paramref name="code"/> comme un modele, a son texte de depart : l'en-tete et les images restent ceux du modele copie, que la V3 ne
    /// modifie jamais. Null : aucun courrier cree a ce code.</summary>
    public static async Task<MoteurModelesHtml.Modele?> ModeleAsync(SqlConnection cn, string code, CancellationToken ct)
    {
        if (await LireAsync(cn, code, ct) is not { } n) return null;
        var habit = n.CodeOrigine is { } o ? await MoteurModelesHtml.ModeleAsync(cn, o, ct, MoteurModelesHtml.Origine) : null;
        return new MoteurModelesHtml.Modele(n.Code, habit?.Nom ?? "maquette.html", n.Corps, habit?.Entete, habit?.NomEntete ?? "header.html", habit?.Fichiers ?? []) { Souple = true };
    }

    // --- La creation ------------------------------------------------------------------------------------------------

    /// <summary>Cree un courrier : son nom, le genre de dossier d'ou il part, et son texte de depart (une page blanche, ou la derniere version du modele
    /// <see cref="SaisieCourrierNeuf.Depuis"/>). Rend son code.</summary>
    public static async Task<string> CreerAsync(SqlConnection cn, Appelant moi, SaisieCourrierNeuf s, DateTime maintenant, CancellationToken ct)
    {
        var libelle = (s.Libelle ?? "").Trim();
        if (libelle.Length == 0) throw Refus("Donnez un nom à ce courrier : c'est lui que les agents verront dans leurs dossiers.");
        if (libelle.Length > 100) throw Refus("Le nom du courrier est trop long (100 caractères au plus).");
        var entite = Entites.FirstOrDefault(e => string.Equals(e, s.Entite?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw Refus("Dites de quels dossiers part ce courrier : affaire, procédure collective ou dossier du registre.");
        string corps;
        string? origine = null;
        if (s.Depuis?.Trim() is { Length: > 0 } depuis)
        {
            if (await MoteurModelesHtml.ModeleAsync(cn, depuis, ct) is not { } m)
                throw new RefusModeleCourrier(StatusCodes.Status404NotFound, $"Le modèle « {depuis} » n'est pas dans la base du greffe : il ne se copie pas.");
            if (MoteurModelesHtml.NonRepris(m) is { } motif) throw Refus($"Le modèle « {depuis} » ne se copie pas : {motif}.");
            corps = m.Corps;
            // La copie d'une copie garde l'habit du modele d'origine : son en-tete et ses images n'existent que la.
            origine = await LireAsync(cn, depuis, ct) is { } autre ? autre.CodeOrigine : m.Code;
        }
        else corps = PageBlanche(s.EnTete);

        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var code = await CodeLibreAsync(cn, tx, libelle, ct);
        await using (var cmd = new SqlCommand("""
            INSERT INTO edi.ModeleCourrier (Code, Libelle, EntiteSource, CodeOrigine, Corps, IdCompte, CreeLe) VALUES (@c, @l, @e, @o, @t, @a, @d)
            """, cn, tx))
        {
            cmd.Parameters.Add("@c", SqlDbType.NVarChar, 40).Value = code;
            cmd.Parameters.Add("@l", SqlDbType.NVarChar, 100).Value = libelle;
            cmd.Parameters.Add("@e", SqlDbType.VarChar, 16).Value = entite;
            cmd.Parameters.Add("@o", SqlDbType.NVarChar, 40).Value = (object?)origine ?? DBNull.Value;
            cmd.Parameters.Add("@t", SqlDbType.NVarChar, -1).Value = corps;
            cmd.Parameters.Add("@a", SqlDbType.Int).Value = moi.Id;
            cmd.Parameters.Add("@d", SqlDbType.DateTime2).Value = maintenant;
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await JournalGestes.EcrireAsync(cn, tx, moi, s.Ecran, ModelesCourriers.Famille, $"le modèle de courrier {code}", code, "a cree", null,
            new { libelle, entite, depuis = s.Depuis?.Trim() is { Length: > 0 } d ? d : "page blanche" }, ct);
        await tx.CommitAsync(ct);
        return code;
    }

    /// <summary>Retire un courrier cree dans l'application des dossiers et des listes, ou l'y remet : son texte, ses versions et les courriers deja ecrits restent.</summary>
    public static async Task RetirerAsync(SqlConnection cn, Appelant moi, SaisieRetraitCourrier s, DateTime maintenant, CancellationToken ct)
    {
        if (await LireAsync(cn, s.Code ?? "", ct) is not { } n)
            throw new RefusModeleCourrier(StatusCodes.Status404NotFound, $"« {s.Code} » n'est pas un courrier créé dans l'application : il ne se retire pas.");
        if (n.Retire == s.Retire) return;
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using (var cmd = new SqlCommand("UPDATE edi.ModeleCourrier SET RetireLe = @d WHERE Code = @c", cn, tx))
        {
            cmd.Parameters.Add("@d", SqlDbType.DateTime2).Value = s.Retire ? maintenant : DBNull.Value;
            cmd.Parameters.Add("@c", SqlDbType.NVarChar, 40).Value = n.Code;
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await JournalGestes.EcrireAsync(cn, tx, moi, s.Ecran, ModelesCourriers.Famille, $"le modèle de courrier {n.Code}", n.Code, "a modifie",
            new { retire = n.Retire }, new { retire = s.Retire }, ct);
        await tx.CommitAsync(ct);
    }

    private static RefusModeleCourrier Refus(string motif) => new(StatusCodes.Status400BadRequest, motif);

    /// <summary>« Lettre d'envoi des pièces » → « V3_LETTRE_D_ENVOI_DES_PIECES », suivi d'un numero s'il est pris. Le prefixe le separe des codes de RIG v2.</summary>
    internal static string CodeDe(string libelle)
    {
        var sb = new StringBuilder("V3_");
        foreach (var c in libelle.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
            else if (sb[^1] != '_') sb.Append('_');
        }
        var code = sb.ToString().TrimEnd('_');
        return code.Length <= 2 ? "V3_COURRIER" : code.Length > 36 ? code[..36].TrimEnd('_') : code;
    }

    private static async Task<string> CodeLibreAsync(SqlConnection cn, SqlTransaction tx, string libelle, CancellationToken ct)
    {
        var racine = CodeDe(libelle);
        for (var n = 1; ; n++)
        {
            var code = n == 1 ? racine : $"{racine}_{n}";
            await using var cmd = new SqlCommand("""
                SELECT (SELECT COUNT(*) FROM edi.ModeleCourrier WITH (UPDLOCK, HOLDLOCK) WHERE Code = @c) + (SELECT COUNT(*) FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE = @c)
                """, cn, tx);
            cmd.Parameters.Add("@c", SqlDbType.NVarChar, 40).Value = code;
            if ((int)(await cmd.ExecuteScalarAsync(ct))! == 0) return code;
        }
    }

    /// <summary>Une page A4 aux marges d'une lettre de greffe (2,5 cm), en Arial 10 comme les modeles du registre ; avec l'en-tete : le logo et l'adresse du greffe,
    /// l'adresse du destinataire a la place de la fenetre de l'enveloppe, la date et l'objet, puis le texte.</summary>
    internal static string PageBlanche(bool enTete)
    {
        const string vide = "<p class=MsoNormal><o:p>&nbsp;</o:p></p>";
        static string P(string texte, string style = "") => $"<p class=MsoNormal{(style.Length > 0 ? $" style='{style}'" : "")}>{texte}</p>";
        var corps = enTete
            ? string.Join("\n",
            [
                P("%%LOGO%%"), P("<b>(TypeEtNomGreffeMin)</b>"), P("(AdresseMin)"), vide, vide,
                P("(DesignationDestinataire)", "margin-left:8.0cm"), P("(AdresseDestinataire)", "margin-left:8.0cm"), vide, vide,
                P("(VilleMin), le (Date)", "margin-left:8.0cm"), vide,
                P("<b>Objet&nbsp;: </b>"), vide, P("Madame, Monsieur,"), vide, P("Votre texte", "text-align:justify"), vide,
                P("Je vous prie d'agréer, Madame, Monsieur, mes salutations distinguées.", "text-align:justify"), vide, P("Le greffier", "margin-left:8.0cm"),
            ])
            : vide;
        return $$"""
            <html xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:w="urn:schemas-microsoft-com:office:word">
            <head>
            <meta http-equiv=Content-Type content="text/html; charset=windows-1252">
            <style>
            <!--
            p.MsoNormal, li.MsoNormal, div.MsoNormal
            	{margin:0cm;
            	margin-bottom:.0001pt;
            	font-size:10.0pt;
            	font-family:"Arial","sans-serif";}
            @page WordSection1
            	{size:595.3pt 841.9pt;
            	margin:70.85pt 70.85pt 70.85pt 70.85pt;
            	mso-header-margin:35.4pt;
            	mso-footer-margin:35.4pt;
            	mso-paper-source:0;}
            div.WordSection1
            	{page:WordSection1;}
            -->
            </style>
            </head>
            <body lang=FR style='tab-interval:35.4pt'>
            <div class=WordSection1>
            {{corps}}
            </div>
            </body>
            </html>
            """;
    }

    // --- Le dossier -------------------------------------------------------------------------------------------------

    /// <summary>Des dossiers du greffe avec lesquels remplir le courrier : ceux dont le numero commence par <paramref name="recherche"/> ou dont le nom la contient ;
    /// sans recherche, les derniers.</summary>
    public static async Task<List<DossierCourrier>> ProposerAsync(SqlConnection cn, string entite, string? recherche, int max, CancellationToken ct)
    {
        var sql = entite switch
        {
            RoutesCourriers.EntiteInstance => """
                SELECT TOP (@n) Id AS INSTN_ID_INSTN, NumeroRole AS INSTN_NUM_ROLE, NomCourant AS INSTN_NOM_COURANT, DateEnrolement AS INSTN_DATE_ENROLEMENT FROM pcol.Instance AS i
                WHERE (@r = N'' AND EXISTS (SELECT 1 FROM v2.PARTIE WHERE PRT_ID_INSTN = i.Id)) OR (@r <> N'' AND (NumeroRole LIKE @debut OR NomCourant LIKE @dedans))
                ORDER BY Id DESC
                """,
            RoutesCourriers.EntiteProcedureCollective => """
                SELECT TOP (@n) Id AS PRCLL_ID_PRCLL, NumeroProcedure AS PRCLL_NUM_PC, NomAffaire AS PRCLL_NOM_AFFAIRE, DateOuverture AS PRCLL_DATE_OUVERTURE FROM pcol.ProcedureCollective
                WHERE @r = N'' OR NumeroProcedure LIKE @debut OR NomAffaire LIKE @dedans ORDER BY Id DESC
                """,
            _ => """
                SELECT TOP (@n) d.Id, d.NumeroGestion, e.Denomination, CONVERT(datetime, NULL) FROM rcs.Dossier AS d JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
                WHERE d.Genre = N'Rcs' AND (@r = N'' OR d.NumeroGestion LIKE @debut OR d.Siren LIKE @debut OR e.Denomination LIKE @dedans) ORDER BY d.Id DESC
                """,
        };
        var r0 = (recherche ?? "").Trim();
        var motif = r0.Replace("[", "[[]", StringComparison.Ordinal).Replace("%", "[%]", StringComparison.Ordinal).Replace("_", "[_]", StringComparison.Ordinal);
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@n", max);
        cmd.Parameters.AddWithValue("@r", r0);
        cmd.Parameters.AddWithValue("@debut", motif + "%");
        cmd.Parameters.AddWithValue("@dedans", "%" + motif + "%");
        var dossiers = new List<DossierCourrier>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string S(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
            dossiers.Add(new DossierCourrier(DossierCourrier.PrefixeDossier + S(0), S(2).Length > 0 ? S(2) : "sans nom", S(1), r.IsDBNull(3) ? null : r.GetDateTime(3)));
        }
        return dossiers;
    }

    /// <summary>Le courrier <paramref name="n"/> du dossier <paramref name="id"/>, tel que sa demande d'edition le portera, sans rien ecrire : de quoi le remplir a
    /// l'ecran, et verifier avant d'ecrire qu'il se fabrique. Le destinataire est celui que le dossier donne d'office.</summary>
    public static async Task<MoteurModelesHtml.Edition> EditionDuDossierAsync(SqlConnection cn, Neuf n, int id, DateTime maintenant, CancellationToken ct)
    {
        var (designation, bloc) = await DestinataireAsync(cn, n.Entite, id, ct);
        return MoteurModelesHtml.Edition.Neuve(n.Code, Processus, n.Entite, id.ToString(CultureInfo.InvariantCulture), designation, bloc, n.Libelle, maintenant);
    }

    /// <summary>Pourquoi le courrier <paramref name="code"/> ne se fabriquerait pas pour ce dossier ; null s'il se fabrique.</summary>
    public static async Task<string?> MotifNonFabriqueAsync(SqlConnection cn, string code, int id, DateTime maintenant, CancellationToken ct)
    {
        if (await LireAsync(cn, code, ct) is not { } n || await MoteurModelesHtml.ModeleAsync(cn, code, ct) is not { } m) return $"Le courrier « {code} » n'est plus dans la base du greffe.";
        if (MoteurModelesHtml.NonRepris(m) is { } motif) return $"Le courrier « {n.Libelle} » ne se fabrique pas : {motif}.";
        return await FluxAsync(cn, await EditionDuDossierAsync(cn, n, id, maintenant, ct), maintenant, ct) is null
            ? $"Les données du dossier {id} ne sont pas dans la base du greffe : « {n.Libelle} » n'est pas écrit." : null;
    }

    /// <summary>Le destinataire d'office : la societe a son siege, le debiteur a son adresse, le premier defendeur de l'affaire.</summary>
    private static async Task<(string Designation, string Bloc)> DestinataireAsync(SqlConnection cn, string entite, int id, CancellationToken ct)
    {
        var ligne = await FluxModelesHtml.LigneAsync(cn, entite switch
        {
            RoutesCourriers.EntiteInstance =>
                "SELECT TOP (1) PRT_DESIGNATION AS Nom, PRT_ID_ADRBS AS Adresse FROM v2.PARTIE WHERE PRT_ID_INSTN = @id AND PRT_QUALIF_PARTIE LIKE 'F%' ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT",
            RoutesCourriers.EntiteProcedureCollective => "SELECT NomAffaire AS Nom, IdAdresse AS Adresse FROM pcol.ProcedureCollective WHERE Id = @id",
            _ => """
                SELECT e.Denomination AS Nom, (SELECT TOP (1) IdAdresse FROM rcs.Etablissement WHERE IdDossier = d.Id AND ISNULL(EstSupprime, 0) = 0
                    ORDER BY CASE WHEN TypeAdresse IN ('SPM', 'HRM') THEN 0 ELSE 1 END, Id) AS Adresse
                FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE d.Id = @id
                """,
        }, ct, ("@id", id));
        if (ligne is null) return ("", "");
        return (FluxModelesHtml.Texte(ligne["Nom"]), ligne["Adresse"] is int a ? await FluxEditionsRcs.AdresseMultiLignesAsync(cn, a, ct) : "");
    }

    /// <summary>Les donnees du dossier d'un courrier cree dans l'application (<see cref="Processus"/>) : celles de l'affaire (etapes de FluxIns), de la procedure
    /// collective (etapes de FluxEp, sans evenement) ou du dossier du registre (<see cref="FluxEditionsRcs.DossierSeulAsync"/>). Null : le dossier n'est pas dans la base.</summary>
    public static async Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(e.IdSource, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;
        if (e.EntiteSource.Equals(RoutesCourriers.EntiteDossierRcs, StringComparison.OrdinalIgnoreCase)) return await FluxEditionsRcs.DossierSeulAsync(cn, e, id, ct);
        var instance = e.EntiteSource.Equals(RoutesCourriers.EntiteInstance, StringComparison.OrdinalIgnoreCase);
        var tetes = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        void Tete(string code, object? valeur) { if (valeur is int v) tetes[code] = [v.ToString(CultureInfo.InvariantCulture)]; }
        if (instance)
        {
            if (await FluxModelesHtml.LigneAsync(cn, "SELECT IdProcedure AS INSTN_ID_PRCLL, IdPrevention AS INSTN_ID_PREVE FROM pcol.Instance WHERE Id = @id", ct, ("@id", id)) is not { } i) return null;
            Tete(DemandesRcs.Instance, id);
            Tete(DemandesRcs.Procedure, i["INSTN_ID_PRCLL"]);
            Tete(DemandesRcs.Prevention, i["INSTN_ID_PREVE"]);
        }
        else
        {
            if (await FluxModelesHtml.LigneAsync(cn, "SELECT Id AS PRCLL_ID_PRCLL FROM pcol.ProcedureCollective WHERE Id = @id", ct, ("@id", id)) is null) return null;
            Tete(DemandesRcs.Procedure, id);
        }
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, Processus, maintenant, ct, tetes);
        if (instance) await FluxIns.EtapesAsync(x);
        else
        {
            await x.AffichagePcAsync(id);
            await x.OrganesPcAsync(id);
            await x.EtablissementsAsync(id);
            await x.EvenementsPcAsync(id);
            await x.DirigeantsAsync("Affichage Dirigeant PC", "IdProcedure", id);
            await x.DestinataireAsync();
            await x.InfoGeneraleAsync();
        }
        return x.Document;
    }
}
