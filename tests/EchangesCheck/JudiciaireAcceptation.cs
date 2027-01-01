using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Echanges;

// Section « ECHANGES JUDICIAIRES », L'ACCEPTATION D'UN ENROLEMENT (Serveur\Socle\EcransMain\AcceptationEnrolement.cs), lot 17 du plan-9ec7f16d :
//   vingt enrolements ACCEPTES PAR UN AGENT dans RIG v2 depuis 2025, tires au sort. La V3 les accepte depuis le meme flux ; l'affaire, ses parties, son audience,
//   ses notes et sa demande sont comparees a RIG_DEV. L'agent de RIG v2 a pu corriger la saisie avant de valider (« La société » devant un nom, une autre nature, un
//   plaidant ajoute) : chaque champ different est relu ICI dans le flux et les tables de RIG_DEV, sans le code de la V3 ; la V3 doit y porter ce que l'avocat a transmis.
internal static partial class BancJudiciaire
{
    private static async Task AcceptationAsync(Banc b, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Acceptation d'un enrôlement : " + quoi);
        var tires = await Lire(b.Rig, $"SELECT TOP ({Tirage}) RPJCE_ID_RPJCE i, RPJCE_ID_INSTN n, RPJCE_ID_DMND d FROM DEMAT_RPJC_ENR WHERE RPJCE_DATE_CREATION >= '{Depuis}' AND RPJCE_ETAT_TRAITEMENT_RIG = 'A' AND RPJCE_ID_INSTN IS NOT NULL ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), RPJCE_ID_RPJCE))");
        string Liste(string c) => string.Join(",", tires.Select(t => t[c]));
        await PreparerAcceptationAsync(b, Liste("i"), Liste("d"));
        await PreparerSuitesAsync(b, Liste("i"));

        async Task<(bool Fait, string Message)> Accepter(object? id)
        {
            await using var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync();
            var issue = await AcceptationEnrolement.AccepterAsync(MessagesExtelia.Geste(b.Greffe, tx, DateTime.Now, new DistributeurNumeros()), (int)id!, (_, _) => Task.FromResult<IReadOnlyList<AvocatsAcceptation.Assignation>>([]), NullLogger.Instance, default);
            if (issue is IssueGeste.Fait fait) { await tx.CommitAsync(); return (true, fait.Message); }
            await tx.RollbackAsync();
            return (false, ((IssueGeste.Refus)issue).Motif);
        }
        var (acceptes, champs, identiques, exacts) = (0, 0, 0, 0);
        var (refuses, fautes, ecarts) = (new List<string>(), new List<string>(), new Dictionary<string, int>());
        foreach (var t in tires)
        {
            var issue = await Accepter(t["i"]);
            var id = (await Lire(b.Greffe, "SELECT RPJCE_ID_INSTN i FROM jeu.EnrolementRecuV2 WHERE RPJCE_ID_RPJCE = @i AND RPJCE_ETAT_TRAITEMENT_RIG = 'A' AND RPJCE_ETAT = '2'", ("@i", t["i"]))).SingleOrDefault()?["i"];
            if (id is null) { refuses.Add($"{t["i"]} ({issue.Message})"); continue; }
            acceptes++;
            async Task<List<Dictionary<string, object?>>> Deux(SqlConnection cn, string sql, string schema, string appels, object? instance) => await Lire(cn, LiensDuJeu.SurLesVues(sql.Replace("{0}", schema).Replace("{A}", appels)), ("@i", instance), ("@d", t["d"]));
            var memes = true;
            foreach (var sql in new[]
            {
                "SELECT INSTN_CODE_AFFAIRE, INSTN_TYPE_INSTANCE, INSTN_NATURE_AFFAIRE, INSTN_NAT_AFF_PART, INSTN_CODE_ACTE_PROCE, INSTN_DATE_ACTE, INSTN_DELIVRANCE, INSTN_DATE_SAISINE_GREFFE, INSTN_DEMAT_ORIGINE, INSTN_ID_AFFRE, CASE WHEN INSTN_NUM_REP_GENERAL IS NULL THEN 0 ELSE 1 END Repertoire FROM {0}INSTANCE WHERE INSTN_ID_INSTN = @i",
                "SELECT DMND_NOM, DMND_CODE_PROSS, DMND_ETAT_DEMANDE FROM {0}DEMANDE WHERE DMND_ID_DMND = @d",
                "SELECT NTPRC_NUM_ORDRE Note, NTPRC_TEXTE_NOTE FROM {0}NOTE_PROCEDURE WHERE NTPRC_ID_INSTN = @i AND NTPRC_NUM_ORDRE <= 2 ORDER BY NTPRC_NUM_ORDRE",
                "SELECT PRT_QUALIF_PARTIE, PRT_CIVILITE, PRT_DESIGNATION, PRT_SIREN, PRT_DATE_ACTE, PRT_DELIVRANCE, CASE WHEN PRT_ID_ADRBS IS NULL THEN 0 ELSE 1 END Adresse FROM {0}PARTIE WHERE PRT_ID_INSTN = @i AND PRT_NUM_ORDRE = 1 AND PRT_QUALIF_PARTIE IN ('D', 'F') ORDER BY PRT_QUALIF_PARTIE",
                "SELECT PRT_MODE_PRESENTATION Avocat, PRT_ID_MNDTR_POS, PRT_ID_MNDTR_PLAI FROM {0}PARTIE WHERE PRT_ID_INSTN = @i AND PRT_NUM_ORDRE = 1 AND PRT_QUALIF_PARTIE = 'D'",
                "SELECT COUNT(*) NombreDeParties FROM {0}PARTIE WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE IN ('D', 'F')",
                "{A}",
            })
            {
                var v2 = await Deux(b.Rig, sql, "dbo.", "SELECT APPAF_ID_ADNC Audience, APPAF_TYPE_CLASSEMENT Classement FROM dbo.APPEL_AFFAIRE WHERE APPAF_ID_INSTN = @i AND APPAF_NUM_ORDRE = 1", t["n"]);
                XElement? flux = null;
                var v3 = await Deux(b.Greffe, sql, "v2.", "SELECT IdAudience Audience, TypeClassement Classement FROM pcol.AppelAffaire WHERE IdInstance = @i AND NumeroOrdre = 1", id);
                for (var k = 0; k < v2.Count; k++)
                    foreach (var c in v2[k].Keys)
                    {
                        champs++;
                        if (k < v3.Count && Memes(v2[k][c], v3[k][c])) { identiques++; continue; }
                        memes = false;
                        flux ??= XElement.Load(new MemoryStream((byte[])(await Lire(b.Rig, "SELECT RPJCE_FLUX f FROM DEMAT_RPJC_ENR WHERE RPJCE_ID_RPJCE = @i", ("@i", t["i"])))[0]["f"]!));
                        if (k >= v3.Count || !Memes(await TransmisAsync(b, flux, c, v2[k].GetValueOrDefault("PRT_QUALIF_PARTIE") as string ?? "D"), v3[k][c])) fautes.Add($"{t["i"]} {c}");
                        ecarts[c] = ecarts.GetValueOrDefault(c) + 1;
                    }
            }
            if (memes) exacts++;
        }
        Exiger(tires.Count == Tirage && acceptes >= Tirage * 0.9 && identiques >= champs * 0.9, $"{acceptes}/{tires.Count} enrôlements acceptés, {identiques}/{champs} champs comme l'agent les a validés dans RIG v2 ({exacts} affaires sans aucune différence)"
            + (ecarts.Count == 0 ? "" : " ; différences : " + string.Join(", ", ecarts.OrderByDescending(e => e.Value).Select(e => $"{e.Key} ×{e.Value}"))) + (refuses.Count == 0 ? "" : " ; refusés : " + string.Join(" ; ", refuses)));

        Exiger(fautes.Count == 0, $"les {champs - identiques} champs différents sont des corrections de l'agent : la V3 y porte ce que l'avocat a transmis" + (fautes.Count == 0 ? "" : " ; SAUF " + string.Join(", ", fautes)));

        // --- Les refus : deja traite ; une audience introuvable, puis la meme retrouvee ; rien n'est ecrit.
        Exiger((await Accepter(tires[0]["i"])).Message.Contains("vient d'être traité", StringComparison.Ordinal), "un enrôlement déjà accepté ne crée pas une seconde affaire");
        var avant = (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM jeu.InstanceV2"))[0]["n"]!;
        await Lire(b.Greffe, "UPDATE jeu.EnrolementRecuV2 SET RPJCE_ETAT_TRAITEMENT_RIG = NULL WHERE RPJCE_ID_RPJCE = @i; DELETE FROM pcol.Audience;", ("@i", tires[0]["i"]));
        var sans = await Accepter(tires[0]["i"]);
        Exiger(sans.Message.Contains("Aucune audience ne correspond", StringComparison.Ordinal) && (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM jeu.InstanceV2"))[0]["n"]! == avant, "une audience introuvable : refusé, rien n'est écrit");
    }

    /// <summary>Les tables que l'acceptation lit et ecrit, remplies depuis RIG_DEV ; les enrolements et les demandes joues redeviennent « à traiter ».</summary>
    private static async Task PreparerAcceptationAsync(Banc b, string enrolements, string demandes)
    {
        async Task Neuve(string table, string sql) { await Lire(b.Greffe, $"IF OBJECT_ID('v2.{table}') IS NOT NULL DROP TABLE v2.{table}"); await Copier(b, sql, "v2." + table); }
        await Neuve("DEMAT_RPJC_ENR", $"SELECT * FROM dbo.DEMAT_RPJC_ENR WHERE RPJCE_ID_RPJCE IN ({enrolements})");
        await Lire(b.Greffe, "DELETE FROM jeu.DemandeV2");
        await Copier(b, $"SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({demandes})", "jeu.DemandeV2");
        await Neuve("INSTANCE", "SELECT TOP (0) * FROM dbo.INSTANCE");
        await Neuve("PARTIE", "SELECT TOP (0) * FROM dbo.PARTIE");
        await Neuve("NOTE_PROCEDURE", "SELECT TOP (0) * FROM dbo.NOTE_PROCEDURE");
        foreach (var t in new[] { "MANDATAIRE", "CODE_AFFAIRE", "NATURE_AFFAIRE", "DELIVRANCE", "CODE_ACTE_PROCE" }) await Neuve(t, "SELECT * FROM dbo." + t);
        await Lire(b.Greffe, "DELETE FROM pcol.AppelAffaire; DELETE FROM pcol.Audience;");
        await Copier(b, "SELECT AUDNC_ID_ADNC Id, AUDNC_AUDIENCE EstAudience, '' TypeAudience, AUDNC_DATE DateAudience, AUDNC_HEURE Heure FROM dbo.AUDIENCE_CABINET", "pcol.Audience");
        // Les listes du modele cible, aux codes et correspondances de RIG_DEV.
        foreach (var (table, prefixe) in new[] { ("CIVILITE", "R_CIVILITE"), ("TYPE_VOIE", "R_TYPEVOIE"), ("FORME_JURIDIQUE_UTI", "R_FORMEJURID"), ("PAYS", "R_PAYS") })
        {
            var cible = ListeDeCodes.Neuves[table];
            foreach (var l in await Lire(b.Rig, $"SELECT {prefixe}_VALEUR v, {prefixe}_INFOGREFFE i FROM {table} WHERE {prefixe}_VALEUR <> ''"))
                await Lire(b.Greffe, $"IF EXISTS (SELECT 1 FROM {cible} WHERE Code = @v) UPDATE {cible} SET CodeInfogreffe = @i WHERE Code = @v ELSE BEGIN TRY INSERT INTO {cible} (Code, CodeInfogreffe) VALUES (@v, @i) END TRY BEGIN CATCH END CATCH", ("@v", l["v"]), ("@i", l["i"]));
        }
        // Un numéro de répertoire (JGAFF) tient en 10 caractères, un numéro de rôle en 11.
        foreach (var t in (await Lire(b.Greffe, "SELECT DISTINCT R_CODEAFFAIR_TYPE_NUM_ROLE t FROM jeu.TypeAffaireV2 WHERE R_CODEAFFAIR_INFOGREFFE IS NOT NULL AND R_CODEAFFAIR_TYPE_NUM_ROLE <> ''")).Select(l => ((string)l["t"]!).Trim()).Append("JGAFF").Distinct())
            await Lire(b.Greffe, "INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) SELECT @t, y, 'LAQC', 2, LEFT(@t, 1), IIF(@t = 'JGAFF', 4, 5), 1 FROM (VALUES (2024), (2025), (2026), (2027)) a(y)", ("@t", t));
        await Lire(b.Greffe, "UPDATE jeu.EnrolementRecuV2 SET RPJCE_ETAT_TRAITEMENT_RIG = NULL, RPJCE_ETAT = '1', RPJCE_DATE_TRAITEMENT_RIG = NULL, RPJCE_ID_INSTN = NULL; UPDATE jeu.DemandeV2 SET DMND_ETAT_DEMANDE = 'Q', DMND_NUM_INDICATIF = NULL, DMND_LES_NUMEROS = NULL, DMND_DATE_VALIDATION = NULL");
    }

    /// <summary>Ce que l'avocat a transmis pour une colonne, traduit par les tables de RIG_DEV ; une colonne imprevue rend une valeur qui n'egale rien.</summary>
    private static async Task<object?> TransmisAsync(Banc b, XElement flux, string colonne, string qualifiant)
    {
        var (cote, adresse) = qualifiant == "F" ? ("defendeur", "adresseDefendeur") : ("demandeur", "adresseDemandeur");
        var partie = flux.Element(cote)!;
        var personne = partie.Element(cote + "PersonneMorale") ?? partie.Element(cote + "PersonnePhysique")!;
        async Task<object?> Ref(string choix, string table, string liste, string? code, string ordre)
            => (await Lire(b.Rig, $"SELECT TOP (1) {choix} v FROM {table} WHERE ';' + {liste} + ';' LIKE '%;' + @c + ';%' ORDER BY {ordre}", ("@c", code))).SingleOrDefault()?["v"];
        Task<object?> Affaire(string choix) => Ref(choix, "CODE_AFFAIRE", "R_CODEAFFAIR_INFOGREFFE", flux.Element("assignation")!.Element("codeTypeAssignation")!.Value, "R_CODEAFFAIR_VALEUR");
        var avocats = flux.Element("demandeur")!.Elements("avocatDemandeur").ToList();
        async Task<object?> Avocat(XElement? a) => a is null ? null
            : (await Lire(b.Rig, "SELECT MAX(MNDTR_ID_MNDTR) v FROM MANDATAIRE WHERE MNDTR_ABREGE IS NOT NULL AND MNDTR_ACTIF = 1 AND MNDTR_NUMERO_CNBF = @c", ("@c", a.Descendants("numeroCnbf").First().Value)))[0]["v"];
        bool Plaidant(XElement a) => avocats.Count > 1 && a.Element("qualiteAvocat")!.Value == "1";
        bool SansPostulant() => avocats.Count > 1 && avocats.All(Plaidant);
        async Task<List<object>> Connus() { var connus = new List<object>(); foreach (var a in avocats) if (await Avocat(a) is { } m) connus.Add(m); return connus; }
        return colonne switch
        {
            "PRT_DESIGNATION" => personne.Element("denomination")?.Value ?? $"{personne.Element("nom")!.Value} {personne.Element("prenom")!.Value}",
            "PRT_SIREN" => personne.Element("numeroSiren")?.Value,
            "NombreDeParties" => flux.Elements("demandeur").Count() + flux.Elements("defendeur").Count(),
            "INSTN_CODE_AFFAIRE" => await Affaire("R_CODEAFFAIR_VALEUR"),
            "INSTN_TYPE_INSTANCE" => await Affaire("R_CODEAFFAIR_TYPE_INSTANCE"),
            "INSTN_NATURE_AFFAIRE" => await Ref("R_NATUREAFFA_VALEUR", "NATURE_AFFAIRE", "R_NATUREAFFA_ISO", flux.Element("assignation")!.Element("codeNatureContentieux")!.Value, "R_NATUREAFFA_UTILISABLE_SAISIE DESC, R_NATUREAFFA_VALEUR"),
            // Deux plaidants sans postulant (anomalie de RIG v2, que l'agent leve) : le dernier est le postulant, l'autre reste plaidant s'il est quelqu'un d'autre.
            "PRT_ID_MNDTR_PLAI" => SansPostulant() ? (await Connus()).Distinct().SkipLast(1).LastOrDefault() : await Avocat(avocats.LastOrDefault(Plaidant)),
            "PRT_ID_MNDTR_POS" => SansPostulant() ? (await Connus()).LastOrDefault() : await Avocat(avocats.LastOrDefault(a => !Plaidant(a))),
            // Une adresse etrangere n'est pas reprise (« Adresse non recuperee » dans RIG v2) : l'agent la saisit.
            "Adresse" => partie.Element(adresse)?.Element("codePays")?.Value is null or "FRA" or "FR" ? 1 : 0,
            _ => "colonne imprévue : " + colonne,
        };
    }
}
