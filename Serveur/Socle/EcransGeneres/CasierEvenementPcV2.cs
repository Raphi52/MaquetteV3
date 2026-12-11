using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE CASIER JUDICIAIRE D'UN ÉVÈNEMENT de la fiche PROC_MPC (lot 30b du plan-0b5d53ce, 09/12/2026) : la mention « Casier Judiciaire » qu'OPE_EVENEMENT
/// ajoute à un évènement survenu daté dont le code porte R_CODEEVEPRO_AVEC_CASIER_JUDICIAIRE, sur une PC non extérieure ou une prévention
/// (MetierCasierJudiciaireVisible, OPE_EVENEMENT.cs:606-617 ; GestionMentions :1111-1115 : OperationCasierJudiciaire.AddCasierJudiciaire).
///
/// SOURCE (ancien RIG) : Rig_Etape_Instance\ENTITE_JUDICIAIRE (ALL)\Saisie\ETP_EVENEMENT\Mentions\OPE_CASIER_JUDICIAIRE.cs et son Designer ;
/// Outils\DLL\RigMetier\CasierJudiciaire\CasierJudiciaire.cs (constructeur :15-18, RecopierFromCasier :294-325).
///   - LE CASIER PROPOSÉ (RefreshCasier, :168-245), sur une PC seulement (procedureCollective et son entreprise, PRCLL_ID_RPRTR), dont le débiteur est
///     un inscrit personne physique (INSCRIT_PP du dossier PRCLL_ID_DSRCS) ou un non-inscrit (PRCLL_ID_NINSC) : le premier casier d'une action RCS
///     d'un dossier de l'entreprise (:186-193, recopié par RecopierFromCasier : identité, naissance, filiation, état info, nationalité, rang) ; sinon,
///     sans débiteur autre (DEBITEUR_AUTRE), l'identité de l'inscrit PP (:203-219) ou du non-inscrit (:220-236), son sexe par sa civilité
///     (R_CIVILITE_SEXE_MASCULIN « M », _FEMININ « F ») et son adresse (CSRJD_ID_ADRBS). Pour un évènement déjà enregistré (un évènement à venir passé
///     en survenu), RIG v2 montre le bouton « Remplir le casier » (:175-180) qui fait ce même calcul : la V3 le fait d'office ;
///   - LA SAISIE de l'agent (DoInitZoneSaisie, :50-78) : chaque champ saisi remplace le proposé ;
///   - LE MODE FNIG des codes 4ECJNS, 5IG*, 5FP* (_AfficherFNIG, :108-150) : l'état FNIG « AEnvoyer » (le premier de la liste,
///     eCasierJudiciaireEtatFnig, CasierJudiciaireFnig.cs:349-353), l'état CJN « 1 », l'utilisateur (CSRJD_ID_UTLST) ; la date de naissance, le pays
///     de naissance et l'adresse deviennent obligatoires ;
///   - LES CONTRÔLES, au mot près quand RIG v2 en a un, AVANT toute écriture (le champ en rouge) : sexe, patronyme et prénoms obligatoires (Designer :121,
///     :133, :156) ; né en France : le département de naissance est obligatoire, 97 et 98 ont trois chiffres, le lieu et le département s'accordent
///     (VerifierDepartementNaissance, :262-290) ; un département fait naître en France (ultTBDepartementNaissance_ChangementValeur, :300-307) ; le pays
///     et la nationalité sont des valeurs de PAYS et NATIONALITE ; la date de naissance se lit ;
///   - L'ÉCRITURE (CasierJudiciaire.Sauve) : v2.CASIER_JUDICIAIRE lié à l'évènement (CSRJD_ID_EVNPR), rang 1 (CSRJD_NUM_ORDRE, ChangementNumOrdre
///     :370-381), état info « 1 », numéro source neuf, date et heure de création, date de naissance non forcée (CSRJD_DATE_NAISS_FORCEE = 0, comme les
///     casiers d'évènement de RIG_DEV : 141746, 146637, 152021). Ses éditions (maquettes « C » du code, source CJ) suivent par le calcul des éditions
///     de l'évènement (EditionsEvenementV2, :252-275). Sa suppression avec celle de l'évènement : EvenementsSaisisPcV2.
/// La V3 crée un casier par évènement (le rang 1) ; RIG v2 laisse l'agent en ajouter d'autres à la main (le casier n° 2 de l'évènement 1718570 de RIG_DEV) :
/// un second casier se saisit en modifiant ensuite l'évènement dans RIG v2. Les dates CJN, le code rejet et l'annulation FNIG ne se saisissent pas à la
/// création (ils suivent le retour du CJN et du FNIG, que les écrans « Correction du casier » et « Demandes FNIG » de la V3 traitent).
/// </summary>
internal static class CasierEvenementPcV2
{
    /// <summary>La section « Casier judiciaire » de la fiche et ses champs (les titres de RIG v2, OPE_CASIER_JUDICIAIRE.Designer.cs).</summary>
    internal const string Section = "Casier judiciaire", ChampSexe = "Sexe (M ou F)", ChampPatronyme = "Patronyme", ChampNomUsage = "Nom d'usage",
                          ChampPrenoms = "Prénoms de l'état civil", ChampNaissance = "Date de naissance", ChampLieu = "Lieu de naissance",
                          ChampArrondissement = "Arrondissement de naissance", ChampDepartement = "Département de naissance", ChampPays = "Pays de naissance",
                          ChampNationalite = "Nationalité", ChampNomPere = "Nom du père", ChampPrenomsPere = "Prénoms du père", ChampNomMere = "Nom de la mère",
                          ChampPrenomsMere = "Prénoms de la mère";

    /// <summary>Les champs de texte et leur colonne.</summary>
    private static readonly (string Champ, string Colonne)[] Textes =
    [
        (ChampSexe, "CSRJD_SEXE"), (ChampPatronyme, "CSRJD_PATRONYME"), (ChampNomUsage, "CSRJD_NOM_USAGE"), (ChampPrenoms, "CSRJD_PRENOMS_ETAT_CIVIL"),
        (ChampLieu, "CSRJD_LIEU_NAISSANCE"), (ChampArrondissement, "CSRJD_ARROND_NAISSANCE"), (ChampDepartement, "CSRJD_DEPARTEMENT_NAISS"),
        (ChampPays, "CSRJD_PAYS"), (ChampNationalite, "CSRJD_NATIONALITE"), (ChampNomPere, "CSRJD_NOM_PERE"), (ChampPrenomsPere, "CSRJD_PRENOMS_PERE"),
        (ChampNomMere, "CSRJD_NOM_MERE"), (ChampPrenomsMere, "CSRJD_PRENOMS_MERE"),
    ];

    internal static readonly string[] Saisies = [.. Textes.Select(t => GesteEcran.Cle(Section, t.Champ)), GesteEcran.Cle(Section, ChampNaissance)];

    /// <summary>Le casier prévu, contrôlé : ses colonnes (sans l'évènement) et le mode FNIG.</summary>
    internal sealed record CasierPrevu(Dictionary<string, object?> Colonnes, bool Fnig)
    {
        public string Nom => $"{Colonnes.GetValueOrDefault("CSRJD_PATRONYME")} {Colonnes.GetValueOrDefault("CSRJD_PRENOMS_ETAT_CIVIL")}".Trim();
    }

    private static IssueGeste Rouge(string champ, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(Section, champ, message)]);

    /// <summary>Un champ de la section est-il saisi ? (Un casier ne se saisit que pour un évènement qui en crée un.)</summary>
    internal static string? PremierSaisi(GesteEnCours geste)
        => Textes.Select(t => t.Champ).Append(ChampNaissance).FirstOrDefault(c => (geste.Valeur(Section, c) ?? "").Trim().Length > 0);

    /// <summary>Le mode FNIG du code (OPE_CASIER_JUDICIAIRE.cs:118 : 4ECJNS, 5IG*, 5FP*, sur un évènement daté).</summary>
    internal static bool Fnig(string code) => code == "4ECJNS" || code.StartsWith("5IG", StringComparison.Ordinal) || code.StartsWith("5FP", StringComparison.Ordinal);

    /// <summary>
    /// LE CASIER de l'évènement de code <paramref name="code"/>, proposé puis saisi et contrôlé AVANT toute écriture (en-tête). Rend le refus, le champ en rouge.
    /// </summary>
    internal static async Task<(CasierPrevu? Prevu, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, ProcedureLue p, string code, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CASIER_JUDICIAIRE", ct);
        if (!colonnes.Contains("CSRJD_ID_EVNPR"))
            return (null, IssueGeste.Refuser($"La base du greffe n'a pas la table des casiers judiciaires (CASIER_JUDICIAIRE) : le code {code} ne peut pas y créer le casier de l'évènement."));
        var valeurs = p.Pc ? await ProposeAsync(geste, p.Id, ct) : [];
        foreach (var (champ, colonne) in Textes)
            if ((geste.Valeur(Section, champ) ?? "").Trim() is { Length: > 0 } saisi) valeurs[colonne] = saisi;
        if ((geste.Valeur(Section, ChampNaissance) ?? "").Trim() is { Length: > 0 } texteNaissance)
        {
            if (!DateTime.TryParseExact(texteNaissance, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var naissance))
                return (null, Rouge(ChampNaissance, $"« {ChampNaissance} » : date illisible ({texteNaissance})."));
            valeurs["CSRJD_DATE_NAISSANCE"] = naissance.Date;
        }
        string Texte(string colonne) => valeurs.GetValueOrDefault(colonne) is string s ? s.Trim() : "";

        // Les champs obligatoires (Designer :121, :133, :156).
        var sexe = Texte("CSRJD_SEXE").ToUpperInvariant();
        if (sexe.Length == 0) return (null, Rouge(ChampSexe, $"« {ChampSexe} » est obligatoire pour le casier judiciaire de l'évènement {code}."));
        if (sexe is not ("M" or "F")) return (null, Rouge(ChampSexe, $"« {ChampSexe} » : « M » ou « F » (pas « {Texte("CSRJD_SEXE")} »)."));
        // La saisie de l'agent prend la valeur de la liste (« M », « F ») ; un sexe recopié d'un casier RCS reste tel quel (RecopierFromCasier, :294-325 :
        // « m » et « f » dans des casiers d'évènement de RIG_DEV, 108133 et 107824).
        if ((geste.Valeur(Section, ChampSexe) ?? "").Trim().Length > 0) valeurs["CSRJD_SEXE"] = sexe;
        if (Texte("CSRJD_PATRONYME").Length == 0) return (null, Rouge(ChampPatronyme, $"« {ChampPatronyme} » est obligatoire pour le casier judiciaire de l'évènement {code}."));
        if (Texte("CSRJD_PRENOMS_ETAT_CIVIL").Length == 0) return (null, Rouge(ChampPrenoms, $"« {ChampPrenoms} » est obligatoire pour le casier judiciaire de l'évènement {code}."));

        // Le département fait naître en France (:300-307) ; né en France : département obligatoire, 97/98 à trois chiffres, lieu et département accordés (:262-290).
        var departement = Texte("CSRJD_DEPARTEMENT_NAISS");
        if (departement.Length > 0) valeurs["CSRJD_PAYS"] = "FRA";
        var pays = Texte("CSRJD_PAYS").ToUpperInvariant();
        if (pays.Length > 0)
        {
            valeurs["CSRJD_PAYS"] = pays;
            if (await DepotsPcV2.ValeurInconnueAsync(geste, "v2.PAYS", "R_PAYS", pays, ct))
                return (null, Rouge(ChampPays, $"« {ChampPays} » : le pays « {pays} » n'existe pas dans la base du greffe (PAYS)."));
        }
        if (pays.Length > 0 && pays != "FRA") { valeurs["CSRJD_DEPARTEMENT_NAISS"] = null; departement = ""; }
        if (pays == "FRA")
        {
            if (departement.Length == 0)
                return (null, Rouge(ChampDepartement, "Le département de naissance est obligatoire pour les personnes nées en France."));
            if (departement is "97" or "98")
                return (null, Rouge(ChampDepartement, $"{departement} n'est pas un n° de département valide, compléter le n° avec un 3ème chiffre."));
            var lieu = Texte("CSRJD_LIEU_NAISSANCE");
            if (lieu.Length > 0 && await DepotsPcV2.DepartementsCommuneAsync(geste, lieu.ToUpperInvariant(), ct) is { } departements
                && !departements.Contains(departement, StringComparer.OrdinalIgnoreCase))
                return (null, Rouge(ChampLieu, "Lieu de naissance et département incompatibles."));
        }
        if (Texte("CSRJD_NATIONALITE").ToUpperInvariant() is { Length: > 0 } nationalite)
        {
            valeurs["CSRJD_NATIONALITE"] = nationalite;
            if (await DepotsPcV2.ValeurInconnueAsync(geste, "v2.NATIONALITE", "R_NATIONALIT", nationalite, ct))
                return (null, Rouge(ChampNationalite, $"« {ChampNationalite} » : la nationalité « {nationalite} » n'existe pas dans la base du greffe (NATIONALITE)."));
        }

        // Le mode FNIG (:117-145) : l'état FNIG « AEnvoyer », l'état CJN « 1 », l'utilisateur ; date de naissance, pays et adresse obligatoires.
        var fnig = Fnig(code);
        if (fnig)
        {
            if (valeurs.GetValueOrDefault("CSRJD_DATE_NAISSANCE") is not DateTime)
                return (null, Rouge(ChampNaissance, $"« {ChampNaissance} » est obligatoire pour un casier envoyé au FNIG (code {code})."));
            if (pays.Length == 0)
                return (null, Rouge(ChampPays, $"« {ChampPays} » est obligatoire pour un casier envoyé au FNIG (code {code})."));
            if (valeurs.GetValueOrDefault("CSRJD_ID_ADRBS") is not int)
                return (null, Rouge(ChampPatronyme, $"Un casier envoyé au FNIG (code {code}) exige l'adresse de la personne (RIG v2 : « Adresse », obligatoire) : la V3 la reprend " +
                                                    $"de l'inscrit ou du non-inscrit de {p.EnMots}, qui n'en a pas. Complétez son adresse, puis enregistrez l'évènement."));
            valeurs["CSRJD_ETAT_FNIG"] = "AEnvoyer";
            valeurs["CSRJD_ETAT_CJN"] = "1";
            if (await DemandeClotureeV2.UtilisateurV2Async(geste, ct) is { } utilisateur) valeurs["CSRJD_ID_UTLST"] = utilisateur;
        }
        valeurs.TryAdd("CSRJD_NUM_ORDRE", 1);
        valeurs.TryAdd("CSRJD_ETAT_INFO", "1");
        valeurs.TryAdd("CSRJD_DATE_NAISS_FORCEE", false);
        return (new CasierPrevu(valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), fnig), null);
    }

    /// <summary>ÉCRIT le casier prévu sur l'évènement <paramref name="idEvenement"/> (CasierJudiciaire.Sauve). Rend son id et sa trace.</summary>
    internal static async Task<(int Id, TraceGeste Trace)> EcrireAsync(GesteEnCours geste, CasierPrevu c, int idEvenement, string code, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CASIER_JUDICIAIRE", ct);
        var valeurs = new Dictionary<string, object?>(c.Colonnes)
        {
            ["CSRJD_ID_EVNPR"] = idEvenement, ["CSRJD_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(), ["CSRJD_DATE_HEURE_CREATION"] = geste.Maintenant,
        };
        var id = await geste.InsererAsync("v2.CASIER_JUDICIAIRE", "CSRJD_ID_CSRJD", valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        return (id, new TraceGeste("affaire", $"le casier judiciaire de l'évènement {code}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Nom"] = c.Nom, ["FNIG"] = c.Fnig ? "à envoyer" : "non" }));
    }

    /// <summary>
    /// RefreshCasier (:168-245) : le casier proposé pour la PC <paramref name="idPc"/>. Vide sans entreprise, ou sans inscrit PP ni non-inscrit.
    /// </summary>
    private static async Task<Dictionary<string, object?>> ProposeAsync(GesteEnCours geste, int idPc, CancellationToken ct)
    {
        var propose = new Dictionary<string, object?>();
        var colPc = await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct);
        if (!colPc.Contains("PRCLL_ID_RPRTR")) return propose;
        int? entreprise = null, dossier = null, nonInscrit = null;
        await using (var r = await geste.LireAsync($"""
            SELECT p.PRCLL_ID_RPRTR, {(colPc.Contains("PRCLL_ID_DSRCS") ? "p.PRCLL_ID_DSRCS" : "CAST(NULL AS int)")} AS Dossier,
                   {(colPc.Contains("PRCLL_ID_NINSC") ? "p.PRCLL_ID_NINSC" : "CAST(NULL AS int)")} AS NonInscrit
            FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @pc
            """, ct, new SqlParameter("@pc", idPc)))
            if (await r.ReadAsync(ct)) (entreprise, dossier, nonInscrit) = (r[0] as int?, r["Dossier"] as int?, r["NonInscrit"] as int?);
        if (entreprise is null) return propose;
        var colPp = await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PP", ct);
        var inscritPp = dossier is { } d && colPp.Contains("INSPP_ID_DSRCS")
            && await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.INSCRIT_PP WHERE INSPP_ID_DSRCS = @d", ct, new SqlParameter("@d", d)) is int n && n > 0;
        if (!inscritPp && nonInscrit is null) return propose;

        // Le premier casier d'une action RCS d'un dossier de l'entreprise (:186-193), recopié par RecopierFromCasier (:294-325).
        string[] recopiees = ["CSRJD_NUM_ORDRE", "CSRJD_SEXE", "CSRJD_PATRONYME", "CSRJD_PRENOMS_ETAT_CIVIL", "CSRJD_NOM_USAGE", "CSRJD_DATE_NAISSANCE",
                              "CSRJD_DATE_NAISS_FORCEE", "CSRJD_DATE_NAISSANCE_NC", "CSRJD_LIEU_NAISSANCE", "CSRJD_DEPARTEMENT_NAISS", "CSRJD_ARROND_NAISSANCE",
                              "CSRJD_PAYS", "CSRJD_NOM_PERE", "CSRJD_PRENOMS_PERE", "CSRJD_NOM_MERE", "CSRJD_PRENOMS_MERE", "CSRJD_ETAT_INFO", "CSRJD_NATIONALITE"];
        var colCasier = await EditionsV2.ColonnesAsync(geste, "v2.CASIER_JUDICIAIRE", ct);
        if (colCasier.Contains("CSRJD_ID_ACTRC") && (await EditionsV2.ColonnesAsync(geste, "v2.ACTION_RCS", ct)).Contains("ACTRC_ID_DSRCS")
            && (await EditionsV2.ColonnesAsync(geste, "v2.DOSSIER_RCS", ct)).Contains("DSSRC_ID_RPRTR"))
        {
            var lues = recopiees.Where(colCasier.Contains).ToList();
            await using var r = await geste.LireAsync($"""
                SELECT TOP (1) {string.Join(", ", lues.Select(c => "c." + c))}
                FROM v2.DOSSIER_RCS AS d JOIN v2.ACTION_RCS AS a ON a.ACTRC_ID_DSRCS = d.DSSRC_ID_DSRCS
                JOIN v2.CASIER_JUDICIAIRE AS c ON c.CSRJD_ID_ACTRC = a.ACTRC_ID_ACTRC
                WHERE d.DSSRC_ID_RPRTR = @e ORDER BY c.CSRJD_ID_CSRJD
                """, ct, new SqlParameter("@e", entreprise));
            if (await r.ReadAsync(ct))
            {
                foreach (var c in lues) propose[c] = r[c] is DBNull ? null : r[c] is string s ? s.Trim() : r[c];
                return propose;
            }
        }
        // Une PC à débiteurs autres (DEBITEUR_AUTRE) : rien n'est proposé (:197-198).
        if ((await EditionsV2.ColonnesAsync(geste, "v2.DEBITEUR_AUTRE", ct)).Contains("DBTAT_ID_PRCLL")
            && await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.DEBITEUR_AUTRE WHERE DBTAT_ID_PRCLL = @pc", ct, new SqlParameter("@pc", idPc)) is int autres && autres > 0)
            return propose;
        // L'inscrit PP du dossier RCS (:199-219), sinon le non-inscrit (:220-236).
        var (table, prefixe, cle, valeurCle, prenoms) = dossier is not null && inscritPp
            ? ("v2.INSCRIT_PP", "INSPP", "INSPP_ID_DSRCS", dossier.Value, "INSPP_PRENOMS_ETAT_CIVIL")
            : dossier is null && nonInscrit is { } ni ? ("v2.NON_INSCRIT", "NINSC", "NINSC_ID_NINSC", ni, "NINSC_PRENOMS") : (null!, "", "", 0, "");
        if (table is null) return propose;
        var col = await EditionsV2.ColonnesAsync(geste, table, ct);
        var correspondance = new (string Source, string Cible)[]
        {
            ($"{prefixe}_PATRONYME", "CSRJD_PATRONYME"), ($"{prefixe}_NOM_USAGE", "CSRJD_NOM_USAGE"), (prenoms, "CSRJD_PRENOMS_ETAT_CIVIL"),
            ($"{prefixe}_DATE_NAISSANCE", "CSRJD_DATE_NAISSANCE"), ($"{prefixe}_DATE_NAISSANCE_NC", "CSRJD_DATE_NAISSANCE_NC"),
            ($"{prefixe}_LIEU_NAISSANCE", "CSRJD_LIEU_NAISSANCE"), ($"{prefixe}_DEPARTEMENT_NAISS", "CSRJD_DEPARTEMENT_NAISS"),
            ($"{prefixe}_ARROND_NAISSANCE", "CSRJD_ARROND_NAISSANCE"), ($"{prefixe}_PAYS", "CSRJD_PAYS"), ($"{prefixe}_NATIONALITE", "CSRJD_NATIONALITE"),
            ($"{prefixe}_ID_ADRBS", "CSRJD_ID_ADRBS"),
        }.Where(c => col.Contains(c.Source)).ToList();
        var sexe = col.Contains($"{prefixe}_CIVILITE") && (await EditionsV2.ColonnesAsync(geste, "v2.CIVILITE", ct)).Contains("R_CIVILITE_SEXE_MASCULIN")
            ? $"(SELECT TOP (1) CASE WHEN cv.R_CIVILITE_SEXE_MASCULIN = 1 THEN 'M' WHEN cv.R_CIVILITE_SEXE_FEMININ = 1 THEN 'F' END FROM v2.CIVILITE AS cv WHERE cv.R_CIVILITE_VALEUR = x.{prefixe}_CIVILITE)"
            : "CAST(NULL AS varchar(1))";
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) {string.Join(", ", correspondance.Select(c => $"x.{c.Source}").Append($"{sexe} AS Sexe"))}
            FROM {table} AS x WHERE x.{cle} = @v
            """, ct, new SqlParameter("@v", valeurCle)))
            if (await r.ReadAsync(ct))
            {
                foreach (var (source, cible) in correspondance)
                    if (r[source] is not DBNull) propose[cible] = r[source] is string s ? (s.Trim().Length > 0 ? s.Trim() : null) : r[source];
                if (r["Sexe"] is string sx) propose["CSRJD_SEXE"] = sx;
            }
        return propose;
    }
}
