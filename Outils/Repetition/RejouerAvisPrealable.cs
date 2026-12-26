using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UN VRAI AVIS PREALABLE DE RIG v2 DANS LA V3 (BOAP, lot 39 du plan-9ec7f16d, 25/12/2026) : le jeu a soi porte le dossier d'APRES ; l'outil lui rend son etat d'AVANT (le fonds de l'avis et les
/// etablissements ouverts depuis retires, ceux fermes depuis rouverts), joue le geste par la route du serveur avec la saisie de RIG v2, puis compare les lignes ecrites table par table.
/// CE QUE LA FORMALITE DE L'ACHETEUR A CHANGE ENSUITE au fonds de l'avis (elle le remplace : type ANQ, rang + 100 000, date de fin, rang de l'ancien proprietaire, greffe) se retire de la ligne de RIG v2.
/// Le texte de l'annonce est d'abord laisse vide -- la V3 doit ecrire celui de RIG v2 -- ; seul un texte que l'agent a corrige a la main (il n'a plus la forme de RIG v2) est resaisi, et c'est dit.
/// </summary>
internal static partial class RejouerFormalite
{
    private const string TexteOppositions = "Les oppositions seront reçues dans les dix jours suivant la publication prévue à l’article L.141-12 du code de commerce.";

    internal static async Task<int> AvisPrealableAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source) is not { } bases) return 2;
        await using var v2 = bases.V2;
        await using var v3 = bases.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", idDemande))).SingleOrDefault();
        if (d is null || T(d, "DMND_CODE_PROSS") != "BOAP" || T(d, "DMND_ETAT_DEMANDE") != "V") { sortie.WriteLine($"Refuse : la demande {idDemande} n'est pas un avis prealable valide."); return 2; }
        var action = (await LireAsync(v2, "SELECT * FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a", ("@a", d["DMND_ID_ACTRC"]))).Single();
        if (action["ACTRC_ID_DSRCS"] is null) { sortie.WriteLine($"BOAP {idDemande} : l'acheteur n'est pas inscrit au registre du greffe (NON_INSCRIT) : non repris par la V3."); return 1; }
        foreach (var t in await LireAsync(v3, "SELECT Code, Libelle FROM ref.TypeVoie")) TypesVoie[T(t, "Code")] = T(t, "Libelle");
        _jourSource = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var dossier = Convert.ToInt32(action["ACTRC_ID_DSRCS"], CultureInfo.InvariantCulture);

        // L'annonce d'origine : une rectification faite depuis en a pose une autre, qui la nomme.
        var annonce = (await LireAsync(v2, "SELECT * FROM dbo.BODACC WHERE BDCCR_ID_BDCRC = @b", ("@b", action["ACTRC_ID_BDCRC"]))).Single();
        while (annonce["BDCCR_ID_PREC_BOD"] is { } precedente)
        {
            sortie.WriteLine($"  l'annonce {T(annonce, "BDCCR_ID_BDCRC")} rectifie la {precedente} : celle de l'avis est comparee.");
            annonce = (await LireAsync(v2, "SELECT * FROM dbo.BODACC WHERE BDCCR_ID_BDCRC = @b", ("@b", precedente))).Single();
        }
        async Task<Dictionary<string, object?>> Un(string sql, object? id) => (await LireAsync(v2, sql, ("@i", id))).FirstOrDefault() ?? [];
        var detail = await Un("SELECT * FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = @i", annonce["BDCCR_ID_BDCRC"]);
        var vente = await Un("SELECT * FROM dbo.MUTATION_FONDS WHERE MTFND_ID_BDCRC_AP = @i ORDER BY MTFND_ID_MTFND", annonce["BDCCR_ID_BDCRC"]);
        var fonds = await Un("SELECT * FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_MTFND = @i", vente.GetValueOrDefault("MTFND_ID_MTFND"));
        var activite = await Un("SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT = @i", fonds.GetValueOrDefault("ETBLS_ID_ACTVT"));
        var ancien = await Un("SELECT * FROM dbo.ENTOURAGE WHERE ENTRG_ID_ENTRG = @i", vente.GetValueOrDefault("MTFND_ID_ENTRG"));
        if (fonds.Count == 0 || ancien.Count == 0) { sortie.WriteLine($"BOAP {idDemande} : RIG v2 n'a plus le fonds de cet avis : rien a comparer."); return 2; }
        var gestion = T(await Un("SELECT DSSRC_NUM_GESTION FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = @i", dossier), "DSSRC_NUM_GESTION");

        // L'etat d'avant.
        await ExecuterSqlAsync(v3, """
            DECLARE @retires TABLE (Id int);
            INSERT INTO @retires SELECT Id FROM rcs.Etablissement WHERE IdDossier = @s AND (Id >= @e OR IdActionOuverture > @a);
            DELETE FROM rcs.OrigineFonds WHERE IdEtablissement IN (SELECT Id FROM @retires);
            UPDATE rcs.Entourage SET IdEtablissement = NULL, EstSupprime = 1 WHERE IdEtablissement IN (SELECT Id FROM @retires);
            UPDATE rcs.Etablissement SET EstSupprime = 1 WHERE Id IN (SELECT Id FROM @retires);
            UPDATE rcs.Etablissement SET IdActionFermeture = NULL, DateFin = NULL, EstSupprime = 0, TypeAdresse = CASE WHEN Ordre >= 100000 THEN CASE TypeAdresse WHEN 'ASM' THEN 'SPM' ELSE STUFF(TypeAdresse, 1, 1, '') END ELSE TypeAdresse END,
                   Ordre = CASE WHEN Ordre >= 100000 THEN Ordre - 100000 ELSE Ordre END WHERE IdDossier = @s AND (IdActionFermeture > @a OR DateFin >= @v) AND Id < @e;
            -- Le greffe du siege d'une secondaire, change depuis.
            UPDATE rcs.ImmatriculationExterieure SET EstSupprimee = 0, Ordre = 1 WHERE IdDossier = @s AND CodeGreffe = @g AND EstSupprimee = 1;
            """, ("@v", d["DMND_DATE_VALIDATION"]), ("@g", detail["BDCRCX_CODE_GREFFE"]), ("@e", fonds["ETBLS_ID_ETBLS"]), ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]));

        async Task Lieu(Dictionary<string, string> s, string etape, object? id)
        {
            var a = await Un("SELECT * FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS = @i", id);
            (s[etape + "N° de voie"], s[etape + "Type de voie"], s[etape + "Voie"], s[etape + "Complément d'adresse"]) = (NumeroVoie(a), T(a, "ADRBS_TYPE_VOIE"), T(a, "ADRBS_NOM_VOIE"), Complement(a));
            (s[etape + "Code postal"], s[etape + "Commune"]) = (T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"));
        }
        var saisie = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Dossier RCS › Numéro de gestion"] = gestion,
            ["Fonds acheté › Qualité"] = T(fonds, "ETBLS_CODE_ADRESSE_BODACC") switch { "PRI" => "Établissement principal", _ => "Établissement complémentaire" },
            ["Fonds acheté › Activité"] = T(activite, "ACTVT_ACTIVITE_DECLAREE"), ["Fonds acheté › Début d'activité"] = Jour(fonds["ETBLS_DATE_DEBUT"]), ["Fonds acheté › Salariés présents"] = fonds["ETBLS_PRESENCE_SALARIE_OUI"] is true ? "true" : "",
            ["Vente › Nature de l'acte"] = T(vente, "MTFND_NATURE_ACTE") == "AUT" ? "Acte authentique" : "Acte sous seing privé", ["Vente › Date de l'acte"] = Jour(vente["MTFND_DATE_ACTE"]),
            ["Vente › Entrée en jouissance"] = Jour(vente["MTFND_DATE_JOUISSANCE"]), ["Vente › Prix"] = Convert.ToDecimal(vente["MTFND_MONTANT"], CultureInfo.InvariantCulture).ToString("0.##", CultureInfo.InvariantCulture), ["Vente › Enregistré à"] = T(vente, "MTFND_PERCEPTION"),
            ["Vente › Enregistré le"] = Jour(vente["MTFND_DATE_ENREGISTREMENT_SIE"]), ["Vente › Dossier d'enregistrement"] = T(vente, "MTFND_VOLUME"), ["Vente › Oppositions"] = T(vente, "MTFND_ELECTION_DOMICILE"),
            ["Vente › Journal d'annonces légales"] = T(vente, "MTFND_JOURNAL_ANNONCES"), ["Vente › Date de parution"] = Jour(vente["MTFND_DATE_JAL_1"]),
            ["Vente › Seconde parution"] = T(vente, "MTFND_LIEN_DATES_JAL") switch { "RE" => "Rectificatif", "" => "", _ => "Et aussi" }, ["Vente › Date de la seconde parution"] = Jour(vente["MTFND_DATE_JAL_2"]),
            ["Ancien propriétaire › Civilité"] = T(ancien, "ENTRG_CIVILITE") switch { "MR" => "Monsieur", "MME" => "Madame", _ => "Société" }, ["Ancien propriétaire › Dénomination"] = T(ancien, "ENTRG_DENOMINATION"),
            ["Ancien propriétaire › Nom de naissance"] = T(ancien, "ENTRG_PATRONYME"), ["Ancien propriétaire › Prénoms"] = T(ancien, "ENTRG_PRENOMS"), ["Ancien propriétaire › Nom d'usage"] = T(ancien, "ENTRG_NOM_USAGE"),
            ["Ancien propriétaire › SIREN"] = T(ancien, "ENTRG_NUM_SIREN"), ["Ancien propriétaire › Code du greffe"] = T(ancien, "ENTRG_CODE_GREFFE"), ["Ancien propriétaire › Numéro de gestion"] = T(ancien, "ENTRG_NUM_GESTION"),
            ["Facturation › Client à facturer"] = T((await LireAsync(v3, """
                SELECT TOP (1) c.Abrege FROM rec.Client AS c WHERE c.Statut = 'A' AND c.Type = 'D' AND NULLIF(c.Abrege, '') IS NOT NULL
                  AND EXISTS (SELECT 1 FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1) ORDER BY c.Id DESC
                """)).Single(), "Abrege"),
        };
        await Lieu(saisie, "Fonds acheté › ", fonds["ETBLS_ID_ADRBS"]);
        await Lieu(saisie, "Ancien propriétaire › ", ancien["ENTRG_ID_ADRBS"]);
        var texteV2 = T(detail, "BDCRCX_DESCRIPTIF");
        // La forme de RIG v2 ; un texte qui ne l'a plus a ete corrige a la main dans le champ (« Dossier ... » deplace, oppositions en double).
        if (!Regex.IsMatch(texteV2, @"^Acte (sous seing privé|Authentique) en date du \d\d/\d\d/\d{4}(\.| enregistré au Service de l'Enregistrement de .+? le \d\d/\d\d/\d{4}, Dossier .*?) Adresse de l'ancien propriétaire : .+?\. Adresse du nouveau propriétaire : .+?\. " + Regex.Escape(TexteOppositions) + "$", RegexOptions.Singleline))
        {
            sortie.WriteLine("  texte de l'annonce corrige a la main dans RIG v2 : resaisi.");
            saisie["Annonce › Texte de l'annonce"] = texteV2;
        }

        // La facture que l'agent a composee, si ce n'est pas celle que l'ecran propose ; et son interlocuteur.
        var articlesSaisis = await LireAsync(v2, "SELECT ARTUT_CODE_ARTICLE AS c, ARTUT_QUANTITE AS q, ARTUT_COMMENTAIRE AS t FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_ID_ARTUT", ("@n", d["DMND_NUM_DEMANDE"]));
        saisie["Facturation › À l'attention de"] = T((await LireAsync(v2, "SELECT FACTU_ALATTENTION FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n", ("@n", d["DMND_NUM_DEMANDE"]))).FirstOrDefault() ?? [], "FACTU_ALATTENTION");
        // Recue a l'accueil (« Enregistrer une arrivée » : etat du processus pose), la demande existe deja ; sinon ce geste l'ouvre, et le nom que l'agent a change se saisit.
        var recue = T(d, "DMND_ETAT_PROSS") == "1";
        var jours = (_jourSource - Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date).Days;
        if (recue)
        {
            var numero = "D99" + (DateTime.Now.Ticks / 1_000_000 % 100_000_000).ToString("00000000", CultureInfo.InvariantCulture);
            await ApporterAsync(v2, v3, "ARRIVEE", "ARRV_ID_ARRV", "ARRV_ID_ARRV = @i", ("@i", d["DMND_ID_ARRV"]));
            var arrivee = await CopierLigneAsync(v3, "v2.ARRIVEE", "ARRV_ID_ARRV", d["DMND_ID_ARRV"], []);
            // La demande telle que l'accueil l'a posee : arrivee, sans action, ni validee ni facturee.
            await ExecuterSqlAsync(v3, """
                INSERT INTO rcs.Demande (NumeroDemande, Etat, CodeFonction, IdArrivee, IdAffaire, IdTypeDemande, Nom, NumeroIndicatif, Numeros, NumeroLiaison, Libelle, LibelleEcran, EstArriveeSaisie, EstEditee, CreeLe)
                VALUES (@n, N'A', N'BOAP', @arrivee, @affaire, @type, @nom, @indicatif, @numeros, @liaison, @libelle, @ecran, ISNULL(@saisie, 0), ISNULL(@editee, 0), @cree);
                INSERT INTO rcs.DemandeObjet (IdDemande, Nature, Role, IdDossier) SELECT SCOPE_IDENTITY(), N'Dossier', N'Principal', @dossier WHERE @dossier IS NOT NULL;
                """, ("@n", numero), ("@arrivee", arrivee), ("@affaire", d["DMND_ID_AFFRE"]), ("@type", d["DMND_ID_CTGR"]), ("@nom", d["DMND_NOM"]), ("@indicatif", d["DMND_NUM_INDICATIF"]), ("@numeros", d["DMND_LES_NUMEROS"]),
                ("@liaison", d["DMND_NUM_LIAISON"]), ("@libelle", d["DMND_LIBELLE"]), ("@ecran", d["DMND_LIBELLE_ECRAN"]), ("@saisie", d["DMND_ARRIVEE_SAISIE"]), ("@editee", d["DMND_EDITION"]), ("@cree", d["DMND_DATE_CREATION"]),
                ("@dossier", d["DMND_ID_DSRCS"]));
            saisie["Demande reçue › N° de la demande"] = numero;
            await ReculerAsync(numero);
        }
        else saisie["Demande reçue › Nom de la demande"] = T(d, "DMND_NOM");
        // La demande ouverte il y a n jours : sa creation, son arrivee et son action reculent d'autant.
        Task ReculerAsync(string numero) => ExecuterSqlAsync(v3, """
            UPDATE rcs.Demande SET CreeLe = DATEADD(day, -@j, CAST(CONVERT(date, GETDATE()) AS datetime)) WHERE NumeroDemande = @n;
            UPDATE v2.ARRIVEE SET ARRV_DATEHEURE = DATEADD(day, -@j, CAST(CONVERT(date, GETDATE()) AS datetime)) WHERE ARRV_ID_ARRV = (SELECT IdArrivee FROM rcs.Demande WHERE NumeroDemande = @n);
            UPDATE rcs.Action SET DateArrivee = @a WHERE Id = (SELECT IdAction FROM rcs.DemandeLiee WHERE NumeroDemande = @n);
            """, ("@j", jours), ("@n", numero), ("@a", DateTime.Today - (_jourSource - ((DateTime)action["ACTRC_DATE_ARRIVEE"]!).Date)));
        saisie["Demande reçue › Date d'arrivée"] = Jour(DateTime.Today - (_jourSource - ((DateTime)action["ACTRC_DATE_ARRIVEE"]!).Date));

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", bases.Compte);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        async Task<(bool Fait, string Texte, string? Id)> Jouer(Dictionary<string, string> valeurs)
        {
            using var r = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(bases.Greffe, "PROC_BOAP"), new GesteEcran(TypeGeste.Creer, [], valeurs.Where(v => v.Value.Length > 0).ToDictionary(v => v.Key, v => v.Value)), json);
            var lu = await r.Content.ReadAsStringAsync();
            var fait = r.IsSuccessStatusCode ? JsonSerializer.Deserialize<ResultatGeste>(lu, json) : null;
            return (fait is { Fait: true }, fait?.Message ?? Regex.Unescape(lu), fait is { Fait: true, Ids.Length: > 0 } ? fait.Ids[0] : null);
        }
        // Les reclamations d'abord : la premiere ouvre la demande, les suivantes la reprennent.
        var lettres = (await LireAsync(v2, "SELECT LGEDT_ID_LGEDT FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = @i AND LGEDT_CODE_MODELE_DOC LIKE 'ARECLAREJ%'", ("@i", idDemande))).Count;
        for (var n = 0; n < lettres; n++)
        {
            var decision = new Dictionary<string, string>
            {
                ["Demande reçue › Nom de la demande"] = saisie.GetValueOrDefault("Demande reçue › Nom de la demande", ""),
                ["Dossier RCS › Numéro de gestion"] = gestion, ["Réclamation ou refus › Décision"] = "Réclamer", ["Réclamation ou refus › Code du motif"] = "9LIB", ["Réclamation ou refus › Motif"] = "Pièce à compléter.",
                ["Facturation › Client à facturer"] = saisie["Facturation › Client à facturer"],
            };
            if (saisie.TryGetValue("Demande reçue › N° de la demande", out var suivie)) decision["Demande reçue › N° de la demande"] = suivie;
            var (reclame, dit, id) = await Jouer(decision);
            if (!reclame || id is null) { sortie.WriteLine($"  RECLAMATION REFUSEE par la V3 : {dit}"); return 1; }
            saisie["Demande reçue › N° de la demande"] = T((await LireAsync(v3, "SELECT NumeroDemande FROM rcs.Demande WHERE Id = @i", ("@i", int.Parse(id, CultureInfo.InvariantCulture)))).Single(), "NumeroDemande");
            saisie["Réclamation ou refus › Date de réception"] = Jour(DateTime.Today);
            await ReculerAsync(saisie["Demande reçue › N° de la demande"]);
        }
        // Les articles de l'agent : un retire, un commentaire a lui.
        static string Court(string code) => Regex.Replace(code, @"^2\d-", "");
        var attendus = new List<string> { "BOAP", "140", "902", "801" };
        if (lettres > 0) attendus.AddRange(["RCREJ", "1", "801"]);
        var siens = articlesSaisis.Select(a => Court(T(a, "c"))).ToList();
        var commentaire = T(articlesSaisis.FirstOrDefault(a => Court(T(a, "c")) == "BOAP") ?? [], "t");
        if (!siens.Order(StringComparer.Ordinal).SequenceEqual(attendus.Order(StringComparer.Ordinal)) || commentaire.StartsWith("Vente", StringComparison.Ordinal))
        {
            sortie.WriteLine($"  articles de l'agent : {string.Join(" ", siens)}{(commentaire.Length > 0 ? $", « {commentaire} »" : "")}, resaisis.");
            saisie["Facturation › Articles"] = string.Join("\n", siens.Select(c => (c.Length == 3 && c[0] == '8' ? c : "26-" + c) + (c == "BOAP" && commentaire.Length > 0 ? " · commentaire : " + commentaire : "")));
        }
        var (valide, message, idNeuf) = await Jouer(saisie);
        sortie.WriteLine($"BOAP {idDemande} du {d["DMND_DATE_VALIDATION"]:dd/MM/yyyy}, {lettres} reclamation(s) : {message}");
        if (!valide || idNeuf is null) { sortie.WriteLine("  REFUSE par la V3 : rien a comparer."); return 1; }

        // ------------------------------------------------ LA COMPARAISON
        var ecrite = (await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND = @i", ("@i", int.Parse(idNeuf, CultureInfo.InvariantCulture)))).Single();
        var neuf = (await LireAsync(v3, "SELECT TOP (1) e.Id AS e, o.Id AS o, o.IdEntourage AS n, a.Id AS a, c.IdAnnonceBodacc AS b FROM rcs.Etablissement AS e JOIN rcs.OrigineFonds AS o ON o.IdEtablissement = e.Id JOIN rcs.Activite AS a ON a.IdEtablissement = e.Id JOIN rcs.Action AS c ON c.Id = @a WHERE e.IdDossier = @s ORDER BY e.Id DESC",
            ("@s", dossier), ("@a", ecrite["DMND_ID_ACTRC"]))).Single();
        // Ce que la formalite de l'acheteur a change ensuite.
        if (T(fonds, "ETBLS_TYPE_ADRESSE") == "ANQ")
        {
            (fonds["ETBLS_TYPE_ADRESSE"], fonds["ETBLS_NUM_ORDRE"], fonds["ETBLS_SUPPRIME"]) = ("NQ", Convert.ToInt32(fonds["ETBLS_NUM_ORDRE"], CultureInfo.InvariantCulture) - 100000, false);
            fonds["ETBLS_SUPPRIM_DATE_FIN"] = fonds["ETBLS_ETAT_ETBLS_CFE"] = null;
            sortie.WriteLine("  le fonds de l'avis a ete remplace depuis par celui de la formalite de l'acheteur : son type, son rang et sa fin sont remis.");
        }
        foreach (var plusTard in new[] { "ETBLS_CODE_GREFFE", "ETBLS_NIC", "ETBLS_NUM_INFOGREFFE" }) fonds.Remove(plusTard);
        // Le rang d'un avis que rien n'a touche depuis est 1 (7 sur 7) ; la formalite de l'acheteur, ou une correction, les reclasse.
        (ancien["ENTRG_NUM_ORDRE"], fonds["ETBLS_NUM_ORDRE"]) = (1, 1);
        // Corrige depuis par une autre demande, l'avis porte sa marque : inhibe, action a l'etat 2 (3 sur 3 des avis reclames).
        if (d["DMND_INHIBEE"] is true)
        {
            sortie.WriteLine($"  avis corrige depuis par la demande {T(d, "DMND_ID_DMND_INHIBITRICE")} : son inhibition et l'etat de son action ne se comparent pas.");
            d["DMND_INHIBEE"] = false;
            action.Remove("ACTRC_ETAT_ACTION");
        }
        // La facture refaite ensuite (edition FACT de la facture, posee apres la validation) rend la demande « non facturee ».
        if (d["DMND_FACTURE"] is false && (await LireAsync(v2, "SELECT 1 AS n FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @i AND DMNED_CODE_PROCESSUS = 'FACT' AND DMNED_DATE_CREATION > @v", ("@i", idDemande), ("@v", d["DMND_DATE_VALIDATION"]))).Count > 0)
        {
            sortie.WriteLine("  facture refaite apres la validation : DMND_FACTURE ne se compare pas.");
            d.Remove("DMND_FACTURE");
        }
        var ecarts = 0;
        async Task Comparer(string nom, List<Dictionary<string, object?>> avant, List<Dictionary<string, object?>> apres)
        {
            if (avant.Count != apres.Count) { ecarts++; sortie.WriteLine($"  ECART {nom} : {avant.Count} ligne(s) en V2, {apres.Count} en V3"); }
            for (var i = 0; i < Math.Min(avant.Count, apres.Count); i++)
                foreach (var colonne in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !Ignoree(c) && !c.StartsWith("DMND_LIBELLE", StringComparison.Ordinal)))
                {
                    var (x, y) = (await NormaliserAsync(v2, "dbo", colonne, avant[i][colonne], _jourSource), await NormaliserAsync(v3, "v3", colonne, apres[i][colonne], DateTime.Today));
                    if (colonne == "ARRV_DATEHEURE" && avant[i][colonne] is DateTime recueV2 && apres[i][colonne] is DateTime recueV3) (x, y) = ($"JOUR-{(_jourSource - recueV2.Date).Days}", $"JOUR-{(DateTime.Today - recueV3.Date).Days}");
                    // Le numero de l'avis : sa forme (« 25AP00028 »).
                    if (colonne == "BDCCR_NUM_AP") (x, y) = (Forme(x), Forme(y));
                    // RIG v2 n'y met le numero de gestion que depuis octobre 2025 (aucun des 160 avis d'avant).
                    if (colonne == "BDCRCXD_NUM_GESTION" && x.Length == 0 && _jourSource < new DateTime(2025, 11, 1)) { sortie.WriteLine("  numero de gestion de l'ancien proprietaire : RIG v2 ne le portait pas encore."); continue; }
                    if (string.Equals(Blancs(x), Blancs(y), StringComparison.OrdinalIgnoreCase)) continue;
                    ecarts++;
                    sortie.WriteLine($"  ECART {nom}[{i + 1}].{colonne} : V2 « {x} », V3 « {y} »");
                }
            sortie.WriteLine($"  {nom} : {avant.Count} ligne(s) comparee(s)");
        }
        Task<List<Dictionary<string, object?>>> Neuve(string table, string cle, object? id) => LireAsync(v3, $"SELECT * FROM {Cote(table)} WHERE {cle} = @i", ("@i", id));
        await Comparer("DEMANDE", [d], [ecrite]);
        await Comparer("ACTION_RCS", [action], await Neuve("ACTION_RCS", "ACTRC_ID_ACTRC", ecrite["DMND_ID_ACTRC"]));
        await Comparer("ETABLISSEMENT", [fonds], await Neuve("ETABLISSEMENT", "ETBLS_ID_ETBLS", neuf["e"]));
        await Comparer("ACTIVITE", [activite], await Neuve("ACTIVITE", "ACTVT_ID_ACTVT", neuf["a"]));
        await Comparer("MUTATION_FONDS", [vente], await Neuve("MUTATION_FONDS", "MTFND_ID_MTFND", neuf["o"]));
        await Comparer("ENTOURAGE", [ancien], await Neuve("ENTOURAGE", "ENTRG_ID_ENTRG", neuf["n"]));
        await Comparer("BODACC", [annonce], await Neuve("BODACC", "BDCCR_ID_BDCRC", neuf["b"]));
        var detailNeuf = await Neuve("BODACC_RCS_XML", "BDCRCX_ID_BDCRC", neuf["b"]);
        await Comparer("BODACC_RCS_XML", [detail], detailNeuf);
        await Comparer("BODACC_RCS_XML_DET", await LireAsync(v2, "SELECT * FROM dbo.BODACC_RCS_XML_DET WHERE BDCRCXD_ID_BDCRCX = @i ORDER BY BDCRCXD_ID_BDCRCXD", ("@i", detail["BDCRCX_ID_BDCRCX"])),
            await Neuve("BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCX", detailNeuf.Single()["BDCRCX_ID_BDCRCX"]));
        await Comparer("ARRIVEE", await LireAsync(v2, "SELECT * FROM dbo.ARRIVEE WHERE ARRV_ID_ARRV = @i", ("@i", d["DMND_ID_ARRV"])), await Neuve("ARRIVEE", "ARRV_ID_ARRV", ecrite["DMND_ID_ARRV"]));
        var (articlesDe, facturesDe, editionsDe) = (Tables.Single(t => t.Nom == "ARTICLE_UTILISE"), Tables.Single(t => t.Nom == "FACTURE"), Meme("LIGNE_EDITION", "LGEDT_ID_DMND = @d", "LGEDT_NUM_ORDRE, LGEDT_CODE_MODELE_DOC"));
        var (articlesV2, articlesV3) = (await LignesAsync(v2, articlesDe.V2, articlesDe.Ordre, d), await LignesAsync(v3, articlesDe.V3, articlesDe.Ordre, ecrite));
        var (facturesV2, facturesV3) = (await LignesAsync(v2, facturesDe.V2, facturesDe.Ordre, d), await LignesAsync(v3, facturesDe.V3, facturesDe.Ordre, ecrite));
        // Le tarif 26-140 valait 7,42 € du 2 au 5 mars 2026 ; le greffe l'a ramene a 7,05 € le 6 (RIG_DEV : ses 5 puis ses 10 factures).
        await AuTarifAsync(v2, articlesV2, facturesV2, _jourSource, vraie: true);
        if (_jourSource >= new DateTime(2026, 3, 2) && _jourSource < new DateTime(2026, 3, 6))
            foreach (var a in articlesV2.Where(a => T(a, "ARTUT_CODE_ARTICLE") == "26-140" && a["ARTUT_PRIX_UHT"] is decimal and 7.42m)) (a["ARTUT_PRIX_UHT"], a["ARTUT_MONTANT_TTC"]) = ("AU TARIF", "PRIX x 1.2");
        await AuTarifAsync(v2, articlesV3, facturesV3, DateTime.Today, vraie: false);
        await Comparer("FACTURE", facturesV2, facturesV3);
        await Comparer("ARTICLE_UTILISE", articlesV2, articlesV3);
        await Comparer("LIGNE_EDITION", await LignesAsync(v2, editionsDe.V2, editionsDe.Ordre, d), await LignesAsync(v3, editionsDe.V3, editionsDe.Ordre, ecrite));
        sortie.WriteLine($"  BOAP {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
