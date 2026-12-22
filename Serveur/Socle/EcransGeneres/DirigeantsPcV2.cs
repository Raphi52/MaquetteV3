using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La section « Dirigeants » de la fiche PROC_MPC : l'étape ETP_DIRIGEANTS_PC de RIG v2, sur une PC ou une prévention (PROC_MPC.cs:329-330 pour une PC,
/// le même pour une prévention en mode MODPR). Lot 48 du plan-0b5d53ce (10/12/2026).
///
/// SOURCE (ancien RIG) : OPE_DIRIGEANTS_PC.cs (Rig_Etape_Instance\PROCEDURE_COLLECTIVE\Saisie\ETP_DIRIGEANTS_PC), DirigeantPC.cs
/// (Outils\DLL\RigMetier\JUDICIAIRE), ProcedureCollective.Sauve (ProcedureCollective.cs:3077-3086) et Prevention.Sauve :
///   - la liste : les dirigeants dont la civilité est renseignée, dans l'ordre DRGPC_NUM_ORDRE (ListeDirigeantsPC, ProcedureCollective.cs:1035) ;
///     leur code PDIR (le premier), puis DIR + ordre (DirigeantPC.CboSynonyme, :397) ;
///   - l'AJOUT d'un dirigeant (ChangementMetierBase, OPE_DIRIGEANTS_PC.cs:229-243 : DRGPC_ETAT_INFO « 1 ») ; sa SUPPRESSION (Deleted, :257-259 :
///     DoDelete) ; la MODIFICATION EN PLACE d'un dirigeant existant (la zone de saisie liée à l'objet, DoInitZoneSaisie :115-150 ; DirigeantPC.Sauve
///     :372-389 réécrit sa ligne, son id, son ordre et son numéro source gardés ; une personne morale perd naissance, lieu, département, pays et
///     nationalité) ; la sauvegarde renumérote 1..n les dirigeants restants (ProcedureCollective.cs:3078-3084) ;
///   - les contrôles de la saisie : ceux du dépôt d'un évènement PC (DepotsPcV2.DirigeantsAsync, lot 37, la même opération OPE_DIRIGEANTS_PC).
/// La V3 : le dirigeant à modifier ou supprimer se choisit en COCHANT sa ligne (ChampFiche.Choix : son code remplit « Code du dirigeant à
/// modifier ») ; « Nouvelle saisie du dirigeant » le réécrit en entier, dans le format du dépôt (une ligne « FONCTION ; CIVILITÉ ; NOM ; PRÉNOMS ;
/// clé=valeur… », que la colonne « Saisie actuelle » du tableau donne toute prête) ; « Dirigeants à ajouter » en ajoute, un par ligne. RIG v2 tronque
/// un texte trop long (TronquageAuto) ; la V3 le refuse en rouge, à la longueur de sa colonne (v2.DIRIGEANT_PC).
/// </summary>
internal static class DirigeantsPcV2
{
    internal const string Section = "Dirigeants", ChampTableau = "Dirigeants de la procédure", ChampCode = "Code du dirigeant à modifier",
                          ChampNouvelleSaisie = "Nouvelle saisie du dirigeant", ChampSupprimer = "Supprimer le dirigeant", ChampAjouts = "Dirigeants à ajouter";

    /// <summary>Les saisies de la section, comme clés « Section › Libellé » (GesteEcran.Cle).</summary>
    internal static readonly string[] Saisies = [.. new[] { ChampCode, ChampNouvelleSaisie, ChampSupprimer, ChampAjouts }.Select(c => GesteEcran.Cle(Section, c))];

    /// <summary>Un dirigeant de la PC ou de la prévention : son id, son ordre, son code (PDIR, DIR2…), ce que le tableau montre, et sa saisie actuelle.</summary>
    internal sealed record Dirigeant(int Id, short Ordre, string Code, string Fonction, string Nom, DateTime? Naissance, string Adresse, string Saisie)
    {
        /// <summary>Son adresse dans l'annuaire (DRGPC_ID_ADRBS) : gardée quand la nouvelle saisie la répète telle quelle.</summary>
        public int? IdAdresse { get; init; }
    }

    /// <summary>Les dirigeants de la PC (DRGPC_ID_PRCLL) ou de la prévention (DRGPC_ID_PREVE) à civilité renseignée, dans leur ordre.</summary>
    internal static async Task<IReadOnlyList<Dirigeant>> LireAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var liste = new List<Dirigeant>();
        var sql = $"""
            SELECT d.DRGPC_ID_DRGPC AS Id, ISNULL(d.DRGPC_NUM_ORDRE, 0) AS Ordre, ISNULL(RTRIM(d.DRGPC_FONCTION_DIRIGEANT), '') AS Fonction,
                   RTRIM(d.DRGPC_CIVILITE) AS Civilite, ISNULL(RTRIM(d.DRGPC_PATRONYME), '') AS Patronyme, ISNULL(RTRIM(d.DRGPC_PRENOMS), '') AS Prenoms,
                   ISNULL(RTRIM(d.DRGPC_NOM_USAGE), '') AS NomUsage, ISNULL(RTRIM(d.DRGPC_DENOMINATION), '') AS Denomination,
                   ISNULL(RTRIM(d.DRGPC_SIGLE), '') AS Sigle, d.DRGPC_DATE_NAISSANCE AS Naissance, ISNULL(RTRIM(d.DRGPC_LIEU_NAISSANCE), '') AS Lieu,
                   ISNULL(RTRIM(d.DRGPC_DEPARTEMENT_NAISS), '') AS Departement, ISNULL(RTRIM(d.DRGPC_ARROND_NAISSANCE), '') AS Arrondissement,
                   ISNULL(RTRIM(d.DRGPC_PAYS), '') AS Pays, ISNULL(RTRIM(d.DRGPC_NATIONALITE), '') AS Nationalite,
                   ISNULL(RTRIM(d.DRGPC_TELEPHONE), '') AS Telephone, ISNULL(RTRIM(d.DRGPC_ADRESSE_MAIL), '') AS Courriel,
                   ISNULL(RTRIM(d.DRGPC_FONCTION_CLAIR), '') AS Precision, ISNULL(d.DRGPC_TEXTE_REPPM, '') AS Representant,
                   ISNULL({EtablissementsPcV2.AdresseLue}, '') AS Adresse, d.DRGPC_ID_ADRBS AS IdAdresse
            FROM v2.DIRIGEANT_PC AS d
            LEFT JOIN rcs.Adresse AS a ON a.Id = d.DRGPC_ID_ADRBS
            WHERE d.DRGPC_ID_{(p.Pc ? "PRCLL" : "PREVE")} = @id AND ISNULL(d.DRGPC_CIVILITE, '') <> ''
            ORDER BY d.DRGPC_NUM_ORDRE, d.DRGPC_ID_DRGPC
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            var ordre = Convert.ToInt16(r["Ordre"], CultureInfo.InvariantCulture);
            var civilite = T("Civilite");
            var pm = civilite is "PM" or "ND";
            var naissance = FormeLigne.DateDe(r, "Naissance");
            var nom = pm ? T("Denomination") : $"{T("Patronyme")} {T("Prenoms")}".Trim();
            // La saisie actuelle, dans le format que DepotsPcV2.DirigeantsAsync lit : la réécrire en entier la garde telle quelle.
            var morceaux = new List<string> { T("Fonction"), civilite, pm ? T("Denomination") : T("Patronyme"), pm ? T("Sigle") : T("Prenoms") };
            void Cle(string cle, string valeur) { if (valeur.Length > 0) morceaux.Add($"{cle}={valeur}"); }
            if (!pm)
            {
                Cle("naissance", naissance is { } n ? n.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "");
                Cle("lieu", T("Lieu"));
                Cle("département", T("Departement"));
                Cle("arrondissement", T("Arrondissement"));
                Cle("pays", T("Pays"));
                Cle("nationalité", T("Nationalite"));
                // Le nom d'usage qu'un MR ou une MLLE prend de son patronyme (GestionNom) n'est pas répété.
                if (T("NomUsage") != T("Patronyme") || civilite is not ("MR" or "MLLE")) Cle("usage", T("NomUsage"));
            }
            Cle("adresse", T("Adresse"));
            Cle("téléphone", T("Telephone"));
            Cle("courriel", T("Courriel"));
            Cle("précision", T("Precision"));
            if (pm) Cle("représentant", T("Representant").ReplaceLineEndings(" "));
            liste.Add(new Dirigeant(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), ordre, ordre == 1 ? "PDIR" : "DIR" + ordre, T("Fonction"), nom,
                naissance, T("Adresse"), string.Join(" ; ", morceaux)) { IdAdresse = r["IdAdresse"] is int idAdresse ? idAdresse : null });
        }
        return liste;
    }

    /// <summary>Les colonnes du tableau de la fiche (le code d'abord : la ligne cochée le donne, ChampFiche.Choix).</summary>
    internal static readonly string[] Colonnes = ["Code", "Fonction", "Nom", "Naissance", "Adresse", "Saisie actuelle"];

    /// <summary>Les lignes du tableau de la fiche, une par dirigeant, dans l'ordre des <see cref="Colonnes"/>.</summary>
    internal static string[][] Lignes(IReadOnlyList<Dirigeant> liste)
        => [.. liste.Select(d => new[] { d.Code, d.Fonction, d.Nom, FormeLigne.Date(d.Naissance), d.Adresse, d.Saisie })];

    /// <summary>Ce que le geste écrit : le dirigeant réécrit (et sa saisie nouvelle), puis les retraits et les ajouts (DepotsPcV2.EcrireDirigeantsAsync).</summary>
    internal sealed record Prevu(Dirigeant? Modifie, DepotsPcV2.DirigeantSaisi? Nouveau, DepotsPcV2.DirigeantsDuDepot Changements);

    private static IssueGeste Rouge(string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(Section, libelle, message)]);

    /// <summary>Les longueurs des colonnes texte de v2.DIRIGEANT_PC (lues sur la copie de dev, 10/12/2026) : RIG v2 tronque, la V3 refuse.</summary>
    private static readonly (string Libelle, Func<DepotsPcV2.DirigeantSaisi, string?> Valeur, int Maximum)[] Longueurs =
    [
        ("Le nom", d => d.Patronyme, 35), ("Les prénoms", d => d.Prenoms, 62), ("Le nom d'usage", d => d.NomUsage, 35), ("Le sigle", d => d.Sigle, 35),
        ("Le lieu de naissance", d => d.Lieu, 50), ("Le téléphone", d => d.Telephone, 15), ("Le courriel", d => d.Mail, 70),
    ];

    private static string? Trop(DepotsPcV2.DirigeantSaisi d)
        => Longueurs.Select(l => (l.Libelle, Texte: l.Valeur(d), l.Maximum)).FirstOrDefault(l => l.Texte is { } t && t.Length > l.Maximum) is { Texte: { } texte } trop
            ? $"{trop.Libelle} du dirigeant « {d.Nom} » a {texte.Length} caractères, {trop.Maximum} au plus (v2.DIRIGEANT_PC)."
            : null;

    /// <summary>
    /// Les saisies de la section, contrôlées AVANT toute écriture (un refus n'écrit rien) : le dirigeant coché se réécrit (« Nouvelle saisie ») ou se
    /// supprime, pas les deux ; les lignes à ajouter passent les contrôles du dépôt (DepotsPcV2.DirigeantsAsync). Null : rien ne change.
    /// </summary>
    internal static async Task<(Prevu? Prevu, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, ProcedureLue p, IReadOnlyList<Dirigeant> liste,
        CancellationToken ct)
    {
        string Saisie(string champ) => (geste.Valeur(Section, champ) ?? "").Trim();
        var code = Saisie(ChampCode).ToUpperInvariant();
        var nouvelle = Saisie(ChampNouvelleSaisie);
        var supprimerTexte = Saisie(ChampSupprimer);
        var ajouts = Saisie(ChampAjouts);
        if (supprimerTexte.Length > 0 && supprimerTexte != FormeLigne.Case(true))
            return (null, Rouge(ChampSupprimer, $"« {ChampSupprimer} » : cochez la case, ou laissez-la vide ({supprimerTexte})."));
        var supprimer = supprimerTexte.Length > 0;
        if (code.Length + nouvelle.Length + ajouts.Length == 0 && !supprimer) return (null, null);

        Dirigeant? cible = null;
        if (code.Length > 0 || nouvelle.Length > 0 || supprimer)
        {
            if (code.Length == 0)
                return (null, Rouge(ChampCode, $"« {ChampCode} » : cochez dans le tableau le dirigeant à {(supprimer ? "supprimer" : "modifier")}."));
            cible = liste.FirstOrDefault(d => d.Code == code);
            if (cible is null)
                return (null, Rouge(ChampCode, $"Aucun dirigeant « {code} » sur {p.EnMots} (" +
                                               (liste.Count == 0 ? "elle n'en a aucun)." : $"ses dirigeants : {string.Join(", ", liste.Select(d => $"{d.Code} {d.Nom}"))}).")));
            if (supprimer && nouvelle.Length > 0)
                return (null, Rouge(ChampSupprimer, $"Le dirigeant {cible.Code} se modifie ou se supprime, pas les deux : videz « {ChampNouvelleSaisie} » ou décochez la suppression."));
            if (!supprimer && nouvelle.Length == 0)
                return (null, Rouge(ChampNouvelleSaisie, $"« {ChampNouvelleSaisie} » : réécrivez le dirigeant {cible.Code} (sa « Saisie actuelle » du tableau, corrigée), " +
                                                         $"ou cochez « {ChampSupprimer} »."));
        }

        var porteur = p.Pc ? "PRCLL" : "PREVE";
        var cleAjouts = GesteEcran.Cle(Section, ChampAjouts);
        var cleCode = GesteEcran.Cle(Section, ChampCode);
        var (changements, refus, champ) = await DepotsPcV2.DirigeantsAsync(geste, porteur, p.Id, ajouts, supprimer ? code : "", cleAjouts, cleCode, ct);
        if (changements is null) return (null, IssueGeste.Refuser(refus!, [new ChampEnErreur(champ ?? cleAjouts, refus!)]));
        if (changements.Ajouts.Select(Trop).FirstOrDefault(m => m is not null) is { } longAjout) return (null, Rouge(ChampAjouts, longAjout));

        DepotsPcV2.DirigeantSaisi? nouveau = null;
        if (nouvelle.Length > 0)
        {
            if (nouvelle.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length > 1)
                return (null, Rouge(ChampNouvelleSaisie, $"« {ChampNouvelleSaisie} » : une seule ligne, celle du dirigeant {cible!.Code} (les nouveaux dirigeants vont dans « {ChampAjouts} »)."));
            var cleNouvelle = GesteEcran.Cle(Section, ChampNouvelleSaisie);
            var (lu, refusNouvelle, _) = await DepotsPcV2.DirigeantsAsync(geste, porteur, p.Id, nouvelle, "", cleNouvelle, cleCode, ct);
            if (lu is null) return (null, Rouge(ChampNouvelleSaisie, refusNouvelle!));
            nouveau = lu.Ajouts[0];
            if (Trop(nouveau) is { } longNouveau) return (null, Rouge(ChampNouvelleSaisie, longNouveau));
            if (cible!.Saisie == nouvelle)
                return (null, Rouge(ChampNouvelleSaisie, $"« {ChampNouvelleSaisie} » : c'est la saisie actuelle du dirigeant {cible.Code}, rien ne change."));
        }
        return (new Prevu(supprimer ? null : cible, nouveau, changements), null);
    }

    /// <summary>
    /// ÉCRIT les dirigeants comme RIG v2 : le dirigeant modifié réécrit en place (DirigeantPC.Sauve : sa ligne, son id, son ordre, son numéro source,
    /// son état info et son consentement gardés ; son adresse reprise de l'annuaire ou ajoutée, ImportFichierCreances.AdresseAsync comme le dépôt),
    /// puis les retraits et les ajouts renumérotés (DepotsPcV2.EcrireDirigeantsAsync, ProcedureCollective.cs:3077-3086). Rend les traces et le message.
    /// </summary>
    internal static async Task<(List<TraceGeste> Traces, string Message)> EcrireAsync(GesteEnCours geste, ProcedureLue p, Prevu prevu, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var messages = new List<string>();
        if (prevu is { Modifie: { } cible, Nouveau: { } a })
        {
            // L'adresse répétée telle quelle garde sa ligne de l'annuaire (RIG v2 ne touche pas DRGPC_ID_ADRBS d'une adresse non modifiée) ; une autre est
            // reprise de l'annuaire si elle y est, sinon ajoutée (comme le dépôt).
            int? idAdresse = a.Adresse is not { } adr ? null
                : string.Equals($"{adr.Voie}, {adr.CodePostal} {adr.Localite}", cible.Adresse, StringComparison.OrdinalIgnoreCase) ? cible.IdAdresse
                : await ImportFichierCreances.AdresseAsync(geste, adr.Voie, adr.CodePostal, adr.Localite, "FRA", "", ct);
            var valeurs = new Dictionary<string, object?>
            {
                ["DRGPC_FONCTION_DIRIGEANT"] = a.Fonction, ["DRGPC_CIVILITE"] = a.Civilite, ["DRGPC_PATRONYME"] = a.Patronyme, ["DRGPC_PRENOMS"] = a.Prenoms,
                ["DRGPC_NOM_USAGE"] = a.NomUsage, ["DRGPC_DENOMINATION"] = a.Denomination, ["DRGPC_SIGLE"] = a.Sigle, ["DRGPC_DATE_NAISSANCE"] = a.Naissance,
                ["DRGPC_LIEU_NAISSANCE"] = a.Lieu, ["DRGPC_DEPARTEMENT_NAISS"] = a.Departement, ["DRGPC_ARROND_NAISSANCE"] = a.Arrondissement,
                ["DRGPC_PAYS"] = a.Pays, ["DRGPC_NATIONALITE"] = a.Nationalite, ["DRGPC_ID_ADRBS"] = idAdresse, ["DRGPC_TELEPHONE"] = a.Telephone,
                ["DRGPC_ADRESSE_MAIL"] = a.Mail, ["DRGPC_FONCTION_CLAIR"] = a.Precision, ["DRGPC_TEXTE_REPPM"] = a.Representant,
            };
            var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PC", ct);
            var presentes = valeurs.Where(kv => colonnes.Contains(kv.Key)).ToList();
            await geste.EcrireAsync(
                $"UPDATE v2.DIRIGEANT_PC SET {string.Join(", ", presentes.Select((kv, i) => $"{kv.Key} = @v{i}"))} WHERE DRGPC_ID_DRGPC = @id AND DRGPC_ID_{(p.Pc ? "PRCLL" : "PREVE")} = @pc",
                ct, [.. presentes.Select((kv, i) => new SqlParameter($"@v{i}", kv.Value ?? DBNull.Value)), new SqlParameter("@id", cible.Id), new SqlParameter("@pc", p.Id)]);
            traces.Add(new TraceGeste("affaire", $"le dirigeant {cible.Code} {cible.Nom} de {p.Numero}", cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Saisie = cible.Saisie }, new { Saisie = (await LireAsync(geste.Base, geste.Transaction, p, ct)).First(d => d.Id == cible.Id).Saisie, Adresse = idAdresse }));
            messages.Add($"dirigeant {cible.Code} modifié ({a.Fonction} {a.Nom})");
        }
        if (!prevu.Changements.Vide)
        {
            traces.AddRange(await DepotsPcV2.EcrireDirigeantsAsync(geste, p.Pc ? "PRCLL" : "PREVE", p.Id, p.Numero, prevu.Changements, ct));
            messages.Add(DepotsPcV2.MessageDirigeants(prevu.Changements));
        }
        return (traces, string.Join(" ; ", messages));
    }
}
