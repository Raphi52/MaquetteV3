using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La section « Établissements de la PC » de la fiche PROC_MPC (lot 30 du plan-0b5d53ce, 08/12/2026) : la MODIFICATION d'un établissement déjà saisi
/// (ETABLISSEMENT_PC) -- ses dates de début et de fin, son nombre de salariés, son NIC, son enseigne, son sigle, son nom commercial et son activité.
///
/// SOURCE (ancien RIG) : ETP_ETABLISSEMENT_PC / OPE_ETABLISSEMENT_PC.cs (Rig_Etape_Instance\PROCEDURE_COLLECTIVE\Saisie\ETP_ETABLISSEMENT_PC). La règle
/// de contrôle est celle de RIG v2 : la date de fin ne précède pas la date de début (Dates_VerifierSaisie, OPE_ETABLISSEMENT_PC.cs:66-72). La sauvegarde
/// est celle du métier EtablissementPC.Sauve (EtablissementPC.cs:248-257) : elle n'écrit que les colonnes saisies, sans compteur ni date de mise à jour.
///
/// CE QUI EST REPRIS, LIGNE PAR LIGNE : une modification écrit les colonnes qui reçoivent une valeur. Une saisie vide ne touche pas la colonne (RIG v2 :
/// un champ vidé s'efface ; la V3 ne reprend pas l'effacement, une date de fin ne se retire donc pas ici). Un refus (date, nombre, longueur) passe en rouge
/// au champ, sans rien écrire ; RIG v2 tronque silencieusement un texte trop long (TronquageAuto), la V3 le refuse en le disant.
///
/// CE QUI N'EST PAS REPRIS ICI (NON REPRIS nommés, chacun avec sa source RIG v2) :
///   - le TYPE D'ADRESSE, le code NAF, l'origine des fonds, le mode d'exploitation et le code greffe : des listes de référence de RIG v2 (ComboTypeAdresse,
///     ComboCodeNaf, ComboOrigineFonds, ComboModeExploitation, ComboCodeGreffe, OPE_ETABLISSEMENT_PC.cs:77-94) que la V3 ne lit pas encore ;
///   - la case « commercial » (ETBPC_COMMERCIAL, :78) et le numéro de gestion hors ressort (ETBPC_NUM_GESTION_HORS_RESSORT, :85) ;
///   - l'ADRESSE de l'établissement (ETBPC_ID_ADRBS, :83) : elle se choisit dans l'annuaire des adresses, et la copie à la PC par le premier établissement
///     (UpdateAdressePC) ; la V3 ne crée ni ne change d'adresse ;
///   - l'AJOUT d'un établissement (le rang suivant, et son adresse) : il se fait dans RIG v2 ;
///   - les avertissements BODACC sur l'activité du premier établissement (VerifierActivitePC, OPE_ETABLISSEMENT_PC.cs:239-262) : ils ne bloquent pas, la V3 ne les affiche pas ;
///   - un établissement de PRÉVENTION : la fiche de la prévention ne le modifie pas (la V3 refuse le geste au champ, en le disant).
/// </summary>
internal static class EtablissementsPcV2
{
    /// <summary>La section de la fiche, son tableau et ses saisies (lot 30, 08/12/2026).</summary>
    internal const string Section = "Établissements de la PC", ChampEtablissements = "Établissements de la procédure",
                          ChampNumero = "N° de l'établissement à modifier", ChampDebut = "Nouvelle date de début",
                          ChampFin = "Nouvelle date de fin", ChampSalaries = "Nouveau nombre de salariés", ChampNic = "Nouveau NIC",
                          ChampEnseigne = "Nouvelle enseigne", ChampSigle = "Nouveau sigle", ChampNomCommercial = "Nouveau nom commercial",
                          ChampActivite = "Nouvelle activité";

    /// <summary>Les saisies de la section, comme clés « Section › Libellé » (GesteEcran.Cle).</summary>
    internal static readonly string[] Saisies =
    [
        GesteEcran.Cle(Section, ChampNumero), GesteEcran.Cle(Section, ChampDebut), GesteEcran.Cle(Section, ChampFin),
        GesteEcran.Cle(Section, ChampSalaries), GesteEcran.Cle(Section, ChampNic), GesteEcran.Cle(Section, ChampEnseigne),
        GesteEcran.Cle(Section, ChampSigle), GesteEcran.Cle(Section, ChampNomCommercial), GesteEcran.Cle(Section, ChampActivite),
    ];

    /// <summary>Un établissement de la PC : son identifiant, son rang, et les colonnes que la fiche montre et que la V3 modifie.</summary>
    internal sealed record Etablissement(int Id, short? Ordre, string TypeAdresse, DateTime? Debut, DateTime? Fin, int? Salaries, string Nic,
                                         string Enseigne, string Sigle, string NomCommercial, string Activite);

    /// <summary>Une modification : l'établissement visé, son rang (n° dans le tableau), et les colonnes à écrire avec leur valeur avant et après.</summary>
    internal sealed record Modification(Etablissement Cible, int Rang, IReadOnlyList<(string Colonne, string Libelle, object? Valeur)> Colonnes,
                                        IReadOnlyDictionary<string, string> Avant, IReadOnlyDictionary<string, string> Apres);

    /// <summary>Les établissements de la PC, dans l'ordre de leur rang (ETBPC_NUM_ORDRE). Une prévention n'est pas lue ici.</summary>
    internal static async Task<IReadOnlyList<Etablissement>> LireAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var liste = new List<Etablissement>();
        if (!p.Pc) return liste;
        const string sql = """
            SELECT e.ETBPC_ID_ETBPC AS Id, e.ETBPC_NUM_ORDRE AS Ordre, ISNULL(RTRIM(e.ETBPC_TYPE_ADRESSE), '') AS TypeAdresse,
                   e.ETBPC_DATE_DEBUT AS DateDebut, e.ETBPC_DATE_FIN AS DateFin, e.ETBPC_NB_SALARIES AS Salaries,
                   ISNULL(RTRIM(e.ETBPC_NIC), '') AS Nic, ISNULL(RTRIM(e.ETBPC_ENSEIGNE), '') AS Enseigne, ISNULL(RTRIM(e.ETBPC_SIGLE), '') AS Sigle,
                   ISNULL(RTRIM(e.ETBPC_NOM_COMMERCIAL), '') AS NomCommercial, ISNULL(RTRIM(e.ETBPC_ACTIVITE), '') AS Activite
            FROM v2.ETABLISSEMENT_PC AS e
            WHERE e.ETBPC_ID_PRCLL = @id ORDER BY e.ETBPC_NUM_ORDRE, e.ETBPC_ID_ETBPC
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            liste.Add(new(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), r["Ordre"] is short o ? o : null, FormeLigne.Texte(r, "TypeAdresse"),
                FormeLigne.DateDe(r, "DateDebut"), FormeLigne.DateDe(r, "DateFin"), r["Salaries"] is int s ? s : null, FormeLigne.Texte(r, "Nic"),
                FormeLigne.Texte(r, "Enseigne"), FormeLigne.Texte(r, "Sigle"), FormeLigne.Texte(r, "NomCommercial"), FormeLigne.Texte(r, "Activite")));
        return liste;
    }

    /// <summary>Les lignes du tableau de la fiche : n°, type d'adresse, dates, salariés, NIC, enseigne et nom commercial.</summary>
    internal static string[][] Lignes(IReadOnlyList<Etablissement> liste)
        => [.. liste.Select((e, k) => new[]
        {
            (k + 1).ToString(CultureInfo.InvariantCulture), e.TypeAdresse, FormeLigne.Date(e.Debut), FormeLigne.Date(e.Fin),
            e.Salaries?.ToString(CultureInfo.InvariantCulture) ?? "", e.Nic, e.Enseigne, e.NomCommercial,
        })];

    /// <summary>Un refus qui met en rouge le champ « Établissements de la PC › Libellé » et son message.</summary>
    private static IssueGeste Rouge(string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(Section, libelle, message)]);

    /// <summary>
    /// Ce que le geste écrit, contrôlé AVANT toute écriture (un refus n'écrit rien ; le champ fautif passe en rouge). Null (sans refus) si aucune saisie.
    /// Une modification porte sur UN établissement, désigné par son n° (son rang) ; les dates se contrôlent comme RIG v2 (fin après début).
    /// </summary>
    internal static (Modification? Modification, IssueGeste? Refus) Preparer(GesteEnCours geste, ProcedureLue p, IReadOnlyList<Etablissement> liste)
    {
        string Saisie(string libelle) => (geste.Valeur(Section, libelle) ?? "").Trim();
        var numero = Saisie(ChampNumero);
        var autres = new[] { ChampDebut, ChampFin, ChampSalaries, ChampNic, ChampEnseigne, ChampSigle, ChampNomCommercial, ChampActivite }
            .Where(c => Saisie(c).Length > 0).ToList();
        if (numero.Length == 0 && autres.Count == 0) return (null, null);
        if (numero.Length == 0)
            return (null, Rouge(ChampNumero, $"« {ChampNumero} » : indiquez l'établissement à modifier (son n° dans le tableau)."));
        if (!p.Pc)
            return (null, Rouge(ChampNumero, $"« {ChampNumero} » : les établissements de {p.EnMots} ne se modifient pas dans la V3 : faites-le dans RIG v2."));
        if (!int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1 || k > liste.Count)
            return (null, Rouge(ChampNumero, $"« {ChampNumero} » : {p.EnMots} n'a pas d'établissement n° {numero}."));
        var cible = liste[k - 1];
        if (autres.Count == 0)
            return (null, IssueGeste.Refuser($"Aucun champ n'est modifié : l'établissement n° {k} de {p.EnMots} garde ses valeurs."));

        var colonnes = new List<(string Colonne, string Libelle, object? Valeur)>();
        var avant = new Dictionary<string, string>(StringComparer.Ordinal);
        var apres = new Dictionary<string, string>(StringComparer.Ordinal);
        void Ajouter(string colonne, string libelle, object? valeur, string avantTexte, string apresTexte)
        {
            colonnes.Add((colonne, libelle, valeur));
            avant[libelle] = avantTexte;
            apres[libelle] = apresTexte;
        }

        // Les dates, comme RIG v2 : une date lisible, puis la fin ne précède pas le début (la date saisie remplace celle de la fiche).
        DateTime? debut = cible.Debut, fin = cible.Fin;
        var texteDebut = Saisie(ChampDebut);
        if (texteDebut.Length > 0)
        {
            if (!DateTime.TryParseExact(texteDebut, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return (null, Rouge(ChampDebut, $"« {ChampDebut} » : date illisible ({texteDebut})."));
            debut = d;
        }
        var texteFin = Saisie(ChampFin);
        if (texteFin.Length > 0)
        {
            if (!DateTime.TryParseExact(texteFin, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
                return (null, Rouge(ChampFin, $"« {ChampFin} » : date illisible ({texteFin})."));
            fin = f;
        }
        if (debut is { } db && fin is { } df && df < db)
            return (null, Rouge(texteFin.Length > 0 ? ChampFin : ChampDebut,
                "La date de fin est antérieure à la date de début."));
        if (texteDebut.Length > 0) Ajouter("ETBPC_DATE_DEBUT", ChampDebut, debut, FormeLigne.DateFiche(cible.Debut), FormeLigne.DateFiche(debut));
        if (texteFin.Length > 0) Ajouter("ETBPC_DATE_FIN", ChampFin, fin, FormeLigne.DateFiche(cible.Fin), FormeLigne.DateFiche(fin));

        var salaries = Saisie(ChampSalaries);
        if (salaries.Length > 0)
        {
            if (!int.TryParse(salaries, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                return (null, Rouge(ChampSalaries, $"« {ChampSalaries} » : un nombre entier est attendu ({salaries})."));
            Ajouter("ETBPC_NB_SALARIES", ChampSalaries, n, cible.Salaries?.ToString(CultureInfo.InvariantCulture) ?? "", n.ToString(CultureInfo.InvariantCulture));
        }
        // Les textes, chacun dans sa colonne de RIG v2 : un texte plus long que sa colonne passe en rouge, sans écriture (RIG v2 le tronquait).
        foreach (var (libelle, longueurMax, colonne, actuel) in new[]
        {
            (ChampNic, 5, "ETBPC_NIC", cible.Nic), (ChampEnseigne, 512, "ETBPC_ENSEIGNE", cible.Enseigne), (ChampSigle, 128, "ETBPC_SIGLE", cible.Sigle),
            (ChampNomCommercial, 512, "ETBPC_NOM_COMMERCIAL", cible.NomCommercial), (ChampActivite, 8000, "ETBPC_ACTIVITE", cible.Activite),
        })
        {
            var texte = Saisie(libelle);
            if (texte.Length == 0) continue;
            if (texte.Length > longueurMax)
                return (null, Rouge(libelle, $"« {libelle} » : {longueurMax} caractères au plus ({texte.Length} saisis)."));
            Ajouter(colonne, libelle, texte, actuel, texte);
        }

        if (colonnes.Count == 0)
            return (null, IssueGeste.Refuser($"Aucun champ n'est modifié : l'établissement n° {k} de {p.EnMots} garde ses valeurs."));
        return (new Modification(cible, k, colonnes, avant, apres), null);
    }

    /// <summary>Écrit la modification dans la transaction du geste, et rend ses traces et son message.</summary>
    internal static async Task<(List<TraceGeste> Traces, string Message)> EcrireAsync(GesteEnCours geste, ProcedureLue p, Modification m, CancellationToken ct)
    {
        var sets = string.Join(", ", m.Colonnes.Select((c, i) => $"{c.Colonne} = @v{i}"));
        var parametres = m.Colonnes.Select((c, i) => (object)new SqlParameter($"@v{i}", c.Valeur ?? DBNull.Value)).ToList();
        var touchees = await geste.EcrireAsync(
            $"UPDATE v2.ETABLISSEMENT_PC SET {sets} WHERE ETBPC_ID_ETBPC = @id AND ETBPC_ID_PRCLL = @pc", ct,
            [.. parametres.Cast<SqlParameter>(), new SqlParameter("@id", m.Cible.Id), new SqlParameter("@pc", p.Id)]);
        if (touchees != 1) throw new InvalidOperationException($"Établissement {m.Cible.Id} de la PC {p.Id} : {touchees} ligne(s) mise(s) à jour au lieu d'une.");
        var objet = $"l'établissement n° {m.Rang} de {p.EnMots}";
        var traces = new List<TraceGeste>
        {
            new("affaire", objet, m.Cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new Dictionary<string, string>(m.Avant, StringComparer.Ordinal), new Dictionary<string, string>(m.Apres, StringComparer.Ordinal)),
        };
        return (traces, $"établissement n° {m.Rang} modifié");
    }
}
