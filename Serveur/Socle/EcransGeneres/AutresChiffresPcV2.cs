using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La liste « Autre chiffre » de l'étape des chiffres économiques (lot 48 du plan-0b5d53ce, 10/12/2026) : un autre chiffre de la PC ou de la prévention
/// (v2.AUTRE_CHIFFRE, rattaché à sa ligne de v2.CHIFFRES_PC par ACHFF_ID_CHFFP) s'ajoute, se modifie ou se supprime, un à la fois, dans la section
/// « Chiffres économiques » de la fiche PROC_MPC. L'autre chiffre à modifier ou supprimer se choisit en cochant sa ligne (ChampFiche.Choix).
///
/// SOURCE (ancien RIG) : OPE_AUTRE_CHIFFRE.cs / .Designer.cs (Rig_Etape_Instance\PROCEDURE_COLLECTIVE\Saisie\ETP_CHIFFRES_PC) ; ChiffresPc.Sauve
/// (Outils\DLL\RigMetier\JUDICIAIRE\ChiffresPc.cs:248-268) ; colonnes : RigBaseGreffe\GREFFE\AUTRE_CHIFFRE.cs.
///   - le code chiffre est OBLIGATOIRE (ultCBCodeChiffre, Designer:158), dans CODE_CHIFFRE (ULT_COMBO_CODE_CHIFFRE) ;
///   - un code de TAXE ou d'ACOMPTE (R_CODECHIFFR_TAXE, R_CODECHIFFR_ACOMPTE) montre la fonction (FONCTION_PC) et l'abrégé de l'organe (MANDATAIRE_PC,
///     ULT_COMBO_MANDATAIRE_PC), obligatoires (Designer:171, :183), et rend la date et le montant obligatoires (ComboCodeChiffre_ChangementValeur,
///     :79-93) ; pour un autre code, la fonction et l'organe sont cachés : la V3 les refuse saisis ;
///   - le NOMBRE et le MONTANT s'excluent (ultMNombre_ChangementValeur, ultMMontant_ChangementValeur, :94-129) : un nombre cache et vide le montant, le
///     hors taxe, la devise et le montant antérieur ; un montant cache et vide le nombre ;
///   - un autre chiffre neuf prend la devise du greffe (DoInitZoneSaisie, :63-68), qu'un nombre saisi efface (:111-115) ;
///   - le rang (ACHFF_NUM_ORDRE) est la place de l'opération : l'ajouté en dernier ; une suppression renumérote les suivants 1..n (ChangementNumOrdre,
///     :160-162), écrits en deux temps (négatifs d'abord) à cause de la contrainte d'unicité du rang (ChiffresPc.cs:250-258) ;
///   - sans ligne CHIFFRES_PC, la sauvegarde la crée d'abord (ChiffresPc.Sauve : la devise du greffe, les cases à faux, comme l'écrivain).
/// Une saisie illisible (date, nombre, montant, durée de plus de 2 caractères) passe en rouge au champ, sans rien écrire.
/// </summary>
internal static class AutresChiffresPcV2
{
    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    internal const string ChampTableau = "Autres chiffres", ChampNumero = "N° de l'autre chiffre", ChampCode = "Code de l'autre chiffre",
                          ChampLogique = "Logique exercice", ChampDate = "Date de l'autre chiffre", ChampDuree = "Durée en mois",
                          ChampNombre = "Si chiffre non monétaire : Nombre", ChampMontant = "Si chiffre monétaire : Montant", ChampHorsTaxe = "Hors taxe",
                          ChampDevise = "Devise de l'autre chiffre", ChampMontantAnterieur = "Montant antérieur", ChampFonction = "Fonction de l'organe",
                          ChampOrgane = "Abrégé de l'organe", ChampSupprimer = "Supprimer l'autre chiffre";

    /// <summary>Les champs de saisie (le tableau mis à part), dans l'ordre de la fiche.</summary>
    internal static readonly string[] Champs =
    [
        ChampNumero, ChampCode, ChampLogique, ChampDate, ChampDuree, ChampNombre, ChampMontant, ChampHorsTaxe, ChampDevise, ChampMontantAnterieur,
        ChampFonction, ChampOrgane, ChampSupprimer,
    ];

    internal static readonly string[] Saisies = [.. Champs.Select(c => GesteEcran.Cle(SectionChiffres, c))];

    internal static readonly string[] Colonnes =
        ["N°", "Code", "Libellé", "Logique exercice", "Date", "Durée", "Nombre", "Montant", "Hors taxe", "Devise", "Montant antérieur", "Fonction", "Organe"];

    /// <summary>Un autre chiffre lu, dans l'ordre de son rang.</summary>
    internal sealed record AutreChiffre(int Id, short Ordre, string Code, string Libelle, bool? Logique, DateTime? Date, string Duree, double? Nombre,
                                        decimal? Montant, bool? HorsTaxe, string Devise, decimal? MontantAnterieur, string Fonction, string Organe);

    /// <summary>Ce que le geste écrit : la cible (null : un ajout), sa suppression, ses colonnes et leur avant / après.</summary>
    internal sealed record Prevu(AutreChiffre? Cible, bool Supprimer, IReadOnlyDictionary<string, object?> Valeurs,
                                 IReadOnlyDictionary<string, string> Avant, IReadOnlyDictionary<string, string> Apres);

    /// <summary>Les autres chiffres de la PC ou de la prévention (par sa ligne CHIFFRES_PC), dans l'ordre de leur rang.</summary>
    internal static async Task<IReadOnlyList<AutreChiffre>> LireAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var sql = $"""
            SELECT a.ACHFF_ID_ACHFF AS Id, a.ACHFF_NUM_ORDRE AS Ordre, RTRIM(a.ACHFF_CODE_CHIFFRE) AS Code, ISNULL(RTRIM(cc.R_CODECHIFFR_LIBELLE_ECRAN), '') AS Libelle,
                   a.ACHFF_LOGIQUE_EXERCICE AS Logique, a.ACHFF_DATE AS DateChiffre, ISNULL(RTRIM(a.ACHFF_DUREE), '') AS Duree, a.ACHFF_NOMBRE AS Nombre,
                   a.ACHFF_MONTANT AS Montant, a.ACHFF_HORS_TAXE AS HorsTaxe, ISNULL(RTRIM(a.ACHFF_MONNAIE), '') AS Devise,
                   a.ACHFF_MONTANT_ANTERIEUR AS MontantAnterieur, ISNULL(RTRIM(a.ACHFF_FONCTION_PC), '') AS Fonction, ISNULL(RTRIM(a.ACHFF_ABREGE_ORGANE), '') AS Organe
            FROM v2.AUTRE_CHIFFRE AS a
            JOIN v2.CHIFFRES_PC AS c ON c.CHFPC_ID_CHFFP = a.ACHFF_ID_CHFFP
            LEFT JOIN v2.CODE_CHIFFRE AS cc ON cc.R_CODECHIFFR_VALEUR = a.ACHFF_CODE_CHIFFRE
            WHERE c.CHFPC_ID_{(p.Pc ? "PRCLL" : "PREVE")} = @id ORDER BY a.ACHFF_NUM_ORDRE, a.ACHFF_ID_ACHFF
            """;
        LectureV2.ExigerLecture(sql);
        var liste = new List<AutreChiffre>();
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            liste.Add(new(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), Convert.ToInt16(r["Ordre"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Code"),
                FormeLigne.Texte(r, "Libelle"), r["Logique"] as bool?, FormeLigne.DateDe(r, "DateChiffre"), FormeLigne.Texte(r, "Duree"),
                r["Nombre"] is DBNull ? null : Convert.ToDouble(r["Nombre"], CultureInfo.InvariantCulture),
                r["Montant"] is DBNull ? null : Convert.ToDecimal(r["Montant"], CultureInfo.InvariantCulture), r["HorsTaxe"] as bool?, FormeLigne.Texte(r, "Devise"),
                r["MontantAnterieur"] is DBNull ? null : Convert.ToDecimal(r["MontantAnterieur"], CultureInfo.InvariantCulture),
                FormeLigne.Texte(r, "Fonction"), FormeLigne.Texte(r, "Organe")));
        return liste;
    }

    private static string Montant(decimal? m) => m?.ToString("0.##", Francais) ?? "";
    private static string Oui(bool? b) => b is { } v ? (v ? "oui" : "non") : "";

    /// <summary>Les lignes du tableau de la fiche (le n° d'abord : la ligne cochée le donne).</summary>
    internal static string[][] Lignes(IReadOnlyList<AutreChiffre> liste)
        => [.. liste.Select((a, k) => new[]
        {
            (k + 1).ToString(CultureInfo.InvariantCulture), a.Code, a.Libelle, Oui(a.Logique), FormeLigne.Date(a.Date), a.Duree,
            a.Nombre?.ToString("0.##", Francais) ?? "", Montant(a.Montant), Oui(a.HorsTaxe), a.Devise, Montant(a.MontantAnterieur), a.Fonction, a.Organe,
        })];

    private static IssueGeste Rouge(string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(SectionChiffres, libelle, message)]);

    /// <summary>Ce que le geste écrit, contrôlé AVANT toute écriture ; null (sans refus) sans saisie de la liste.</summary>
    internal static async Task<(Prevu? Prevu, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, ProcedureLue p, IReadOnlyList<AutreChiffre> liste, CancellationToken ct)
    {
        string S(string libelle) => (geste.Valeur(SectionChiffres, libelle) ?? "").Trim();
        if (Champs.All(c => S(c).Length == 0)) return (null, null);
        var numero = S(ChampNumero);
        AutreChiffre? cible = null;
        if (numero.Length > 0)
        {
            if (!int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1 || k > liste.Count)
                return (null, Rouge(ChampNumero, $"« {ChampNumero} » : {p.EnMots} n'a pas d'autre chiffre n° {numero}."));
            cible = liste[k - 1];
        }
        var supprimer = S(ChampSupprimer);
        if (supprimer.Length > 0 && supprimer != "oui") return (null, Rouge(ChampSupprimer, $"« {ChampSupprimer} » : « oui » ou vide ({supprimer})."));
        var avant = new Dictionary<string, string>(StringComparer.Ordinal);
        var apres = new Dictionary<string, string>(StringComparer.Ordinal);
        if (supprimer == "oui")
        {
            if (cible is null) return (null, Rouge(ChampSupprimer, $"« {ChampSupprimer} » : cochez dans le tableau l'autre chiffre à supprimer."));
            if (Champs.Where(c => c != ChampNumero && c != ChampSupprimer).FirstOrDefault(c => S(c).Length > 0) is { } saisi)
                return (null, Rouge(saisi, $"« {saisi} » est saisi alors que l'autre chiffre n° {numero} est supprimé : videz-le, ou décochez « {ChampSupprimer} »."));
            avant["Code"] = cible.Code;
            return (new Prevu(cible, true, new Dictionary<string, object?>(), avant, apres), null);
        }

        // Les valeurs résultantes : celles de la cible, que les saisies remplacent.
        var code = S(ChampCode).ToUpperInvariant();
        if (code.Length == 0 && cible is null)
            return (null, Rouge(ChampCode, $"« {ChampCode} » est obligatoire pour un autre chiffre ajouté (RIG v2 : « Code chiffre », champ obligatoire)."));
        var codeFinal = code.Length > 0 ? code : cible!.Code;
        bool taxeOuAcompte;
        await using (var r = await geste.LireAsync("""
            SELECT CAST(ISNULL(R_CODECHIFFR_UTILISABLE_SAISIE, 0) AS bit), CAST(ISNULL(R_CODECHIFFR_TAXE, 0) AS bit), CAST(ISNULL(R_CODECHIFFR_ACOMPTE, 0) AS bit)
            FROM v2.CODE_CHIFFRE WHERE R_CODECHIFFR_VALEUR = @c
            """, ct, new SqlParameter("@c", codeFinal)))
        {
            if (!await r.ReadAsync(ct)) return (null, Rouge(ChampCode, $"« {codeFinal} » n'est pas un code chiffre de la base du greffe (CODE_CHIFFRE)."));
            if (code.Length > 0 && !r.GetBoolean(0))
                return (null, Rouge(ChampCode, $"« {codeFinal} » n'est plus utilisable en saisie (CODE_CHIFFRE) : choisissez une autre valeur de la liste."));
            taxeOuAcompte = r.GetBoolean(1) || r.GetBoolean(2);
        }

        var valeurs = new Dictionary<string, object?>(StringComparer.Ordinal);
        void Poser(string colonne, string libelle, object? valeur, string avantTexte, string apresTexte)
        {
            valeurs[colonne] = valeur;
            if (cible is not null) avant[libelle] = avantTexte;
            apres[libelle] = apresTexte;
        }
        if (code.Length > 0) Poser("ACHFF_CODE_CHIFFRE", ChampCode, code, cible?.Code ?? "", code);

        bool? Case(string libelle, out IssueGeste? refus)
        {
            refus = null;
            var t = S(libelle).ToLowerInvariant();
            if (t.Length == 0) return null;
            if (t is "oui" or "non") return t == "oui";
            refus = Rouge(libelle, $"« {libelle} » : « oui » ou « non » ({t}).");
            return null;
        }
        if (Case(ChampLogique, out var refusLogique) is { } logique) Poser("ACHFF_LOGIQUE_EXERCICE", ChampLogique, logique, Oui(cible?.Logique), Oui(logique));
        if (refusLogique is not null) return (null, refusLogique);

        DateTime? date = cible?.Date;
        if (S(ChampDate) is { Length: > 0 } texteDate)
        {
            if (!DateTime.TryParseExact(texteDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return (null, Rouge(ChampDate, $"« {ChampDate} » : date illisible ({texteDate})."));
            date = d;
            Poser("ACHFF_DATE", ChampDate, d, FormeLigne.DateFiche(cible?.Date), FormeLigne.DateFiche(d));
        }
        if (S(ChampDuree) is { Length: > 0 } duree)
        {
            if (duree.Length > 2) return (null, Rouge(ChampDuree, $"« {ChampDuree} » : 2 caractères au plus ({duree})."));
            Poser("ACHFF_DUREE", ChampDuree, duree, cible?.Duree ?? "", duree);
        }

        static bool Lire(string texte, out decimal m) => decimal.TryParse(texte.Replace(" ", "").Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out m);
        var nombreSaisi = S(ChampNombre);
        var montantSaisi = S(ChampMontant);
        if (nombreSaisi.Length > 0 && montantSaisi.Length > 0)
            return (null, Rouge(ChampNombre, $"« {ChampNombre} » et « {ChampMontant} » s'excluent (RIG v2 cache l'un quand l'autre est saisi) : saisissez l'un ou l'autre."));
        var monetaires = new[] { ChampHorsTaxe, ChampDevise, ChampMontantAnterieur };
        decimal? montant = cible?.Montant;
        if (nombreSaisi.Length > 0)
        {
            if (!Lire(nombreSaisi, out var n)) return (null, Rouge(ChampNombre, $"« {ChampNombre} » : un nombre est attendu ({nombreSaisi})."));
            if (monetaires.FirstOrDefault(c => S(c).Length > 0) is { } cache)
                return (null, Rouge(cache, $"« {cache} » ne se saisit pas avec un nombre (RIG v2 le cache et le vide) : videz-le."));
            // Le nombre vide le montant, le hors taxe, la devise et le montant antérieur (Reset, :111-115).
            Poser("ACHFF_NOMBRE", ChampNombre, (double)n, cible?.Nombre?.ToString("0.##", Francais) ?? "", n.ToString("0.##", Francais));
            foreach (var (colonne, libelle, actuel) in new[] { ("ACHFF_MONTANT", ChampMontant, Montant(cible?.Montant)), ("ACHFF_HORS_TAXE", ChampHorsTaxe, Oui(cible?.HorsTaxe)),
                                                               ("ACHFF_MONNAIE", ChampDevise, cible?.Devise ?? ""), ("ACHFF_MONTANT_ANTERIEUR", ChampMontantAnterieur, Montant(cible?.MontantAnterieur)) })
                if (cible is null || actuel.Length > 0) Poser(colonne, libelle, null, actuel, "");
            montant = null;
        }
        else
        {
            if (montantSaisi.Length > 0)
            {
                if (!Lire(montantSaisi, out var m)) return (null, Rouge(ChampMontant, $"« {ChampMontant} » : un montant est attendu ({montantSaisi})."));
                montant = m;
                Poser("ACHFF_MONTANT", ChampMontant, m, Montant(cible?.Montant), Montant(m));
                // Le montant vide le nombre (Reset, :125-127).
                if (cible?.Nombre is not null) Poser("ACHFF_NOMBRE", ChampNombre, null, cible.Nombre.Value.ToString("0.##", Francais), "");
            }
            if (Case(ChampHorsTaxe, out var refusHt) is { } ht) Poser("ACHFF_HORS_TAXE", ChampHorsTaxe, ht, Oui(cible?.HorsTaxe), Oui(ht));
            if (refusHt is not null) return (null, refusHt);
            if (S(ChampDevise).ToUpperInvariant() is { Length: > 0 } devise)
            {
                if (devise.Length > 3) return (null, Rouge(ChampDevise, $"« {ChampDevise} » : 3 lettres au plus ({devise})."));
                Poser("ACHFF_MONNAIE", ChampDevise, devise, cible?.Devise ?? "", devise);
            }
            else if (cible is null && await EcrivainProceduresCollectives.DeviseGreffeAsync(geste, ct) is { } deviseGreffe)
                Poser("ACHFF_MONNAIE", ChampDevise, deviseGreffe, "", deviseGreffe);
            if (S(ChampMontantAnterieur) is { Length: > 0 } texteAnterieur)
            {
                if (!Lire(texteAnterieur, out var a)) return (null, Rouge(ChampMontantAnterieur, $"« {ChampMontantAnterieur} » : un montant est attendu ({texteAnterieur})."));
                Poser("ACHFF_MONTANT_ANTERIEUR", ChampMontantAnterieur, a, Montant(cible?.MontantAnterieur), Montant(a));
            }
        }

        // La fonction et l'organe : seulement pour une taxe ou un acompte, et alors obligatoires avec la date et le montant.
        var fonction = S(ChampFonction).ToUpperInvariant();
        var organe = S(ChampOrgane).ToUpperInvariant();
        if (!taxeOuAcompte)
        {
            if (fonction.Length > 0) return (null, Rouge(ChampFonction, $"« {ChampFonction} » ne se saisit que pour un code de taxe ou d'acompte (RIG v2 le cache pour « {codeFinal} »)."));
            if (organe.Length > 0) return (null, Rouge(ChampOrgane, $"« {ChampOrgane} » ne se saisit que pour un code de taxe ou d'acompte (RIG v2 le cache pour « {codeFinal} »)."));
            // Un code qui n'est plus de taxe : la fonction et l'organe cachés gardent leur valeur (RIG v2 ne les vide pas, :79-93).
        }
        else
        {
            var fonctionFinale = fonction.Length > 0 ? fonction : cible?.Fonction ?? "";
            var organeFinal = organe.Length > 0 ? organe : cible?.Organe ?? "";
            if (fonctionFinale.Length == 0) return (null, Rouge(ChampFonction, $"« {ChampFonction} » est obligatoire pour un code de taxe ou d'acompte ({codeFinal})."));
            if (organeFinal.Length == 0) return (null, Rouge(ChampOrgane, $"« {ChampOrgane} » est obligatoire pour un code de taxe ou d'acompte ({codeFinal})."));
            if (date is null) return (null, Rouge(ChampDate, $"« {ChampDate} » est obligatoire pour un code de taxe ou d'acompte ({codeFinal})."));
            if (montant is null) return (null, Rouge(ChampMontant, $"« {ChampMontant} » est obligatoire pour un code de taxe ou d'acompte ({codeFinal})."));
            if (fonction.Length > 0)
            {
                if (fonction.Length > 5 || !await ExisteAsync(geste, "SELECT TOP (1) 1 FROM v2.FONCTION_PC WHERE R_FONCTIONPC_VALEUR = @v", fonction, ct))
                    return (null, Rouge(ChampFonction, $"« {fonction} » n'est pas une fonction de la base du greffe (FONCTION_PC)."));
                Poser("ACHFF_FONCTION_PC", ChampFonction, fonction, cible?.Fonction ?? "", fonction);
            }
            if (organe.Length > 0)
            {
                if (organe.Length > 16 || !await ExisteAsync(geste, "SELECT TOP (1) 1 FROM v2.MANDATAIRE_PC WHERE MNDPC_ABREGE = @v AND MNDPC_ACTIF = 1", organe, ct))
                    return (null, Rouge(ChampOrgane, $"« {organe} » n'est pas l'abrégé d'un mandataire actif de la base du greffe (MANDATAIRE_PC)."));
                Poser("ACHFF_ABREGE_ORGANE", ChampOrgane, organe, cible?.Organe ?? "", organe);
            }
        }

        if (cible is not null && valeurs.Count == 0)
            return (null, IssueGeste.Refuser($"Aucun champ n'est modifié : l'autre chiffre n° {numero} de {p.EnMots} garde ses valeurs."));
        return (new Prevu(cible, false, valeurs, avant, apres), null);
    }

    private static async Task<bool> ExisteAsync(GesteEnCours geste, string sql, string valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct);
    }

    /// <summary>Écrit l'ajout, la modification ou la suppression dans la transaction du geste ; crée d'abord la ligne CHIFFRES_PC s'il n'y en a pas.</summary>
    internal static async Task<(List<TraceGeste> Traces, string Message)> EcrireAsync(GesteEnCours geste, ProcedureLue p, Prevu prevu,
        IReadOnlyList<AutreChiffre> liste, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        if (prevu.Cible is { } cible)
        {
            var rang = liste.ToList().FindIndex(a => a.Id == cible.Id) + 1;
            var objet = $"l'autre chiffre n° {rang} ({cible.Code}) de {p.EnMots}";
            if (prevu.Supprimer)
            {
                await geste.EcrireAsync("DELETE FROM v2.AUTRE_CHIFFRE WHERE ACHFF_ID_ACHFF = @id", ct, new SqlParameter("@id", cible.Id));
                // Les suivants renumérotés 1..n, en deux temps (rang négatif d'abord : l'unicité du rang par ligne de chiffres, ChiffresPc.cs:250-258).
                var restants = liste.Where(a => a.Id != cible.Id).Select((a, k) => (a, Rang: (short)(k + 1))).Where(x => x.a.Ordre != x.Rang).ToList();
                foreach (var (a, nouveau) in restants)
                    await geste.EcrireAsync("UPDATE v2.AUTRE_CHIFFRE SET ACHFF_NUM_ORDRE = @o WHERE ACHFF_ID_ACHFF = @id", ct,
                        new SqlParameter("@o", (short)-nouveau), new SqlParameter("@id", a.Id));
                foreach (var (a, nouveau) in restants)
                    await geste.EcrireAsync("UPDATE v2.AUTRE_CHIFFRE SET ACHFF_NUM_ORDRE = @o WHERE ACHFF_ID_ACHFF = @id", ct,
                        new SqlParameter("@o", nouveau), new SqlParameter("@id", a.Id));
                traces.Add(new("affaire", objet, cible.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                    new Dictionary<string, string>(prevu.Avant, StringComparer.Ordinal), null));
                return (traces, $"autre chiffre n° {rang} supprimé");
            }
            var paires = prevu.Valeurs.ToList();
            await geste.EcrireAsync($"UPDATE v2.AUTRE_CHIFFRE SET {string.Join(", ", paires.Select((kv, i) => $"{kv.Key} = @v{i}"))} WHERE ACHFF_ID_ACHFF = @id", ct,
                [.. paires.Select((kv, i) => new SqlParameter($"@v{i}", kv.Value ?? DBNull.Value)), new SqlParameter("@id", cible.Id)]);
            traces.Add(new("affaire", objet, cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new Dictionary<string, string>(prevu.Avant, StringComparer.Ordinal), new Dictionary<string, string>(prevu.Apres, StringComparer.Ordinal)));
            return (traces, $"autre chiffre n° {rang} modifié");
        }

        // L'ajout : la ligne CHIFFRES_PC d'abord (créée comme l'écrivain la crée), puis l'autre chiffre au rang suivant, sa case « logique exercice » à faux
        // par défaut (AutreChiffre : ACHFF_LOGIQUE_EXERCICE = false à la création, AutreChiffre.cs:53-63).
        var idChiffres = (await ChiffresAsync(geste.Base, geste.Transaction, p, ct))?.Id;
        if (idChiffres is null)
        {
            var valeursChiffres = new Dictionary<string, object?> { [p.Pc ? "CHFPC_ID_PRCLL" : "CHFPC_ID_PREVE"] = p.Id,
                                                                    ["CHFPC_MONNAIE"] = await EcrivainProceduresCollectives.DeviseGreffeAsync(geste, ct) };
            foreach (var c in Chiffres.Where(x => x.Type == TypeChiffre.Case)) valeursChiffres[c.Colonne] = false;
            idChiffres = await geste.InsererAsync("v2.CHIFFRES_PC", "CHFPC_ID_CHFFP", valeursChiffres, ct);
            traces.Add(new("affaire", $"les chiffres économiques de {p.EnMots}", idChiffres.Value.ToString(CultureInfo.InvariantCulture), "a cree", null, null));
        }
        var nouveauRang = (short)(liste.Count + 1);
        var ligne = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["ACHFF_ID_CHFFP"] = idChiffres.Value, ["ACHFF_NUM_ORDRE"] = nouveauRang, ["ACHFF_LOGIQUE_EXERCICE"] = false,
        };
        foreach (var (colonne, valeur) in prevu.Valeurs) ligne[colonne] = valeur;
        var id = await geste.InsererAsync("v2.AUTRE_CHIFFRE", "ACHFF_ID_ACHFF", ligne, ct);
        traces.Add(new("affaire", $"l'autre chiffre n° {nouveauRang} de {p.EnMots}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new Dictionary<string, string>(prevu.Apres, StringComparer.Ordinal)));
        return (traces, $"autre chiffre n° {nouveauRang} ajouté ({prevu.Valeurs["ACHFF_CODE_CHIFFRE"]})");
    }
}
