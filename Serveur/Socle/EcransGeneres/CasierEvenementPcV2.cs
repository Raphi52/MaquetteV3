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
///     (EstSexeMasculin « M », _FEMININ « F ») et son adresse (CSRJD_ID_ADRBS). Pour un évènement déjà enregistré (un évènement à venir passé
///     en survenu), RIG v2 montre le bouton « Remplir le casier » (:175-180) qui fait ce même calcul : la V3 le fait d'office ;
///   - LA SAISIE de l'agent (DoInitZoneSaisie, :50-78) : chaque champ saisi remplace le proposé ;
///   - LE MODE FNIG des codes 4ECJNS, 5IG*, 5FP* (_AfficherFNIG, :108-150) : l'état FNIG « AEnvoyer » (le premier de la liste,
///     eCasierJudiciaireEtatFnig, CasierJudiciaireFnig.cs:349-353), l'état CJN « 1 », l'utilisateur (CSRJD_ID_UTLST) ; la date de naissance, le pays
///     de naissance et l'adresse deviennent obligatoires ;
///   - LES CONTRÔLES, au mot près quand RIG v2 en a un, AVANT toute écriture (le champ en rouge) : sexe, patronyme et prénoms obligatoires (Designer :121,
///     :133, :156) ; né en France : le département de naissance est obligatoire, 97 et 98 ont trois chiffres, le lieu et le département s'accordent
///     (VerifierDepartementNaissance, :262-290) ; un département fait naître en France (ultTBDepartementNaissance_ChangementValeur, :300-307) ; le pays
///     et la nationalité sont des valeurs de PAYS et NATIONALITE ; la date de naissance se lit ;
///   - L'ÉCRITURE (CasierJudiciaire.Sauve) : rcs.DemandeCasier, CASIER_JUDICIAIRE dans RIG v2, lié à l'évènement (CSRJD_ID_EVNPR), rang 1 (CSRJD_NUM_ORDRE, ChangementNumOrdre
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
        (ChampSexe, "Sexe"), (ChampPatronyme, "Patronyme"), (ChampNomUsage, "NomUsage"), (ChampPrenoms, "Prenoms"),
        (ChampLieu, "LieuNaissance"), (ChampArrondissement, "ArrondissementNaissance"), (ChampDepartement, "DepartementNaissance"),
        (ChampPays, "PaysNaissance"), (ChampNationalite, "Nationalite"), (ChampNomPere, "NomPere"), (ChampPrenomsPere, "PrenomsPere"),
        (ChampNomMere, "NomMere"), (ChampPrenomsMere, "PrenomsMere"),
    ];

    internal static readonly string[] Saisies = [.. Textes.Select(t => GesteEcran.Cle(Section, t.Champ)), GesteEcran.Cle(Section, ChampNaissance)];

    /// <summary>Le casier prévu, contrôlé : ses colonnes (sans l'évènement) et le mode FNIG.</summary>
    internal sealed record CasierPrevu(Dictionary<string, object?> Colonnes, bool Fnig)
    {
        public string Nom => $"{Colonnes.GetValueOrDefault("Patronyme")} {Colonnes.GetValueOrDefault("Prenoms")}".Trim();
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
        var valeurs = p.Pc ? await ProposeAsync(geste, p.Id, ct) : [];
        foreach (var (champ, colonne) in Textes)
            if ((geste.Valeur(Section, champ) ?? "").Trim() is { Length: > 0 } saisi) valeurs[colonne] = saisi;
        if ((geste.Valeur(Section, ChampNaissance) ?? "").Trim() is { Length: > 0 } texteNaissance)
        {
            if (!DateTime.TryParseExact(texteNaissance, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var naissance))
                return (null, Rouge(ChampNaissance, $"« {ChampNaissance} » : date illisible ({texteNaissance})."));
            valeurs["DateNaissance"] = naissance.Date;
        }
        string Texte(string colonne) => valeurs.GetValueOrDefault(colonne) is string s ? s.Trim() : "";

        // Les champs obligatoires (Designer :121, :133, :156).
        var sexe = Texte("Sexe").ToUpperInvariant();
        if (sexe.Length == 0) return (null, Rouge(ChampSexe, $"« {ChampSexe} » est obligatoire pour le casier judiciaire de l'évènement {code}."));
        if (sexe is not ("M" or "F")) return (null, Rouge(ChampSexe, $"« {ChampSexe} » : « M » ou « F » (pas « {Texte("Sexe")} »)."));
        // La saisie de l'agent prend la valeur de la liste (« M », « F ») ; un sexe recopié d'un casier RCS reste tel quel (RecopierFromCasier, :294-325 :
        // « m » et « f » dans des casiers d'évènement de RIG_DEV, 108133 et 107824).
        if ((geste.Valeur(Section, ChampSexe) ?? "").Trim().Length > 0) valeurs["Sexe"] = sexe;
        if (Texte("Patronyme").Length == 0) return (null, Rouge(ChampPatronyme, $"« {ChampPatronyme} » est obligatoire pour le casier judiciaire de l'évènement {code}."));
        if (Texte("Prenoms").Length == 0) return (null, Rouge(ChampPrenoms, $"« {ChampPrenoms} » est obligatoire pour le casier judiciaire de l'évènement {code}."));

        // Le département fait naître en France (:300-307) ; né en France : département obligatoire, 97/98 à trois chiffres, lieu et département accordés (:262-290).
        var departement = Texte("DepartementNaissance");
        if (departement.Length > 0) valeurs["PaysNaissance"] = "FRA";
        var pays = Texte("PaysNaissance").ToUpperInvariant();
        if (pays.Length > 0)
        {
            valeurs["PaysNaissance"] = pays;
            if (await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("PAYS"), pays, ct))
                return (null, Rouge(ChampPays, $"« {ChampPays} » : le pays « {pays} » n'existe pas dans la base du greffe (PAYS)."));
        }
        if (pays.Length > 0 && pays != "FRA") { valeurs["DepartementNaissance"] = null; departement = ""; }
        if (pays == "FRA")
        {
            if (departement.Length == 0)
                return (null, Rouge(ChampDepartement, "Le département de naissance est obligatoire pour les personnes nées en France."));
            if (departement is "97" or "98")
                return (null, Rouge(ChampDepartement, $"{departement} n'est pas un n° de département valide, compléter le n° avec un 3ème chiffre."));
            var lieu = Texte("LieuNaissance");
            if (lieu.Length > 0 && await DepotsPcV2.DepartementsCommuneAsync(geste, lieu.ToUpperInvariant(), ct) is { } departements
                && !departements.Contains(departement, StringComparer.OrdinalIgnoreCase))
                return (null, Rouge(ChampLieu, "Lieu de naissance et département incompatibles."));
        }
        if (Texte("Nationalite").ToUpperInvariant() is { Length: > 0 } nationalite)
        {
            valeurs["Nationalite"] = nationalite;
            if (await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("NATIONALITE"), nationalite, ct))
                return (null, Rouge(ChampNationalite, $"« {ChampNationalite} » : la nationalité « {nationalite} » n'existe pas dans la base du greffe (NATIONALITE)."));
        }

        // Le mode FNIG (:117-145) : l'état FNIG « AEnvoyer », l'état CJN « 1 », l'utilisateur ; date de naissance, pays et adresse obligatoires.
        var fnig = Fnig(code);
        if (fnig)
        {
            if (valeurs.GetValueOrDefault("DateNaissance") is not DateTime)
                return (null, Rouge(ChampNaissance, $"« {ChampNaissance} » est obligatoire pour un casier envoyé au FNIG (code {code})."));
            if (pays.Length == 0)
                return (null, Rouge(ChampPays, $"« {ChampPays} » est obligatoire pour un casier envoyé au FNIG (code {code})."));
            if (valeurs.GetValueOrDefault("IdAdresse") is not int)
                return (null, Rouge(ChampPatronyme, $"Un casier envoyé au FNIG (code {code}) exige l'adresse de la personne (RIG v2 : « Adresse », obligatoire) : la V3 la reprend " +
                                                    $"de l'inscrit ou du non-inscrit de {p.EnMots}, qui n'en a pas. Complétez son adresse, puis enregistrez l'évènement."));
            valeurs["EtatFnig"] = "AEnvoyer";
            valeurs["Etat"] = "1";
            if (await DemandeClotureeV2.UtilisateurV2Async(geste, ct) is { } utilisateur)
                valeurs["IdCompte"] = await RelancesRsurv.Scalaire(geste, "SELECT Id FROM soc.Compte WHERE IdV2 = @u", ct, new SqlParameter("@u", utilisateur));
        }
        valeurs.TryAdd("Ordre", 1);
        return (new CasierPrevu(valeurs, fnig), null);
    }

    /// <summary>ÉCRIT le casier prévu sur l'évènement <paramref name="idEvenement"/> (CasierJudiciaire.Sauve). Rend son id et sa trace.</summary>
    internal static async Task<(int Id, TraceGeste Trace)> EcrireAsync(GesteEnCours geste, CasierPrevu c, int idEvenement, string code, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, object?>(c.Colonnes)
        {
            ["IdEvenement"] = idEvenement, ["NumeroSource"] = Guid.NewGuid().ToString().ToUpperInvariant(), ["CreeLe"] = geste.Maintenant,
        };
        var id = await CasiersRcs.CreerAsync(geste, null, valeurs, ct);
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
        var inscritPp = dossier is { } d
            && await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM rcs.InscritPhysique WHERE IdDossier = @d", ct, new SqlParameter("@d", d)) is int n && n > 0;
        if (!inscritPp && nonInscrit is null) return propose;

        // Le premier casier d'une action RCS d'un dossier de l'entreprise (:186-193), recopié par RecopierFromCasier (:294-325).
        string[] recopiees = ["Ordre", "Sexe", "Patronyme", "Prenoms", "NomUsage", "DateNaissance",
                              "NaissanceNonControlee", "LieuNaissance", "DepartementNaissance", "ArrondissementNaissance",
                              "PaysNaissance", "NomPere", "PrenomsPere", "NomMere", "PrenomsMere", "Nationalite"];
        {
            await using var r = await geste.LireAsync($"""
                SELECT TOP (1) {string.Join(", ", recopiees.Select(c => "c." + c))}
                FROM rcs.Dossier AS d JOIN rcs.Action AS a ON a.IdDossier = d.Id
                JOIN {CasiersRcs.Vue} AS c ON c.IdAction = a.Id
                WHERE d.IdIdentite = @e AND d.Genre = 'Rcs' ORDER BY c.Id
                """, ct, new SqlParameter("@e", entreprise));
            if (await r.ReadAsync(ct))
            {
                foreach (var c in recopiees) propose[c] = r[c] is DBNull ? null : r[c] is string s ? s.Trim() : r[c];
                return propose;
            }
        }
        // Une PC à débiteurs autres (DEBITEUR_AUTRE) : rien n'est proposé (:197-198).
        if ((await EditionsV2.ColonnesAsync(geste, "v2.DEBITEUR_AUTRE", ct)).Contains("DBTAT_ID_PRCLL")
            && await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.DEBITEUR_AUTRE WHERE DBTAT_ID_PRCLL = @pc", ct, new SqlParameter("@pc", idPc)) is int autres && autres > 0)
            return propose;
        // L'inscrit PP du dossier RCS (:199-219), sinon le non-inscrit (:220-236).
        var (table, cle, valeurCle) = dossier is not null && inscritPp ? ("rcs.InscritPhysique", "IdDossier", dossier.Value)
            : dossier is null && nonInscrit is { } ni ? ("rcs.NonInscrit", "Id", ni) : (null!, "", 0);
        if (table is null) return propose;
        var col = await EditionsV2.ColonnesAsync(geste, table, ct);
        var correspondance = new (string Source, string Cible)[]
        {
            ("Patronyme", "Patronyme"), ("NomUsage", "NomUsage"), ("Prenoms", "Prenoms"), ("DateNaissance", "DateNaissance"),
            ("NaissanceNonControlee", "NaissanceNonControlee"), ("LieuNaissance", "LieuNaissance"), ("DepartementNaissance", "DepartementNaissance"),
            ("ArrondissementNaissance", "ArrondissementNaissance"), ("PaysNaissance", "PaysNaissance"), ("Nationalite", "Nationalite"),
            (cle == "IdDossier" ? "IdAdresseDomicile" : "IdAdresse", "IdAdresse"),
        }.Where(c => col.Contains(c.Source)).ToList();
        var sexe = col.Contains("Civilite") && (await EditionsV2.ColonnesAsync(geste, "ref.Civilite", ct)).Contains("EstSexeMasculin")
            ? $"(SELECT TOP (1) CASE WHEN cv.EstSexeMasculin = 1 THEN 'M' WHEN cv.EstSexeFeminin = 1 THEN 'F' END FROM ref.Civilite AS cv WHERE cv.Code = x.Civilite)"
            : "CAST(NULL AS varchar(1))";
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) {string.Join(", ", correspondance.Select(c => $"x.{c.Source}").Append($"{sexe} AS Sexe"))}
            FROM {table} AS x WHERE x.{cle} = @v
            """, ct, new SqlParameter("@v", valeurCle)))
            if (await r.ReadAsync(ct))
            {
                foreach (var (source, cible) in correspondance)
                    if (r[source] is not DBNull) propose[cible] = r[source] is string s ? (s.Trim().Length > 0 ? s.Trim() : null) : r[source];
                if (r["Sexe"] is string sx) propose["Sexe"] = sx;
            }
        return propose;
    }
}
