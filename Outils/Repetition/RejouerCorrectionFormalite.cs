using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.FormaliteCorrigeeV2;
using FC = RigV3.Serveur.Socle.EcransGeneres.FormaliteCorrigeeV2;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE CORRECTION DE FORMALITE (XACTION) DE RIG v2 DANS LA V3 (lot 2 du plan-30d57fd7, 23/12/2026).
///
/// RIG v2 ne garde pas l'ancienne valeur d'un champ corrige : l'avant exact ne se retrouve pas. L'outil prend donc la formalite telle que RIG v2 l'a LAISSEE, y ALTERE dans la V3 tout
/// champ que l'ecran sait corriger (colonnes d'une ligne, lignes des grilles, adresses de l'annonce), remet l'annonce dans l'etat ou elle se corrige, enregistre par l'ecran les
/// valeurs de RIG v2, et compare TOUTES les colonnes de la demande corrigee, de l'action, de l'inscription, du passage CFE, des evenements, des mentions, de l'annonce et du depot, puis
/// la trace : sa demande, son arrivee, ses editions. Une annonce rectificative ou d'annulation nee du passage est retiree de l'action, puis refaite par « Publier ensuite ».
/// NON REJOUE, COMPTE COMME UN ECART : une formalite supprimee (RIG v2 n'en a plus rien a reposer).
/// PAS COMPARE : ce que l'envoi, la parution et l'impression ont ecrit APRES le passage (PoseesParLEnvoi) ; les identifiants et les numeros neufs.
/// Le jeu est remis en etat a la fin, meme apres un refus.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Ce que l'envoi au BODACC, la parution, la facture et l'impression ecrivent, jamais la correction (ULT d'EDIBODACC ; service d'edition).</summary>
    private static readonly string[] PoseesParLEnvoi =
    [
        "BDCCR_ETAT_BODACC", "BDCCR_DATE_ENVOI", "BDCCR_DATE_ENVOI_TE", "BDCCR_ETAT_ELECT", "BDCCR_NUM_BORDEREAU", "BDCCR_ID_BRDRC", "BDCCR_DATE_PUBLICITE", "BDCCR_NUM_PARUTION", "BDCCR_NUMERO_ANNONCE", "BDCCR_NUM_FACTURE", "BDCCR_DATE_FACTURE", "BDCCR_MONTANT_FACTURE",
        "BDCCR_DEVISE_FACTURE", "BDCCR_FLUX_XML", "BDCCR_DATE_CREA_XML", "BDCCR_ETAT_XML", "BDCCR_IDENTIFIANT_CLIENT", "BDCCR_URL_ANNONCE", "BDCCR_MOTIF_REJET_BODACC_1", "BDCCR_MOTIF_REJET_BODACC_2",
        "BDCCR_INFOG_ETAT", "BDCCR_INFOG_DATE_ENVOI", "BDCCR_INFOG_DATE_RETOUR", "BDCCR_INFOG_MOTIF_REJET", "BDCCR_NUM_AP", "BDCCR_ID_BDCRC",
        "LGEDT_ID_LGEDT", "LGEDT_ID_INFDS", "LGEDT_ID_DMND", "LGEDT_DATE_EDT", "LGEDT_DATE_ARCHIVAGE", "LGEDT_ETAT", "LGEDT_ETAT_EDT", "LGEDT_ETAT_TRS", "LGEDT_DESTINATION_PHYSIQUE",
    ];

    /// <summary>Rejoue la correction <paramref name="idPassage"/> ; les memes codes que <see cref="CorrectionAsync"/>.</summary>
    internal static async Task<int> CorrectionFormaliteAsync(int idPassage, string adresse, string fichier, TextWriter sortie, string? source = null)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source) is not { } bases) return 2;
        await using var v2 = bases.V2;
        await using var v3 = bases.V3;
        var x = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'XACTION' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idPassage))).SingleOrDefault();
        if (x?["DMND_ID_AUTRE"] is not int id) { sortie.WriteLine($"XACTION {idPassage} : pas une correction validee qui designe une demande."); return 2; }
        var apres = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", id))).SingleOrDefault();
        var titre = $"XACTION {idPassage} sur {id} ({(apres is null ? "?" : T(apres, "DMND_CODE_PROSS"))})";
        if (T(x, "DMND_NOM").Contains(" - Suppression ", StringComparison.Ordinal)) { sortie.WriteLine($"{titre} : une suppression, RIG v2 n'a plus rien a reposer."); return 2; }
        if (apres is null || await FC.LireAsync(v3, null, id, default) is not { } f) { sortie.WriteLine($"{titre} : la formalite n'est pas dans ce jeu, ou n'a plus d'action."); return 2; }
        var (debut, fin) = (Instant(x["DMND_DATE_CREATION"]).AddSeconds(-2), Instant(x["DMND_DATE_VALIDATION"]).AddSeconds(5));
        var idAction = f.Cle(TAction)!.Value;
        var freres = (await LireAsync(v2, "SELECT DMND_ID_DMND, DMND_DATE_VALIDATION FROM dbo.DEMANDE WHERE DMND_ID_AUTRE = @d AND DMND_CODE_PROSS = 'XACTION' AND DMND_ETAT_DEMANDE = 'V' ORDER BY DMND_DATE_VALIDATION", ("@d", id)))
            .Select(r => Instant(r["DMND_DATE_VALIDATION"])).ToList();

        // L'ANNONCE VIVANTE AU PASSAGE : la plus ancienne de la chaine qui n'etait pas encore partie, ou la derniere.
        var chaine = new List<Dictionary<string, object?>>();
        for (var cle = f.Cle(TBodacc); cle is not null; cle = chaine[0]["BDCCR_ID_PREC_BOD"] as int?)
            if ((await LireAsync(v2, "SELECT * FROM dbo.BODACC WHERE BDCCR_ID_BDCRC = @b", ("@b", cle))).SingleOrDefault() is { } maillon) chaine.Insert(0, maillon);
            else break;
        static DateTime? Partie(Dictionary<string, object?> b) => b["BDCCR_DATE_ENVOI"] as DateTime?;
        var annonceV2 = chaine.FirstOrDefault(b => Partie(b) is not { } p || p >= fin.Date) ?? chaine.LastOrDefault();
        var rang = annonceV2 is null ? -1 : chaine.IndexOf(annonceV2);
        // Nee de ce passage : rectificative, et aucune autre correction depuis le depart de la precedente.
        var suite = rang > 0 && Partie(chaine[rang - 1]) is { } depart && !freres.Any(q => q > depart && q < debut) ? T(annonceV2!, "BDCCR_TYPE_ANNONCE") switch { Rectification => Rectificatif, Suppressive => Annulation, _ => "" } : "";
        var idAnnonce = annonceV2?["BDCCR_ID_BDCRC"] as int?;
        var visee = suite.Length > 0 ? chaine[rang - 1]["BDCCR_ID_BDCRC"] as int? : idAnnonce;
        // Le jeu ne copie que le texte de l'annonce que porte l'action : celui de la precedente, qu'un rectificatif recopie, vient de RIG_DEV.
        if (suite.Length > 0 && (await LireAsync(v3, "SELECT BDCRCX_ID_BDCRCX FROM v2.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = @b", ("@b", visee))).Count == 0)
        {
            await CopierAsync(v2, v3, "BODACC_RCS_XML", "BDCRCX_ID_BDCRC = @k", visee);
            await CopierAsync(v2, v3, "BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCX IN (SELECT BDCRCX_ID_BDCRCX FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = @k)", visee);
        }
        async Task Pointer(int? annonce)
        {
            if (annonce is not null) await ExecuterSqlAsync(v3, "UPDATE rcs.Action SET IdAnnonceBodacc = @b WHERE Id = @a", ("@b", annonce), ("@a", idAction));
        }
        var annonceDuJeu = f.Cle(TBodacc);
        if (idAnnonce is not null && (await LireAsync(v3, "SELECT BDCCR_ID_BDCRC FROM v2.BODACC WHERE BDCCR_ID_BDCRC IN (@a, @b)", ("@a", idAnnonce), ("@b", visee))).Count < (idAnnonce == visee ? 1 : 2))
        { sortie.WriteLine($"{titre} : l'annonce du passage n'est pas dans ce jeu."); return 2; }
        var remises = new List<(string Table, string Cle, object? Id, string Colonne, object? Valeur)>();
        var (alteres, intouches) = (0, new List<string>());
        async Task Alterer(string table, string cle, object? idLigne, string colonne, object? avant, object? altere)
        {
            try { await ExecuterSqlAsync(v3, $"UPDATE {table} SET {colonne} = @v WHERE {cle} = @id", ("@v", altere), ("@id", idLigne)); }
            catch (SqlException) { intouches.Add($"{table}.{colonne}"); return; } // une contrainte de la base refuse la valeur alteree : ce champ garde la sienne, dit en sortie.
            remises.Add((table, cle, idLigne, colonne, avant));
            alteres++;
        }
        static object? Autre(Genre genre, object? v) => genre switch
        {
            Genre.Case => v is not true, Genre.Date => v is DateTime d ? d.AddDays(1) : new DateTime(2000, 1, 1), Genre.Montant => v is null ? 1m : Convert.ToDecimal(v, CultureInfo.InvariantCulture) + 1,
            _ => v is null || Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim().Length == 0 ? "9" : null,
        };
        try
        {
            // La saisie : ce que RIG v2 a laisse, lu avant d'alterer. L'annonce lue est celle du passage.
            await Pointer(idAnnonce);
            f = (await FC.LireAsync(v3, null, id, default))!;
            var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
            void Poser(string section, string champ, string valeur) => valeurs[GesteEcran.Cle(section, champ)] = valeur;
            foreach (var c in Champs.Where(c => !c.Lecture && f.Tables.ContainsKey(c.Table))) Poser(c.Section, c.Libelle, FC.Forme(c.Genre, f.Valeur(c.Table, c.Colonne)));
            foreach (var (prefixe, _) in Adresses.Where(_ => f.Tables.ContainsKey(TTexte)))
            {
                var a = f.Adresses.GetValueOrDefault(prefixe, ("", "", ""));
                Poser(Texte, FC.Voie(prefixe), a.Item1);
                Poser(Texte, CodePostal(prefixe), a.Item2);
                Poser(Texte, Commune(prefixe), a.Item3);
            }
            Poser(Evenements, ListeEvenements, FC.Grille(f.Evenements, "Id", ColonnesEvenements));
            Poser(Mentions, ListeMentions, FC.Grille(f.Mentions, "Id", ColonnesMentions));
            // Un rectificatif part de l'annonce d'avant : ses personnes citees sont a elle, sans les identifiants de la neuve.
            if (f.Tables.ContainsKey(TTexte) && suite.Length == 0) Poser(Texte, ListeParties, FC.Grille(f.Parties, "BDCRCXD_ID_BDCRCXD", ColonnesParties));
            var sessionDe = f.Texte(TBodacc, "BDCCR_ETAT_BODACC");
            var parties = f.Parties;
            var texteDuPassage = f.Cle(TTexte);
            if (suite.Length > 0)
            {
                Poser(Annonce, Suite, suite);
                await Pointer(visee);
                f = (await FC.LireAsync(v3, null, id, default))!;
                if (!f.Tables.ContainsKey(TTexte)) foreach (var c in valeurs.Keys.Where(c => c.StartsWith(Texte + " › ", StringComparison.Ordinal)).ToList()) valeurs.Remove(c);
                if (f.Etat != Publie) { remises.Add((TBodacc, Cles[TBodacc], visee, "BDCCR_ETAT_BODACC", f.Etat)); await ExecuterSqlAsync(v3, "UPDATE v2.BODACC SET BDCCR_ETAT_BODACC = '5' WHERE BDCCR_ID_BDCRC = @b", ("@b", visee)); }
                if (suite == Rectificatif && f.Tables.ContainsKey(TTexte))
                    Poser(Texte, ListeParties, FC.Grille(parties.Select(p => new Dictionary<string, object?>(p) { ["BDCRCXD_ID_BDCRCXD"] = null }), "BDCRCXD_ID_BDCRCXD", ColonnesParties));
            }

            // L'AVANT : chaque champ modifiable altere.
            var actes = f.Cle(TDepot) is { } dep ? await LireAsync(v3, "SELECT Id, EtatInpi, EtatInpiDonnees FROM rcs.ActeDepose WHERE IdDepot = @d", ("@d", dep)) : [];
            var inpiLibre = f.Texte(TPassage, "PSSGC_CFE") != "J" && actes.All(a => T(a, "EtatInpi") is "" or "0" or "1" && T(a, "EtatInpiDonnees") is "" or "0" or "1");
            foreach (var c in Champs.Where(c => !c.Lecture && f.Tables.ContainsKey(c.Table) && (suite.Length == 0 || c.Table is not (TBodacc or TTexte))))
            {
                if (c.Colonne == "EstEnvoyeInpi" && !inpiLibre) { intouches.Add("rcs.Depot.EstEnvoyeInpi"); continue; }
                var avant = f.Valeur(c.Table, c.Colonne);
                // L'ecran saisit un jour, comme RIG v2 : un instant ne se resaisit pas a l'identique, il ne s'altere donc pas.
                if (c.Genre == Genre.Date && avant is DateTime { TimeOfDay.Ticks: > 0 }) { intouches.Add($"{c.Table}.{c.Colonne} (un instant)"); continue; }
                await Alterer(c.Table, Cles[c.Table], f.Cle(c.Table), c.Colonne, avant, c.Requis && c.Genre == Genre.Texte ? "9" : Autre(c.Genre, avant));
                if (c.Colonne == "EstEnvoyeInpi")
                    foreach (var a in actes.Where(a => T(a, "EtatInpi") == (avant is true ? "0" : "1")))
                        foreach (var e in new[] { "EtatInpi", "EtatInpiDonnees" }) await Alterer("rcs.ActeDepose", "Id", a["Id"], e, a[e], avant is true ? "1" : "0");
            }
            if (suite.Length == 0 && f.Tables.ContainsKey(TTexte))
                foreach (var (_, colonne) in Adresses.Where(a => f.Adresses.ContainsKey(a.Prefixe))) await Alterer(TTexte, Cles[TTexte], f.Cle(TTexte), colonne, f.Valeur(TTexte, colonne), null);
            foreach (var (table, cle, lignes, colonnes) in new[]
                     { ("rcs.EvenementRegistre", "Id", f.Evenements, ColonnesEvenements), ("rcs.Mention", "Id", f.Mentions, ColonnesMentions), ("v2.BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCXD", suite.Length > 0 ? [] : f.Parties, ColonnesParties) })
                foreach (var ligne in lignes)
                    foreach (var c in colonnes.Where(c => !c.Requis))
                        await Alterer(table, cle, ligne[cle], c.Nom, ligne[c.Nom], c.Nom == "Ordre" ? Convert.ToInt32(ligne[c.Nom] ?? 0, CultureInfo.InvariantCulture) + 50 : Autre(c.Genre, ligne[c.Nom]));
            // Une societe renommee DEPUIS le passage : la demande de depot corrigee porte son nom d'alors (la demande DAS prend la denomination du dossier).
            if (T(apres, "DMND_CODE_PROSS") == "DAS" && T(apres, "DMND_NOM") is { Length: > 0 } nomDAlors && f.Valeur(TAction, "IdDossier") is { } dossier
                && (await LireAsync(v3, "SELECT i.Id, i.Denomination FROM rcs.Dossier AS d JOIN rcs.Identite AS i ON i.Id = d.IdIdentite WHERE d.Id = @d AND i.Denomination IS NOT NULL AND i.Patronyme IS NULL", ("@d", dossier))).SingleOrDefault() is { } identite
                && T(identite, "Denomination") != nomDAlors)
            {
                await Alterer("rcs.Identite", "Id", identite["Id"], "Denomination", identite["Denomination"], nomDAlors);
                titre += ", société renommée depuis";
            }
            // Une personne dont l'identite a change DEPUIS : l'annonce D'ORIGINE, composee de l'identite, porte ses prenoms d'alors (un rectificatif, lui, est ressaisi).
            var texteDAlors = T(chaine.Count == 0 ? [] : (await LireAsync(v2, "SELECT TOP (1) BDCRCX_PRENOMS_ETAT_CIVIL FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = @b ORDER BY BDCRCX_ID_BDCRCX", ("@b", chaine[0]["BDCCR_ID_BDCRC"]))).SingleOrDefault() ?? [], "BDCRCX_PRENOMS_ETAT_CIVIL");
            if (texteDAlors.Length > 0 && f.Valeur(TAction, "IdDossier") is { } sien
                && (await LireAsync(v3, "SELECT i.Id, i.Prenom FROM rcs.Dossier AS d JOIN rcs.Identite AS i ON i.Id = d.IdIdentite WHERE d.Id = @d AND i.Patronyme IS NOT NULL", ("@d", sien))).SingleOrDefault() is { } personne
                && T(personne, "Prenom") != texteDAlors)
            {
                await Alterer("rcs.Identite", "Id", personne["Id"], "Prenom", personne["Prenom"], texteDAlors);
                titre += ", identité modifiée depuis";
            }
            // L'annonce se corrige avant de partir ; suspendue ou renvoyee, elle l'a ete par ce geste.
            if (suite.Length == 0 && f.Tables.ContainsKey(TBodacc))
            {
                await Alterer(TBodacc, Cles[TBodacc], idAnnonce, "BDCCR_ETAT_BODACC", f.Valeur(TBodacc, "BDCCR_ETAT_BODACC"), sessionDe == ApresSuspension ? Suspendu : AEnvoyer);
                if (sessionDe == Suspendu) Poser(Annonce, Envoi, Suspendre);
                if (sessionDe == ApresSuspension) Poser(Annonce, Envoi, Renvoyer);
            }
            if (f.Cle(TPassage) is { } cfe) await Alterer(TPassage, Cles[TPassage], cfe, "PSSGC_DATE_MAJ", f.Valeur(TPassage, "PSSGC_DATE_MAJ"), new DateTime(2000, 1, 1));

            // LE GESTE.
            using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
            http.DefaultRequestHeaders.Add("X-RigV3-Compte", bases.Compte);
            var maintenant = DateTime.Now;
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var reponse = await http.PostAsJsonAsync($"/ecrans-generes/{bases.Greffe}/PROC_XACTION/gestes", new GesteEcran(TypeGeste.Enregistrer, [id.ToString(CultureInfo.InvariantCulture)], valeurs), json);
            if (!reponse.IsSuccessStatusCode) { sortie.WriteLine($"{titre} : REFUSEE par la V3 ({(int)reponse.StatusCode}, {await reponse.Content.ReadAsStringAsync()})"); return 1; }

            // LA COMPARAISON.
            var ecarts = new List<string>();
            var derniere = freres.LastOrDefault(debut);
            async Task<string> Forme2(bool deV2, string colonne, object? valeur)
            {
                if (colonne == "PSSGC_DATE_MAJ" && valeur is DateTime maj) return deV2 ? freres.Any(q => q.Date == maj.Date) ? Passage : maj.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : maj.Date == maintenant.Date ? Passage : maj.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                // RIG v2 ferme la session apres la validation, le meme jour : quelques secondes ou minutes plus tard.
                if (colonne == "LRPGN_HEURE_FIN" && valeur is DateTime f && f >= debut && f.Date == debut.Date && deV2) return Passage;
                if (valeur is DateTime t) return (deV2 ? t >= debut && t <= fin : Math.Abs((t - maintenant).TotalMinutes) < 10) ? Passage : t.ToString("s", CultureInfo.InvariantCulture);
                if (colonne.EndsWith("ID_UTLST", StringComparison.Ordinal) && deV2 && Equals(valeur, x["DMND_ID_UTLST"])) return SonAgent;
                if (colonne == "DMND_NOM_UTILISATEUR") return deV2 && Equals(valeur, x["DMND_NOM_UTILISATEUR"]) || !deV2 && Convert.ToString(valeur, CultureInfo.InvariantCulture)!.Contains("/" + bases.Compte, StringComparison.OrdinalIgnoreCase) ? SonPoste : Convert.ToString(valeur, CultureInfo.InvariantCulture)!.Trim();
                return colonne.Contains("ID_ADRBS", StringComparison.Ordinal) ? await NormaliserAsync(deV2 ? v2 : v3, deV2 ? "dbo" : "rcs", colonne, valeur, default)
                    : valeur switch { null or false => "", true => "1", decimal or double or float => Convert.ToDecimal(valeur, CultureInfo.InvariantCulture).ToString("0.####", CultureInfo.InvariantCulture),
                        _ => Convert.ToString(valeur, CultureInfo.InvariantCulture)!.Trim().ReplaceLineEndings("\n") is var s && s != "0" ? s : "" };
            }
            var moi = (await LireAsync(v3, "SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ("@c", bases.Compte))).Single()["IdV2"];
            async Task Comparer(string table, List<Dictionary<string, object?>> a, List<Dictionary<string, object?>> b, params string[] ignorees)
            {
                if (a.Count != b.Count) { ecarts.Add($"{table} : {a.Count} ligne(s) en V2, {b.Count} en V3"); return; }
                for (var i = 0; i < a.Count; i++)
                    foreach (var c in a[i].Keys.Where(c => b[i].ContainsKey(c) && !ignorees.Contains(c) && !PoseesParLEnvoi.Contains(c)))
                    {
                        if (Equals(a[i][c], b[i][c]) && a[i][c] is not DateTime) continue;
                        var (p, q) = (await Forme2(true, c, a[i][c]), c.EndsWith("ID_UTLST", StringComparison.Ordinal) && Equals(Convert.ToString(b[i][c], CultureInfo.InvariantCulture), Convert.ToString(moi, CultureInfo.InvariantCulture)) ? SonAgent : await Forme2(false, c, b[i][c]));
                        if (p != q) ecarts.Add($"{table}.{c} : V2 « {p} », V3 « {q} »");
                    }
            }
            Task<List<Dictionary<string, object?>>> V2(string table, string filtre, object? cle, string ordre) => LireAsync(v2, $"SELECT * FROM dbo.{table} WHERE {filtre} ORDER BY {ordre}", ("@k", cle));
            Task<List<Dictionary<string, object?>>> V3(string table, string filtre, object? cle, string ordre) => LireAsync(v3, $"SELECT * FROM {Cote(table)} WHERE {filtre} ORDER BY {ordre}", ("@k", cle));
            async Task Table(string table, string filtre, object? cle, string ordre, params string[] ignorees) => await Comparer(table, await V2(table, filtre, cle, ordre), await V3(table, filtre, cle, ordre), ignorees);
            await Table("DEMANDE", "DMND_ID_DMND = @k", id, "DMND_ID_DMND");
            await Table("ACTION_RCS", "ACTRC_ID_ACTRC = @k", idAction, "ACTRC_ID_ACTRC", "ACTRC_ID_BDCRC");
            await Table("INSCRIPTION_RCS", "INSRC_ID_INSRC = @k", f.Cle(TInscription), "INSRC_ID_INSRC");
            await Table("PASSAGE_CFE", "PSSGC_ID_PSSCF = @k", f.Cle(TPassage), "PSSGC_ID_PSSCF");
            await Table("EVENEMENT_RCS", "EVNRC_ID_ACTRC = @k", idAction, "EVNRC_ID_EVNRC");
            await Table("MENTION_OBSERVATION", "MNTOB_ID_ACTRC = @k", idAction, "MNTOB_ID_MNOBS", "MNTOB_ID_OBSRC", "OBSRC_TEXTE_MENTION");
            await Comparer("OBSERVATION_RCS", await LireAsync(v2, "SELECT OBSRC_TEXTE_MENTION FROM dbo.MENTION_OBSERVATION LEFT JOIN dbo.OBSERVATION_RCS ON OBSRC_ID_OBSRC = MNTOB_ID_OBSRC WHERE MNTOB_ID_ACTRC = @k ORDER BY MNTOB_ID_MNOBS", ("@k", idAction)),
                await LireAsync(v3, "SELECT Texte AS OBSRC_TEXTE_MENTION FROM rcs.Mention WHERE IdAction = @k ORDER BY Id", ("@k", idAction)));
            await Table("DEPOT_RCS", "DPTRC_ID_DPTRC = @k", f.Cle(TDepot), "DPTRC_ID_DPTRC");
            if (f.Cle(TDepot) is not null && inpiLibre) await Table("ACTE_DEPOSE", "ACTDP_ID_DPTRC = @k", f.Cle(TDepot), "ACTDP_ID_ACDPS");
            var annonceV3 = (await LireAsync(v3, "SELECT IdAnnonceBodacc FROM rcs.Action WHERE Id = @a", ("@a", idAction))).Single()["IdAnnonceBodacc"];
            if (suite.Length > 0 && Equals(annonceV3, visee)) ecarts.Add("BODACC : aucune annonce neuve");
            if (idAnnonce is not null)
            {
                const string texte = "BDCRCX_ID_BDCRC = @k", citees = "BDCRCXD_ID_BDCRCX IN (SELECT BDCRCX_ID_BDCRCX FROM {0}.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = @k)";
                string[] neufs = suite.Length > 0 ? ["BDCRCX_ID_BDCRCX", "BDCRCX_ID_BDCRC", "BDCRCXD_ID_BDCRCXD", "BDCRCXD_ID_BDCRCX"] : [];
                await Comparer("BODACC", await V2("BODACC", "BDCCR_ID_BDCRC = @k", idAnnonce, "BDCCR_ID_BDCRC"), await V3("BODACC", "BDCCR_ID_BDCRC = @k", annonceV3, "BDCCR_ID_BDCRC"), neufs);
                await Comparer("BODACC_RCS_XML", await V2("BODACC_RCS_XML", texte, idAnnonce, "BDCRCX_ID_BDCRCX"), await V3("BODACC_RCS_XML", texte, annonceV3, "BDCRCX_ID_BDCRCX"), neufs);
                await Comparer("BODACC_RCS_XML_DET", await V2("BODACC_RCS_XML_DET", string.Format(CultureInfo.InvariantCulture, citees, "dbo"), idAnnonce, "BDCRCXD_ID_BDCRCXD"),
                    await V3("BODACC_RCS_XML_DET", string.Format(CultureInfo.InvariantCulture, citees, "v2"), annonceV3, "BDCRCXD_ID_BDCRCXD"), neufs);
                var etat = (await V3("BODACC", "BDCCR_ID_BDCRC = @k", annonceV3, "BDCCR_ID_BDCRC")).Single()["BDCCR_ETAT_BODACC"];
                var attendu = suite.Length > 0 || sessionDe == ApresSuspension ? ApresSuspension : sessionDe == Suspendu ? Suspendu : AEnvoyer;
                if (T(new() { ["e"] = etat }, "e") != attendu) ecarts.Add($"BODACC.BDCCR_ETAT_BODACC : attendu « {attendu} », V3 « {etat} »");
            }
            var trace = (await LireAsync(v3, "SELECT TOP (1) * FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'XACTION' AND DMND_ID_AUTRE = @d ORDER BY DMND_ID_DMND DESC", ("@d", id))).Single();
            await Comparer("trace DEMANDE", [x], [trace], "DMND_ID_DMND", "DMND_NUM_DEMANDE", "DMND_ID_ARRV", "DMND_ID_AFFRE");
            await Comparer("trace LIGNE_RAPP_GENE", (await V2("LIGNE_RAPP_GENE", "LRPGN_ID_DMND = @k", idPassage, "LRPGN_ID_LRPGN")).Select(SansPoste).ToList(), (await V3("LIGNE_RAPP_GENE", "LRPGN_ID_DMND = @k", trace["DMND_ID_DMND"], "LRPGN_ID_LRPGN")).Select(SansPoste).ToList(),
                "LRPGN_ID_LRPGN", "LRPGN_ID_DMND", "LRPGN_DATE_EFFECTIVE");
            await Comparer("trace ARRIVEE", await V2("ARRIVEE", "ARRV_ID_ARRV = @k", x["DMND_ID_ARRV"], "ARRV_ID_ARRV"), await V3("ARRIVEE", "ARRV_ID_ARRV = @k", trace["DMND_ID_ARRV"], "ARRV_ID_ARRV"), "ARRV_ID_ARRV", "ARRV_NUM_ARRIVEE", "ARRV_DATE_ARRIVEE");
            var (editionsV2, editionsV3) = (await V2("LIGNE_EDITION", "LGEDT_ID_DMND = @k", idPassage, "LGEDT_NUM_ORDRE"), await V3("LIGNE_EDITION", "LGEDT_ID_DMND = @k", trace["DMND_ID_DMND"], "LGEDT_NUM_ORDRE"));
            foreach (var e in editionsV2.Where(e => editionsV3.All(q => T(q, "LGEDT_CODE_MODELE_DOC") != T(e, "LGEDT_CODE_MODELE_DOC")))) ecarts.Add($"trace LIGNE_EDITION : {T(e, "LGEDT_CODE_MODELE_DOC")} manque en V3");
            await Comparer("trace LIGNE_EDITION", editionsV2.Where(e => editionsV3.Any(q => T(q, "LGEDT_CODE_MODELE_DOC") == T(e, "LGEDT_CODE_MODELE_DOC"))).ToList(), editionsV3);
            sortie.WriteLine($"{titre}, {alteres} champs alteres{(suite.Length > 0 ? ", " + suite.ToLowerInvariant() : "")}{(idAnnonce is null ? "" : ", annonce " + sessionDe)} : {(ecarts.Count == 0 ? "sans ecart" : ecarts.Count + " ecart(s)")}"
                + (intouches.Count == 0 ? "" : $" [non alteres : {string.Join(", ", intouches.Distinct())}]"));
            foreach (var e in ecarts) sortie.WriteLine("  ECART " + e);
            return ecarts.Count == 0 ? 0 : 4;
        }
        finally
        {
            foreach (var (table, cle, ligne, colonne, valeur) in Enumerable.Reverse(remises)) await ExecuterSqlAsync(v3, $"UPDATE {table} SET {colonne} = @v WHERE {cle} = @id", ("@v", valeur), ("@id", ligne));
            await Pointer(annonceDuJeu);
        }
    }

    /// <summary>Copie des lignes de RIG_DEV dans le jeu, les colonnes communes, identifiants compris.</summary>
    private static async Task CopierAsync(SqlConnection v2, SqlConnection v3, string table, string filtre, object? cle)
    {
        var colonnes = (await LireAsync(v3, "SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_computed = 0", ("@t", "v2." + table))).Select(c => T(c, "name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var ligne in await LireAsync(v2, $"SELECT * FROM dbo.{table} WHERE {filtre}", ("@k", cle)))
        {
            var noms = ligne.Keys.Where(c => colonnes.Contains(c) && ligne[c] is not null).ToList();
            await ExecuterSqlAsync(v3, $"""
                IF OBJECTPROPERTY(OBJECT_ID(N'v2.{table}'), 'TableHasIdentity') = 1 SET IDENTITY_INSERT v2.{table} ON;
                INSERT INTO v2.{table} ({string.Join(", ", noms)}) VALUES ({string.Join(", ", noms.Select((_, i) => "@p" + i))});
                IF OBJECTPROPERTY(OBJECT_ID(N'v2.{table}'), 'TableHasIdentity') = 1 SET IDENTITY_INSERT v2.{table} OFF;
                """, [.. noms.Select((c, i) => ("@p" + i, ligne[c]))]);
        }
    }

    /// <summary>La session du rapport sans le nom du poste : « serveur/session/Processus:X » garde sa fin.</summary>
    private static Dictionary<string, object?> SansPoste(Dictionary<string, object?> ligne)
    {
        var parts = T(ligne, "LRPGN_SERVEUR_APPLI").Split('/', 3);
        return new(ligne, StringComparer.OrdinalIgnoreCase) { ["LRPGN_SERVEUR_APPLI"] = parts.Length > 2 ? "/" + parts[2] : "" };
    }
}
