using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using Debiteur = RigV3.Serveur.Socle.EcransGeneres.InscriptionsMasseV2.Debiteur;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « SURVEILLANCES REÇUES » (INS_S ; lot 6 du plan-30d57fd7, 25/12/2026) : un organisme de renseignement commercial demande, par fichier, à être tenu au courant des privilèges pris sur une
/// entreprise. L'agent dit de quelle entreprise du greffe il s'agit, ou rejette ; toutes décidées, le lot se valide dans RIG. 278 lots validés à Grenoble depuis 2025 (RIG_DEV).
///
/// SOURCE (D:\RigApplication\Source) : RCS\Exe\Surveillance des inscriptions\frmDebiteurs.vb, et ses procédures (BaseDeDonnées\RigDatabase\dbo\Stored Procedures\EdiIs*.sql). La réception du
/// fichier : Socle\Echanges\InscriptionsRecues.cs. L'écran est celui des inscriptions en masse (EcranInscriptionsMasse.tsx) : même contrôle ligne à ligne, mêmes rubriques.
///
/// LE PRIVILÈGE (EDI_IS_CATALOGUE, selon le code demandé) : « G », général, se surveille sur toute l'entreprise, à l'adresse où elle l'est déjà s'il y en a une ; « S », spécifique, à l'adresse
/// retenue. Le couple entreprise et adresse surveillé est DEBITEUR_TRANSCOD_NUMDEB : son numéro est ce que l'organisme reçoit.
///
/// L'ÉTAT DU LOT : A à traiter, T traité, V validé dans RIG, E émis. RIG v2 passe un lot validé à « émis » le soir même, en renvoyant ses décisions à l'organisme (EdiOld\DLL\EdiExtracteurSurvInscr) ; pas encore refait (lot 17 du
/// plan-30d57fd7) : la V3 garde le lot « validé » et ne prétend pas l'avoir envoyé. ÉCART VOULU : l'arrivée d'une validation a son numéro ; chez RIG v2 il est vide (278 sur 278 depuis 2025).
/// </summary>
internal static class SurveillancesRecuesV2
{
    internal const string CodeProcedure = "PROC_INS_S", CodeProcessus = "INS_S", Libelle = "surveillance des inscriptions", Ecran = "Surveillances reçues";
    internal const char PrefixeLot = 'L', PrefixeSurveillance = 'S';

    internal sealed record Lot(int Id, string Numero, string Etat, DateTime? Arrive, string Client)
    {
        public bool Fige => Etat is "V" or "E";
    }

    internal sealed record Recue(int Id, int IdLot, string Numero, string Reference, DateTime? Demandee, string Catalogue, string Privilege, string Etat, string Mouvement, string LibelleMotif, string Siren,
                                 string Denomination, int? IdAdresse, int? IdEntreprise, bool EntrepriseConnue, int? IdAdresseCible, string NomEntreprise)
    {
        public bool General => Privilege == "G";
    }

    internal static string LibelleEtat(string etat) => etat switch { "A" => "À traiter", "T" => "Traité, à valider", "V" => "Validé", "E" => "Émis", _ => etat };
    internal static string EtatEcran(string etat) => etat switch { "A" => "AFaire", "T" => "EnCours", "V" => "Validee", _ => "Emis" };
    internal static string LibellePrivilege(string type) => type switch { "G" => "Privilège général", "S" => "Privilège spécifique", _ => "Type de privilège inconnu" };

    internal static int? Identifiant(string? id, char prefixe) => InscriptionsMasseV2.Identifiant(id, prefixe);

    internal static async Task<List<Lot>> LotsAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var lots = new List<Lot>();
        await using var r = await LectureV2.LireAsync(cn, tx, """
            SELECT ISLOT_ID_ISLOT, ISLOT_NUMERO_EDI, ISLOT_ETAT_TRAITEMENT, ISLOT_DATE_ARRIVEE, ISLOT_NOM_CLIENT FROM v2.EDI_IS_LOT WHERE ISLOT_ID_ISLOT IN (SELECT CONVERT(int, value) FROM OPENJSON(@ids))
            ORDER BY ISLOT_DATE_ARRIVEE, ISLOT_NOM_CLIENT, ISLOT_NUMERO_EDI
            """, ct, new SqlParameter("@ids", $"[{string.Join(',', ids)}]"));
        while (await r.ReadAsync(ct)) lots.Add(new(r.GetInt32(0), T(r, "ISLOT_NUMERO_EDI"), T(r, "ISLOT_ETAT_TRAITEMENT"), FormeLigne.DateDe(r, "ISLOT_DATE_ARRIVEE"), T(r, "ISLOT_NOM_CLIENT")));
        return lots;
    }

    /// <summary>EdiIsChargerDebiteur.sql : les surveillances d'un lot, ou une seule.</summary>
    internal static async Task<List<Recue>> RecuesAsync(SqlConnection cn, SqlTransaction? tx, int id, bool parLot, CancellationToken ct)
    {
        var recues = new List<Recue>();
        await using var r = await LectureV2.LireAsync(cn, tx, $"""
            SELECT d.*, c.ISCAT_TYPE_PRIVILEGE, m.ISREJ_LIBELLE, e.Id AS Entreprise, COALESCE(NULLIF(e.Denomination, ''), LTRIM(CONCAT(e.Patronyme, ' ', e.Prenom))) AS NomEntreprise
            FROM v2.EDI_IS_DEBITEUR AS d LEFT JOIN v2.EDI_IS_CATALOGUE AS c ON c.ISCAT_CODE_CATALOGUE = d.ISDEB_CODE_CATALOGUE_IP LEFT JOIN v2.EDI_IS_MOTIF_REJET AS m ON m.ISREJ_VALEUR = d.ISDEB_TYPE_MOUVEMENT
            LEFT JOIN rcs.Identite AS e ON e.Id = d.ISDEB_ID_RPRTR WHERE d.{(parLot ? "ISDEB_ID_ISLOT" : "ISDEB_ID_ISDEB")} = @id ORDER BY d.ISDEB_ID_ISDEB
            """, ct, new SqlParameter("@id", id));
        while (await r.ReadAsync(ct))
            recues.Add(new((int)r["ISDEB_ID_ISDEB"], (int)r["ISDEB_ID_ISLOT"], T(r, "ISDEB_NUM_SURVEILLANCE"), T(r, "ISDEB_REF_CLIENT"), FormeLigne.DateDe(r, "ISDEB_DATE_DEMANDE"), T(r, "ISDEB_CODE_CATALOGUE_IP"),
                T(r, "ISCAT_TYPE_PRIVILEGE"), T(r, "ISDEB_ETAT_TRAITEMENT"), T(r, "ISDEB_TYPE_MOUVEMENT"), T(r, "ISREJ_LIBELLE"), T(r, "ISDEB_SIREN"), T(r, "ISDEB_DENOMINATION"), r["ISDEB_ID_ADRBS"] as int?,
                r["ISDEB_ID_RPRTR"] as int?, r["Entreprise"] is int, r["ISDEB_ID_ADRBS_CIBLE"] as int?, T(r, "NomEntreprise")));
        return recues;
    }

    private static string T(SqlDataReader r, string colonne) => FormeLigne.Texte(r, colonne).Trim();
}

/// <summary>Les gestes : « Enregistrer la décision » sur une surveillance (EdiIsUpdateDebiteur.sql), « Valider le lot dans RIG » (EdiIsInsertAffaireArriveeDemandeLigneRappGene.sql).</summary>
internal sealed class EcrivainSurveillancesRecues : IEcrivainEcran
{
    // Les messages de frmDebiteurs.vb, VerifierElementObligatoire.
    internal const string DebiteurAChoisir = "Un débiteur doit être sélectionné dans la liste ou la case « Nouvelle entreprise » cochée", MotifAChoisir = "Le motif du rejet doit être renseigné";
    private const string Existante = "02", Creee = "03";

    public string Procedure => SurveillancesRecuesV2.CodeProcedure;
    public string Ecran => SurveillancesRecuesV2.Ecran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom switch
    {
        EcrivainInscriptionsMasse.Decider => DeciderAsync(geste, ct),
        EcrivainInscriptionsMasse.Valider => ValiderAsync(geste, ct),
        var autre => Task.FromResult(IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {autre}.")),
    };

    private static async Task<IssueGeste> DeciderAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var idTexte] || SurveillancesRecuesV2.Identifiant(idTexte, SurveillancesRecuesV2.PrefixeSurveillance) is not { } id
            || (await SurveillancesRecuesV2.RecuesAsync(geste.Base, geste.Transaction, id, false, ct)).SingleOrDefault() is not { } s
            || (await SurveillancesRecuesV2.LotsAsync(geste.Base, geste.Transaction, [s.IdLot], ct)).SingleOrDefault() is not { } lot)
            return IssueGeste.Refuser("La surveillance reçue n'est plus dans la base du greffe : relisez la liste.");
        if (lot.Fige) return IssueGeste.Refuser($"Le lot {lot.Numero} est {SurveillancesRecuesV2.LibelleEtat(lot.Etat).ToLowerInvariant()} : ses surveillances ne se modifient plus.");

        const string deb = EcrivainInscriptionsMasse.SectionDebiteur, dec = EcrivainInscriptionsMasse.SectionDecision;
        var erreurs = new List<ChampEnErreur>();
        string S(string section, string champ) => CreationV2.Saisi(geste, section, champ);
        void Rouge(string section, string champ, string message) => erreurs.Add(IssueGeste.Champ(section, champ, message));
        var decision = S(dec, EcrivainInscriptionsMasse.ChampDecision);
        var accepte = decision == EcrivainInscriptionsMasse.Acceptee;
        if (!accepte && decision != EcrivainInscriptionsMasse.Rejetee) Rouge(dec, EcrivainInscriptionsMasse.ChampDecision, CreationV2.Obligatoire(EcrivainInscriptionsMasse.ChampDecision));
        string? motif = null;
        if (decision == EcrivainInscriptionsMasse.Rejetee)
        {
            var saisi = S(dec, EcrivainInscriptionsMasse.ChampMotif).Split(" · ", 2)[0].Trim();
            await using var r = await geste.LireAsync("SELECT RTRIM(ISREJ_VALEUR) FROM v2.EDI_IS_MOTIF_REJET WHERE ISREJ_VALEUR = @m", ct, new SqlParameter("@m", saisi));
            if (await r.ReadAsync(ct)) motif = r.GetString(0);
            else Rouge(dec, EcrivainInscriptionsMasse.ChampMotif, MotifAChoisir);
        }
        var nouvelle = EditionsRcsV2.Coche(S(deb, EcrivainInscriptionsMasse.ChampNouvelle));
        var (civilite, patronyme, prenoms) = (S(deb, EcrivainInscriptionsMasse.ChampCivilite), S(deb, EcrivainInscriptionsMasse.ChampPatronyme), S(deb, EcrivainInscriptionsMasse.ChampPrenoms));
        var pm = civilite == "PM";
        var designation = S(deb, EcrivainInscriptionsMasse.ChampDenomination) is { Length: > 0 } d ? d : s.Denomination;
        var siren = (geste.Valeur(deb, EcrivainInscriptionsMasse.ChampSiren) ?? s.Siren).Replace(" ", "", StringComparison.Ordinal);
        int? entreprise = null, adresse = s.IdAdresse;
        if (accepte)
        {
            if (S(deb, EcrivainInscriptionsMasse.ChampAdresse) is { Length: > 0 } saisie)
            {
                adresse = int.TryParse(saisie, NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : null;
                await using var r = await geste.LireAsync("SELECT 1 FROM rcs.Adresse WHERE Id = @a", ct, new SqlParameter("@a", (object?)adresse ?? DBNull.Value));
                if (!await r.ReadAsync(ct)) Rouge(deb, EcrivainInscriptionsMasse.ChampAdresse, "L'adresse retenue n'est plus dans la base du greffe.");
            }
            if (adresse is null) Rouge(deb, EcrivainInscriptionsMasse.ChampAdresse, "La surveillance n'a pas d'adresse : choisissez celle d'une entreprise du greffe.");
            var choix = S(deb, EcrivainInscriptionsMasse.ChampEntreprise);
            if (nouvelle == choix.Length > 0) Rouge(deb, EcrivainInscriptionsMasse.ChampEntreprise, DebiteurAChoisir);
            else if (!nouvelle && (entreprise = await EcrivainInscriptionsMasse.EntrepriseAsync(geste, choix, ct)) is null)
                Rouge(deb, EcrivainInscriptionsMasse.ChampEntreprise, "L'entreprise retenue n'est plus dans la base du greffe : cherchez-la de nouveau.");
            if (nouvelle)
            {
                if (civilite is "" or "ND") Rouge(deb, EcrivainInscriptionsMasse.ChampCivilite, "La civilité doit être renseignée");
                else await using (var r = await geste.LireAsync("SELECT 1 FROM ref.Civilite WHERE Code = @c", ct, new SqlParameter("@c", civilite)))
                    if (!await r.ReadAsync(ct)) Rouge(deb, EcrivainInscriptionsMasse.ChampCivilite, $"La civilité « {civilite} » n'existe pas.");
                if (pm && designation.Length is 0 or > 500) Rouge(deb, EcrivainInscriptionsMasse.ChampDenomination, designation.Length == 0 ? "La désignation doit être renseignée" : "« Dénomination » dépasse 500 caractères.");
                if (!pm && patronyme.Length is 0 or > 70) Rouge(deb, EcrivainInscriptionsMasse.ChampPatronyme, patronyme.Length == 0 ? "Le patronyme doit être renseigné" : "« Patronyme » dépasse 70 caractères.");
                if (!pm && prenoms.Length is 0 or > 62) Rouge(deb, EcrivainInscriptionsMasse.ChampPrenoms, prenoms.Length == 0 ? "Le prénom doit être renseigné" : "« Prénoms » dépasse 62 caractères.");
                if (siren.Length > 0 && siren != s.Siren && (siren.Length != 9 || !siren.All(char.IsAsciiDigit))) Rouge(deb, EcrivainInscriptionsMasse.ChampSiren, "Numéro de Siren invalide.");
            }
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        int? surveille = null;
        if (accepte)
        {
            if (nouvelle)
            {
                // ConstruireDesignation : le nom d'une personne est son patronyme et ses prénoms.
                var (creee, refus) = await EcrivainInscriptionsMasse.CreerEntrepriseAsync(geste, siren.Length > 9 ? siren[..9] : siren, civilite, pm ? designation : $"{patronyme} {prenoms}", patronyme, prenoms, "", "", adresse!.Value, ct,
                    SurveillancesRecuesV2.CodeProcessus);
                if (creee is null) return IssueGeste.Refuser(refus!);
                entreprise = creee;
            }
            // Un privilège général prend l'adresse où l'entreprise est déjà surveillée (RIG v2 : « TOP 1 » sans tri, donc l'ordre de son index, le plus petit numéro d'adresse ; 225 sur 225) ; un spécifique, celle que l'agent a retenue.
            await using (var r = await geste.LireAsync($"""
                SELECT TOP (1) DEB_TRSCOD_ID_TRSCOD, DEB_TRSCOD_ID_ADRBS FROM v2.DEBITEUR_TRANSCOD_NUMDEB WITH (UPDLOCK, HOLDLOCK) WHERE DEB_TRSCOD_ID_ENTRP = @e {(s.General ? "" : "AND DEB_TRSCOD_ID_ADRBS = @a")}
                ORDER BY DEB_TRSCOD_ID_ADRBS, DEB_TRSCOD_ID_TRSCOD
                """, ct, new SqlParameter("@e", entreprise!.Value), new SqlParameter("@a", adresse!.Value)))
                if (await r.ReadAsync(ct)) (surveille, adresse) = (r.GetInt32(0), r.IsDBNull(1) ? adresse : r.GetInt32(1));
            surveille ??= await geste.InsererAsync("v2.DEBITEUR_TRANSCOD_NUMDEB", "DEB_TRSCOD_ID_TRSCOD", new Dictionary<string, object?> { ["DEB_TRSCOD_ID_ENTRP"] = entreprise, ["DEB_TRSCOD_ID_ADRBS"] = adresse }, ct);
        }
        await geste.EcrireAsync("""
            UPDATE v2.EDI_IS_DEBITEUR SET ISDEB_ID_RPRTR = @e, ISDEB_ID_ADRBS_CIBLE = @a, ISDEB_ID_TRSCOD = @t, ISDEB_ETAT_TRAITEMENT = @etat, ISDEB_TYPE_MOUVEMENT = @m WHERE ISDEB_ID_ISDEB = @id
            """, ct, new SqlParameter("@e", (object?)entreprise ?? DBNull.Value), new SqlParameter("@a", accepte ? adresse!.Value : DBNull.Value), new SqlParameter("@t", (object?)surveille ?? DBNull.Value),
            new SqlParameter("@etat", accepte ? "V" : "N"), new SqlParameter("@m", accepte ? nouvelle ? Creee : Existante : motif!), new SqlParameter("@id", id));
        // EdiIsUpdateLotTraite.sql : plus aucune surveillance en attente.
        await geste.EcrireAsync("UPDATE v2.EDI_IS_LOT SET ISLOT_ETAT_TRAITEMENT = 'T' WHERE ISLOT_ID_ISLOT = @l AND NOT EXISTS (SELECT 1 FROM v2.EDI_IS_DEBITEUR WHERE ISDEB_ID_ISLOT = @l AND ISDEB_ETAT_TRAITEMENT = 'A')", ct,
            new SqlParameter("@l", lot.Id));
        var restantes = (await SurveillancesRecuesV2.RecuesAsync(geste.Base, geste.Transaction, lot.Id, true, ct)).Count(x => x.Etat == "A");
        return IssueGeste.Ecrit($"Surveillance {s.Numero} {decision.ToLowerInvariant()}{(accepte && nouvelle ? ", nouvelle entreprise créée" : "")}. " +
            (restantes == 0 ? $"Le lot {lot.Numero} est traité : il peut être validé dans RIG." : $"Il reste {restantes} surveillance{(restantes > 1 ? "s" : "")} à traiter dans le lot {lot.Numero}."), [idTexte],
            new TraceGeste("demande", $"la surveillance reçue {s.Numero} du lot {lot.Numero}", id.ToString(CultureInfo.InvariantCulture), "a modifie", new { s.Etat, s.IdEntreprise },
                new { Decision = decision, Motif = motif, Entreprise = entreprise, Adresse = accepte ? adresse : null }));
    }

    private static async Task<IssueGeste> ValiderAsync(GesteEnCours geste, CancellationToken ct)
    {
        int[] ids = [.. geste.Demande.Ids.Select(i => SurveillancesRecuesV2.Identifiant(i, SurveillancesRecuesV2.PrefixeLot)).OfType<int>().Distinct()];
        var lots = await SurveillancesRecuesV2.LotsAsync(geste.Base, geste.Transaction, ids, ct);
        if (ids.Length == 0 || lots.Count != ids.Length) return IssueGeste.Refuser("Un lot n'est plus dans la base du greffe : relisez la liste.");
        static string Cle(SurveillancesRecuesV2.Lot l) => SurveillancesRecuesV2.PrefixeLot + l.Id.ToString(CultureInfo.InvariantCulture);
        var rouges = lots.Where(l => l.Etat != "T").Select(l => IssueGeste.Ligne(Cle(l), l.Fige ? $"Le lot {l.Numero} est déjà {SurveillancesRecuesV2.LibelleEtat(l.Etat).ToLowerInvariant()}."
            : $"Le lot {l.Numero} a encore des surveillances à traiter.")).ToList();
        var bons = lots.Where(l => l.Etat == "T").ToList();
        if (bons.Count == 0) return IssueGeste.Refuser([.. rouges]);
        var traces = new List<TraceGeste>();
        foreach (var lot in bons)
        {
            var (demande, refus) = await CreationV2.CreerDemandeAsync(geste, SurveillancesRecuesV2.CodeProcessus, "V", ct);
            if (demande is null) return IssueGeste.Refuser(refus!);
            var (_, refusArrivee) = await CreationV2.EnregistrerDemandeAsync(geste, demande.Id, SurveillancesRecuesV2.CodeProcessus, "V", ct);
            if (refusArrivee is not null) return IssueGeste.Refuser(refusArrivee);
            SqlParameter[] P() => [new("@nom", $"Validation du lot n° {lot.Numero}"), new("@lot", lot.Numero), new("@libelle", SurveillancesRecuesV2.Libelle), new("@le", geste.Maintenant), new("@id", demande.Id),
                new("@affaire", demande.IdAffaire), new("@islot", lot.Id)];
            await geste.EcrireAsync("""
                UPDATE v2.DEMANDE SET DMND_NOM = @nom, DMND_LES_NUMEROS = @lot, DMND_LIBELLE = @libelle, DMND_LIBELLE_ECRAN = @libelle, DMND_FOCUS = 1, DMND_ETAT_PROSS = '1', DMND_ARRIVEE_SAISIE = 0, DMND_EDITION = 0,
                    DMND_INHIBEE = 0, DMND_FACTURE = 0, DMND_DATE_VALIDATION = @le WHERE DMND_ID_DMND = @id
                """, ct, P());
            await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = @libelle, AFFRE_ID_UTLST_CREATION = (SELECT DMND_ID_UTLST FROM v2.DEMANDE WHERE DMND_ID_DMND = @id) WHERE AFFRE_ID_AFFRE = @affaire", ct, P());
            await geste.EcrireAsync("UPDATE v2.ARRIVEE SET ARRV_NOM = @libelle WHERE ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM v2.DEMANDE WHERE DMND_ID_DMND = @id)", ct, P());
            await geste.EcrireAsync("UPDATE v2.EDI_IS_LOT SET ISLOT_ETAT_TRAITEMENT = 'V', ISLOT_ID_DMND = @id, ISLOT_ID_UTLST = (SELECT DMND_ID_UTLST FROM v2.DEMANDE WHERE DMND_ID_DMND = @id) WHERE ISLOT_ID_ISLOT = @islot", ct, P());
            traces.Add(new TraceGeste("demande", $"le lot de surveillances {lot.Numero}", lot.Id.ToString(CultureInfo.InvariantCulture), "a modifie", new { Etat = SurveillancesRecuesV2.LibelleEtat(lot.Etat) },
                new { Etat = SurveillancesRecuesV2.LibelleEtat("V"), Demande = demande.Numero }));
        }
        return new IssueGeste.Fait($"{(bons.Count > 1 ? "Lots" : "Lot")} n° {string.Join(", ", bons.Select(l => l.Numero))} validé{(bons.Count > 1 ? "s" : "")} dans RIG.", [.. traces], [.. bons.Select(Cle)]) { Erreurs = [.. rouges] };
    }
}

/// <summary>La liste des lots (EdiIsChargerLot.sql) et les fiches « L12 » (le lot), « S34 » (une surveillance et les entreprises qui lui ressemblent), « S34|carrefour » (cherchées sur ce texte).</summary>
internal sealed class LecteurSurveillancesRecues : IRechercheEcran, IFicheEcran
{
    private const string Groupe = "Lots de surveillances";
    private const string CritereLot = "N° lot", CritereSiren = "SIREN", CritereDepuis = "Date d'arrivée à partir du", CritereJusqua = "Date d'arrivée jusqu'au", CritereEtat = "État du lot";

    public string Procedure => SurveillancesRecuesV2.CodeProcedure;
    public IReadOnlyCollection<string> Criteres { get; } = [CritereLot, CritereSiren, CritereDepuis, CritereJusqua, CritereEtat];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => ListeAsync(baseGreffe, "l.ISLOT_ETAT_TRAITEMENT IN ('A', 'T')", plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (conditions, parametres) = (new List<string>(), new List<SqlParameter>());
        void Si(string? valeur, string condition, string nom, Func<string, object> lire)
        {
            if (string.IsNullOrWhiteSpace(valeur)) return;
            conditions.Add(condition);
            parametres.Add(new SqlParameter(nom, lire(valeur.Trim())));
        }
        const string dansLot = "EXISTS (SELECT 1 FROM v2.EDI_IS_DEBITEUR AS d WHERE d.ISDEB_ID_ISLOT = l.ISLOT_ID_ISLOT AND ";
        Si(recherche.Critere(CritereLot), "l.ISLOT_NUMERO_EDI IN (SELECT value FROM OPENJSON(@lots))", "@lots", v => System.Text.Json.JsonSerializer.Serialize(v.Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries)));
        Si(recherche.Critere(CritereSiren), dansLot + "d.ISDEB_SIREN = @siren)", "@siren", v => v.Replace(" ", "", StringComparison.Ordinal));
        Si(recherche.Critere(CritereDepuis), "l.ISLOT_DATE_ARRIVEE >= @depuis", "@depuis", v => CreationV2.Date(v) ?? DateTime.MaxValue);
        Si(recherche.Critere(CritereJusqua), "l.ISLOT_DATE_ARRIVEE <= @jusqua", "@jusqua", v => CreationV2.Date(v) ?? new DateTime(1753, 1, 1));
        Si(recherche.Critere(CritereEtat), "l.ISLOT_ETAT_TRAITEMENT = @etat", "@etat", v => new[] { "A", "T", "V", "E" }.FirstOrDefault(e => SurveillancesRecuesV2.LibelleEtat(e) == v) ?? "");
        Si(recherche.Texte, "(l.ISLOT_NUMERO_EDI LIKE @texte OR l.ISLOT_NOM_CLIENT LIKE @texte OR " + dansLot + "(d.ISDEB_NUM_SURVEILLANCE LIKE @texte OR d.ISDEB_DENOMINATION LIKE @texte OR d.ISDEB_SIREN LIKE @texte)))", "@texte", FormeLigne.Contient);
        return conditions.Count == 0 ? LireAsync(baseGreffe, aujourdhui, plafond, ct) : ListeAsync(baseGreffe, string.Join(" AND ", conditions), plafond, ct, [.. parametres]);
    }

    private static Task<LignesLues> ListeAsync(SqlConnection baseGreffe, string filtre, int plafond, CancellationToken ct, params SqlParameter[] parametres) => LectureEcran.LireAsync(baseGreffe, $"""
        SELECT x.*, n.*, u.Login FROM (SELECT TOP (@plafond) l.*, COUNT(*) OVER () AS Total FROM v2.EDI_IS_LOT AS l WHERE {filtre} ORDER BY l.ISLOT_DATE_ARRIVEE, l.ISLOT_NOM_CLIENT, l.ISLOT_NUMERO_EDI) AS x
        CROSS APPLY (SELECT ISNULL(SUM(CASE WHEN d.ISDEB_ETAT_TRAITEMENT = 'A' THEN 1 ELSE 0 END), 0) AS EnAttente, ISNULL(SUM(CASE WHEN d.ISDEB_ETAT_TRAITEMENT = 'V' THEN 1 ELSE 0 END), 0) AS Acceptees,
            ISNULL(SUM(CASE WHEN d.ISDEB_ETAT_TRAITEMENT = 'N' THEN 1 ELSE 0 END), 0) AS Rejetees FROM v2.EDI_IS_DEBITEUR AS d WHERE d.ISDEB_ID_ISLOT = x.ISLOT_ID_ISLOT) AS n
        OUTER APPLY (SELECT TOP (1) CompteWindows AS Login FROM soc.Compte WHERE IdV2 = x.ISLOT_ID_UTLST ORDER BY Id) AS u ORDER BY x.ISLOT_DATE_ARRIVEE, x.ISLOT_NOM_CLIENT, x.ISLOT_NUMERO_EDI
        """, r =>
    {
        string T(string c) => FormeLigne.Texte(r, c).Trim();
        static string Accord(string nombre, string mot) => $"{nombre} {mot}{(nombre is "0" or "1" ? "" : "s")}";
        var (numero, client, etat, arrive) = (T("ISLOT_NUMERO_EDI"), T("ISLOT_NOM_CLIENT"), T("ISLOT_ETAT_TRAITEMENT"), FormeLigne.DateDe(r, "ISLOT_DATE_ARRIVEE"));
        return new LigneLue(FormeLigne.Joindre(numero, client), FormeLigne.Joindre(FormeLigne.Date(arrive), $"{T("EnAttente")} à traiter", Accord(T("Acceptees"), "acceptée"), Accord(T("Rejetees"), "rejetée")), Groupe,
            SurveillancesRecuesV2.EtatEcran(etat), [])
        {
            Id = SurveillancesRecuesV2.PrefixeLot + T("ISLOT_ID_ISLOT"), Valeurs = [numero, client, FormeLigne.DateFiche(arrive), T("EnAttente"), T("Acceptees"), T("Rejetees"), T("Login")],
            Filtres = new Dictionary<string, string> { [CritereEtat] = SurveillancesRecuesV2.LibelleEtat(etat) },
        };
    }, ct, [.. parametres, new SqlParameter("@plafond", plafond)]);

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        var parties = id.Split('|', 2);
        return SurveillancesRecuesV2.Identifiant(parties[0], SurveillancesRecuesV2.PrefixeLot) is { } lot ? await FicheLotAsync(baseGreffe, id, lot, ct)
            : SurveillancesRecuesV2.Identifiant(parties[0], SurveillancesRecuesV2.PrefixeSurveillance) is { } recue ? await FicheRecueAsync(baseGreffe, id, recue, parties.ElementAtOrDefault(1)?.Trim(), ct) : null;
    }

    private async Task<FicheEcran?> FicheLotAsync(SqlConnection cn, string id, int idLot, CancellationToken ct)
    {
        if ((await SurveillancesRecuesV2.LotsAsync(cn, null, [idLot], ct)).SingleOrDefault() is not { } lot) return null;
        var recues = await SurveillancesRecuesV2.RecuesAsync(cn, null, idLot, true, ct);
        return new FicheEcran(Procedure, id, FormeLigne.Joindre(lot.Numero, lot.Client),
        [
            new SectionFiche(LecteurInscriptionsMasse.SectionLot, [new("N° lot", lot.Numero), new("Créancier", lot.Client), new("Date d'arrivée", FormeLigne.DateFiche(lot.Arrive)), new("État", SurveillancesRecuesV2.LibelleEtat(lot.Etat))]),
            new SectionFiche(LecteurInscriptionsMasse.SectionLignes,
            [
                new("Inscriptions", "")
                {
                    Colonnes = ["Identifiant", "N° reçu", "Type", "Débiteur", "SIREN", "Montant", "Décision", "N° inscription", "N° demande", "Motif de rejet"],
                    Lignes = [.. recues.Select(s => new[] { SurveillancesRecuesV2.PrefixeSurveillance + s.Id.ToString(CultureInfo.InvariantCulture), s.Numero, SurveillancesRecuesV2.LibellePrivilege(s.Privilege), s.Denomination, s.Siren, "",
                        InscriptionsMasseV2.LibelleDecision(s.Etat), "", "", s.Etat == "N" ? s.LibelleMotif : "" })],
                },
            ]),
        ]) { LectureSeule = lot.Fige, Motif = lot.Fige ? $"lot {SurveillancesRecuesV2.LibelleEtat(lot.Etat).ToLowerInvariant()}" : null };
    }

    private async Task<FicheEcran?> FicheRecueAsync(SqlConnection cn, string id, int idRecue, string? cherche, CancellationToken ct)
    {
        if ((await SurveillancesRecuesV2.RecuesAsync(cn, null, idRecue, false, ct)).SingleOrDefault() is not { } s || (await SurveillancesRecuesV2.LotsAsync(cn, null, [s.IdLot], ct)).SingleOrDefault() is not { } lot) return null;
        var fige = lot.Fige;
        ChampFiche C(string libelle, string? valeur) => new(libelle, valeur ?? "") { Modifiable = !fige };
        static string N(int? n) => n?.ToString(CultureInfo.InvariantCulture) ?? "";
        var debiteur = new Debiteur(s.Id, 1, s.IdEntreprise, s.EntrepriseConnue, s.IdAdresse, "PM", "", "", "", "", s.Denomination, s.Siren, "", "", "");
        var trouvees = fige ? [] : await LecteurInscriptionsMasse.EntreprisesAsync(cn, debiteur, cherche, ct);
        var lignes = trouvees.Select(x => new[]
        {
            (x.NonInscrit ? "N" : "D") + N(x.Id), N(x.IdAdresse), x.Designation, FormeLigne.Joindre(x.Adresse, $"{x.CodePostal} {x.Ville}"), x.Siren, x.Gestion, N(x.NbInscriptions), x.ProcedureCollective ? "oui" : "",
            x.Radie ? "oui" : "", x.Personne, x.TypeAdresse,
        }).ToList();
        var (retenue, adresse) = s is { Etat: "V", EntrepriseConnue: true } ? ("E" + N(s.IdEntreprise), N(s.IdAdresseCible)) : ("", N(s.IdAdresse));
        if (retenue.Length > 0) lignes.Insert(0, [retenue, adresse, s.NomEntreprise, await LecteurInscriptionsMasse.AdresseAsync(cn, s.IdAdresseCible, ct), s.Siren, "", "", "", "", "PM", "retenue"]);
        // frmDebiteurs.vb, EntrepriseUnique : un privilège général sur une entreprise trouvée seule n'a rien à choisir, elle est retenue d'office.
        else if (s is { Etat: "A", General: true } && trouvees.Select(x => (x.NonInscrit, x.Id)).Distinct().Count() == 1) (retenue, adresse) = (lignes[0][0], lignes[0][1].Length > 0 ? lignes[0][1] : adresse);
        return new FicheEcran(Procedure, id, FormeLigne.Joindre(s.Numero, s.Denomination),
        [
            new SectionFiche(LecteurInscriptionsMasse.SectionRecue,
            [
                new("N° reçu", s.Numero), new("Type", SurveillancesRecuesV2.LibellePrivilege(s.Privilege)), new("SIREN reçu", s.Siren), new("Date de la demande", FormeLigne.DateFiche(s.Demandee)),
                new("Référence du client", s.Reference), new("Adresse reçue", await LecteurInscriptionsMasse.AdresseAsync(cn, s.IdAdresse, ct)),
            ]),
            new SectionFiche(EcrivainInscriptionsMasse.SectionDebiteur,
            [
                C(EcrivainInscriptionsMasse.ChampSiren, s.Siren), C(EcrivainInscriptionsMasse.ChampCivilite, "PM"), C(EcrivainInscriptionsMasse.ChampDenomination, s.Denomination),
                C(EcrivainInscriptionsMasse.ChampDesignation, s.Denomination), C(EcrivainInscriptionsMasse.ChampPatronyme, ""), C(EcrivainInscriptionsMasse.ChampPrenoms, ""), C(EcrivainInscriptionsMasse.ChampEntreprise, retenue),
                C(EcrivainInscriptionsMasse.ChampNouvelle, ""), C(EcrivainInscriptionsMasse.ChampAdresse, adresse),
            ]),
            new SectionFiche(LecteurInscriptionsMasse.SectionEntreprises,
                [new("Entreprises", "") { Colonnes = ["Entreprise", "Adresse", "Nom", "Adresse en clair", "SIREN", "Numéro", "Inscriptions", "Procédure", "Radié", "Personne", "Nature"], Lignes = [.. lignes] }]),
            new SectionFiche(EcrivainInscriptionsMasse.SectionDecision,
            [
                C(EcrivainInscriptionsMasse.ChampDecision, s.Etat == "N" ? EcrivainInscriptionsMasse.Rejetee : s.Etat == "V" ? EcrivainInscriptionsMasse.Acceptee : ""),
                C(EcrivainInscriptionsMasse.ChampMotif, s.Etat == "N" ? $"{s.Mouvement} · {s.LibelleMotif}" : ""),
            ]),
            new SectionFiche(LecteurInscriptionsMasse.SectionListes,
            [
                new("Motifs de rejet", "") { Colonnes = ["Motif"], Lignes = await LecteurInscriptionsMasse.CodesAsync(cn, "SELECT CONCAT(RTRIM(ISREJ_VALEUR), ' · ', RTRIM(ISREJ_LIBELLE)) FROM v2.EDI_IS_MOTIF_REJET ORDER BY ISREJ_VALEUR", ct) },
                new("Civilités", "") { Colonnes = ["Civilité"], Lignes = await LecteurInscriptionsMasse.CodesAsync(cn, "SELECT Code FROM ref.Civilite WHERE Code <> 'ND' ORDER BY Code", ct) },
            ]),
        ]) { LectureSeule = fige, Motif = fige ? $"lot {SurveillancesRecuesV2.LibelleEtat(lot.Etat).ToLowerInvariant()}" : null };
    }
}
