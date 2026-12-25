using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

// Référence NéoRIG 75b5223b3. Les références à RigV3Desktop concernent 185bd5d1.
// La validation garde la décision du serveur. L'envoi a sa propre transaction (EcrivainEcran.cs:583-622).
public static partial class EcritureCommandesWeb
{
    private sealed record ClePli(string Origine, string Reference);
    private sealed record MembrePli(int Id, int? Demande, DateTime Date, int Famille, string Etat,
        bool Editee, string? Choix, int? Dossier, string Numero, string Gestion, bool DemandeValide)
    {
        // EtatLotCommandesWeb.cs:20-36, TraitementCommandeWeb.cs:53-55.
        public bool Retient => Etat is "A" or "T" or "S";
        public bool EnAttente => Etat == "V" && !Editee;
        public bool Pret => EnAttente && DemandeValide && Choix is not null;
    }

    private sealed record ChoixPli(List<DocumentValidation> Documents, Dictionary<string, EnvoisCommandesWeb.Mail> Mails,
        string? Imprimante, int? Dossier, int? NonInscrit, string Gestion, int Famille);

    private static bool MemeCommande(GesteEnCours geste, int id) =>
        geste.Demande.Ids is [var cle] && cle == id.ToString(CultureInfo.InvariantCulture);

    // LotsCommandesWebRepository.cs:39-80, CleEnveloppe.cs:8-20. La comparaison SQL peut confondre
    // les accents, la casse et les espaces de fin. On vérifie donc aussi la clé telle que reçue en C#.
    private static async Task<(ClePli? Cle, List<MembrePli> Membres)> GroupeAsync(SqlConnection cn,
        string greffe, int id, GesteEnCours? geste, CancellationToken ct)
    {
        Task<SqlDataReader> Lire(string sql, params SqlParameter[] p) => geste is null
            ? LectureV2.LireAsync(cn, sql, ct, p) : geste.LireAsync(sql, ct, p);
        ClePli cle;
        await using (var r = await Lire("""
            SELECT CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE FROM v2.COMMANDE_WEB
            WHERE CMDWB_ID_CMDWB=@id AND CMDWB_CODE_GREFFE=@g
            """, new("@id", id), new("@g", greffe)))
        {
            if (!await r.ReadAsync(ct)) return (null, []);
            cle = new(r.GetString(0).Trim(), r[1] as string ?? "");
        }

        bool seule = string.IsNullOrWhiteSpace(cle.Reference);
        if (geste is not null)
        {
            // Le verrou porte sur le pli, même si deux postes ont sélectionné deux membres différents.
            // Même ressource et même délai que LotsCommandesWebRepository.cs:20,70-80.
            await using var verrou = new SqlCommand("""
                DECLARE @r int;
                EXEC @r=sys.sp_getapplock @Resource=@pli, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=15000;
                SELECT @r;
                """, cn, geste.Transaction);
            verrou.Parameters.AddWithValue("@pli", seule ? $"RIG.EnvoiCommandesWeb|{greffe}|#{id}"
                : $"RIG.EnvoiCommandesWeb|{greffe}|{cle.Origine}|{cle.Reference}");
            if ((int)(await verrou.ExecuteScalarAsync(ct))! < 0)
                throw new InvalidOperationException("Impossible de réserver l'enveloppe pour l'envoi.");
        }

        var membres = new List<MembrePli>();
        var destinations = new HashSet<string?>(StringComparer.Ordinal);
        await using var lecteur = await Lire($"""
            SELECT c.CMDWB_ID_CMDWB, c.CMDWB_ID_DMND, c.CMDWB_ORIGINE, c.CMDWB_REFERENCE_COMMANDE,
                   c.CMDWB_DATE_COMMANDE, c.CMDWB_FAMILLE, c.CMDWB_ETAT, a.Choix, d.IdDossier AS DMND_ID_DSRCS,
                   d.NumeroDemande AS DMND_NUM_DEMANDE, d.NumeroIndicatif AS DMND_NUM_INDICATIF,
                   CASE WHEN EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION e WHERE e.DMNED_ID_DMND=c.CMDWB_ID_DMND)
                        THEN 1 ELSE 0 END AS Editee,
                   CASE WHEN d.Etat='V' AND d.EstEnCours=0 AND d.IdDemandeMere IS NULL
                        THEN 1 ELSE 0 END AS Valide, c.CMDWB_FLUX
            FROM v2.COMMANDE_WEB c {(geste is null ? "" : "WITH (UPDLOCK)")}
            LEFT JOIN rcs.DemandeLiee d ON d.Id=c.CMDWB_ID_DMND
            LEFT JOIN rec.EditionCommandeWeb a ON a.IdCommande=c.CMDWB_ID_CMDWB AND a.IdDemande=c.CMDWB_ID_DMND
            WHERE c.CMDWB_CODE_GREFFE=@g AND c.CMDWB_ORIGINE=@origine
              AND (c.CMDWB_ID_CMDWB=@id OR (@grouper=1 AND c.CMDWB_REFERENCE_COMMANDE=@reference))
            ORDER BY c.CMDWB_ID_CMDWB
            """, new("@g", greffe), new("@origine", cle.Origine), new("@id", id),
            new("@grouper", !seule), new("@reference", cle.Reference));
        while (await lecteur.ReadAsync(ct))
        {
            if (lecteur.GetString(2).Trim() != cle.Origine || (lecteur[3] as string ?? "") != cle.Reference) continue;
            destinations.Add(FluxCommandeWeb.Lire(lecteur["CMDWB_FLUX"] as byte[]).CodeGreffe);
            membres.Add(new(lecteur.GetInt32(0), lecteur[1] as int?, lecteur.GetDateTime(4),
                Convert.ToInt32(lecteur[5], CultureInfo.InvariantCulture), lecteur.GetString(6).Trim(),
                lecteur.GetInt32(11) == 1, lecteur[7] as string, lecteur[8] as int?,
                (lecteur[9] as string ?? "").Trim(), (lecteur[10] as string ?? "").Trim(), lecteur.GetInt32(12) == 1));
        }
        await lecteur.CloseAsync();
        // Ne pas faire disparaître un membre en conflit du décompte : on refuserait trop tard ou on
        // libérerait le pli en oubliant une commande en attente. Relire le pli entier sous verrou à l'envoi.
        if (!membres.Any(m => m.Id == id) ||
            !await AdressesCommandesWeb.DestinationsValidesAsync(cn,geste,greffe,destinations,ct)) return (null, []);
        return (cle, membres);
    }

    // Même clé que GroupeAsync, sans charger les éditions pour les commandes individuelles.
    private static async Task<bool> PartageEnveloppeAsync(GesteEnCours geste, string greffe, int id,
        string origine, string reference, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reference)) return false;
        await using var r = await geste.LireAsync("""
            SELECT CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE FROM v2.COMMANDE_WEB
            WHERE CMDWB_ID_CMDWB<>@id AND CMDWB_CODE_GREFFE=@g AND CMDWB_ORIGINE=@origine AND CMDWB_REFERENCE_COMMANDE=@ref
            """, ct, new("@id", id), new("@g", greffe), new("@origine", origine), new("@ref", reference));
        while (await r.ReadAsync(ct))
            if (r.GetString(0).Trim() == origine && r.GetString(1) == reference) return true;
        return false;
    }

    // TraiterLotCommandesWebService.cs:125-152. La décision est acquise, le pli a sa transaction.
    internal static Task<ResultatGeste> ApresTraitementAsync(GesteEnregistre fait, CancellationToken ct)
        => CompleterEnveloppeAsync(fait.Base, fait.Greffe, fait.Agent, fait.Geste, fait.Resultat,
            fait.Services.GetRequiredService<DistributeurNumeros>(), DateTime.Now, false, ct);

    internal static async Task<ResultatGeste> CompleterEnveloppeAsync(SqlConnection cn, string greffe, Appelant agent,
        GesteEcran geste, ResultatGeste resultat, DistributeurNumeros numeros, DateTime maintenant, bool automate, CancellationToken ct)
    {
        if (!resultat.Fait || geste.Ids is not [var cle] || !int.TryParse(cle, out int id)) return resultat;
        ResultatGeste Suite(string texte, bool alerte = false) => resultat with
        {
            Message = $"{resultat.Message} {texte}", Avertissement = resultat.Avertissement || alerte
        };
        try
        {
            // Le dernier geste peut être un rejet. Ne lancer l'édition que si une validation attend réellement.
            await using (var cmd = new SqlCommand("""
                SELECT TOP (1) 1 FROM v2.COMMANDE_WEB c
                JOIN v2.COMMANDE_WEB m ON m.CMDWB_REFERENCE_COMMANDE=c.CMDWB_REFERENCE_COMMANDE AND m.CMDWB_ORIGINE=c.CMDWB_ORIGINE
                JOIN rec.EditionCommandeWeb a ON a.IdCommande=m.CMDWB_ID_CMDWB AND a.IdDemande=m.CMDWB_ID_DMND
                WHERE c.CMDWB_ID_CMDWB=@id AND m.CMDWB_ETAT='V'
                """, cn))
            {
                cmd.Parameters.AddWithValue("@id", id);
                if (await cmd.ExecuteScalarAsync(ct) is null) return resultat;
            }
            var envoi = await EcrivainsEcrans.JouerAsync(Ecran, nameof(EcritureCommandesWeb),
                (g, jeton) => EnvoyerPliAsync(g, greffe, new(id), jeton, attendreLeGroupe:true, automate),
                cn, new GesteEcran(TypeGeste.Decider, [cle], new Dictionary<string, string>()), agent, maintenant, numeros, ct);
            return Suite(envoi.Message, envoi.Avertissement || !envoi.Fait && envoi.Message != AttendGroupe);
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or JsonException or OperationCanceledException)
        {
            return Suite($"État de l'enveloppe non confirmé ({ex.GetType().Name}). Relisez la commande avant de réessayer.", true);
        }
    }

    private const string AttendGroupe = "L'enveloppe attend encore des commandes à traiter.";

    public static async Task<EnveloppeCommandeLue?> LireEnveloppeAsync(SqlConnection cn, Appelant agent, string greffe,
        int id, CancellationToken ct)
    {
        if (!await AdressesCommandesWeb.AutoriseAsync(cn, agent, greffe, ct)) return null;
        var (cle, groupe) = await GroupeAsync(cn, greffe, id, null, ct);
        if (cle is null) return null;
        int pretes = groupe.Count(m => m.Pret);
        return new(groupe.Count, groupe.Count(m => m.Retient), pretes, groupe.Count(m => m.EnAttente && !m.Pret),
            cle.Origine != "MAN" && pretes > 0, groupe.Count(m => m.Etat == "V" && m.Editee), [.. groupe.Select(m => m.Id)]);
    }

    // Pour les états d'endettement, le serveur sait composer les pièces depuis les types et quantités
    // du geste de validation. Les décisions de certificats passent obligatoirement par la surcharge interne.
    public static Task<IssueGeste> RetenirEditionAsync(GesteEnCours geste, string greffe, int id, int demande, CancellationToken ct)
        => RetenirEditionAsync(geste, greffe, id, demande, null, ct);

    // TraiterLotCommandesWebService.cs:118-129,243-258. Appel interne après la validation et le rattachement.
    // Les pièces viennent exclusivement du calcul de ValiderAsync, jamais de la demande d'envoi.
    private static async Task<IssueGeste> RetenirEditionAsync(GesteEnCours geste, string greffe, int id, int demande,
        List<DocumentValidation>? documents, CancellationToken ct, bool automate = false)
    {
        if (!MemeCommande(geste, id) || !await PeutTraiterAsync(geste, greffe, automate, ct))
            return IssueGeste.Refuser(AdressesCommandesWeb.AccesRefuse);
        var valeurs = geste.Demande.Valeurs;
        var (mails, refus) = EnvoisCommandesWeb.Resoudre(valeurs);
        if (refus is not null) return IssueGeste.Refuser(refus);
        int? nonInscrit = int.TryParse(valeurs.GetValueOrDefault(RoutesTraitementCommandesWeb.ChampNonInscrit),
            NumberStyles.None, CultureInfo.InvariantCulture, out var ni) ? ni : null;
        ChoixPli choix;
        string? destination;
        await using (var r = await geste.LireAsync("""
            SELECT d.IdDossier AS DMND_ID_DSRCS, d.NumeroIndicatif AS DMND_NUM_INDICATIF, c.CMDWB_FAMILLE, c.CMDWB_FLUX
            FROM v2.COMMANDE_WEB c WITH (UPDLOCK)
            JOIN rcs.DemandeLiee d ON d.Id=c.CMDWB_ID_DMND
            WHERE c.CMDWB_ID_CMDWB=@id AND c.CMDWB_CODE_GREFFE=@g AND c.CMDWB_ETAT='V' AND c.CMDWB_ORIGINE<>'MAN'
              AND d.Id=@demande AND d.Etat='V' AND d.EstEnCours=0 AND d.IdDemandeMere IS NULL
              AND NOT EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND=@demande)
              AND NOT EXISTS (SELECT 1 FROM rec.EditionCommandeWeb WHERE IdCommande=@id AND IdDemande=@demande)
            """, ct, new("@id", id), new("@g", greffe), new("@demande", demande)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Cette commande n'attend pas de pièces.");
            destination = FluxCommandeWeb.Lire(r["CMDWB_FLUX"] as byte[]).CodeGreffe;
            if (r.IsDBNull(0) != nonInscrit.HasValue) return IssueGeste.Refuser(CibleDisparue);
            int famille = Convert.ToInt32(r[2], CultureInfo.InvariantCulture);
            if (documents is null && famille is 2 or 11 or 12) documents = Composer(valeurs, famille);
            if (documents is null || !Delivrable(documents) ||
                documents.Any(d => d.Exemplaires is <= 0 or > short.MaxValue))
                return IssueGeste.Refuser(RienADelivrer);
            foreach (var m in mails.Keys.Except(documents.Select(d => d.Maquette)).ToArray()) mails.Remove(m);
            choix = new(documents, mails, valeurs.GetValueOrDefault(RoutesEnvoisCommandesWeb.ChampImprimante),
                r[0] as int?, nonInscrit, (r[1] as string ?? "").Trim(), famille);
        }
        if (!await AdressesCommandesWeb.DestinationsValidesAsync(geste.Base,geste,greffe,[destination],ct))
            return IssueGeste.Refuser(AdressesCommandesWeb.AccesRefuse);
        await geste.EcrireAsync("""
            INSERT INTO rec.EditionCommandeWeb (IdCommande, IdDemande, Choix) VALUES (@id,@d,@choix)
            """, ct, new("@id", id), new("@d", demande), new("@choix", JsonSerializer.Serialize(choix)));
        var cle = id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit("Pièces en attente de l'enveloppe.", [cle],
            new TraceGeste("demande", "la commande web", cle, "a modifie", null, new { Demande = demande, Pieces = documents.Count }));
    }

    private static async Task<(Validee? Validation, string? Refus)> RelireValidationAsync(GesteEnCours geste,
        string greffe, MembrePli membre, ChoixPli choix, int? operateur, CancellationToken ct)
    {
        if (membre.Dossier != choix.Dossier || membre.Gestion != choix.Gestion || membre.Famille != choix.Famille ||
            membre.Numero.Length == 0 || membre.Demande is not int demande) return (null, CibleDisparue);
        var (flux, refus) = await AdressesCommandesWeb.LivraisonEffectiveAsync(geste, greffe, membre.Id, null, ct);
        if (flux is null) return (null, refus);
        // Comme ValiderAsync (EcritureCommandesWeb.cs:209-227), relire la fiche, y compris pour un non-inscrit.
        bool nonInscrit = choix.NonInscrit.HasValue;
        await using var r = await geste.LireAsync($"""
            SELECT d.NumeroGestion, d.IdIdentite, ISNULL({(nonInscrit ? LectureEntreprisesRequi.Nom : "e.Denomination")}, ''),
                   ISNULL(NULLIF(e.SirenDeclare,''), ISNULL(d.Siren,''))
            FROM {(nonInscrit ? LectureEntreprisesRequi.FicheNonInscrit : "rcs.Dossier")} AS d
            JOIN rcs.Identite e ON e.Id=d.IdIdentite WHERE d.Id=@d
            """, ct, new SqlParameter("@d", choix.NonInscrit ?? choix.Dossier));
        if (!await r.ReadAsync(ct) || r.GetString(0).Trim() != membre.Gestion) return (null, CibleDisparue);
        return (new Validee(demande, membre.Numero, membre.Dossier, membre.Gestion, r.GetInt32(1),
            r.GetString(2).Trim(), r.GetString(3).Trim(), membre.Famille, flux, operateur), null);
    }

    // TraiterLotCommandesWebService.cs:166-181,222-308. L'envoi explicite ignore l'attente des autres
    // commandes, jamais les contrôles de validation. Un refus annule tout le geste, validation antérieure intacte.
    private static Task<bool> PeutTraiterAsync(GesteEnCours geste, string greffe, bool automate, CancellationToken ct)
        => automate ? Task.FromResult(geste.Agent.CompteWindows == AutomateCommandesWeb.CompteWindows)
                    : AdressesCommandesWeb.AutoriseAsync(geste.Base, geste.Agent, greffe, ct, geste);

    public static Task<IssueGeste> EnvoyerEnveloppeAsync(GesteEnCours geste, string greffe,
        EnvoiEnveloppeCommande envoi, CancellationToken ct, bool attendreLeGroupe = false)
        => EnvoyerPliAsync(geste, greffe, envoi, ct, attendreLeGroupe, false);

    private static async Task<IssueGeste> EnvoyerPliAsync(GesteEnCours geste, string greffe,
        EnvoiEnveloppeCommande envoi, CancellationToken ct, bool attendreLeGroupe, bool automate)
    {
        int id = envoi.IdCommande;
        if (!MemeCommande(geste, id) || !await PeutTraiterAsync(geste, greffe, automate, ct))
            return IssueGeste.Refuser(AdressesCommandesWeb.AccesRefuse);
        var (cle, groupe) = await GroupeAsync(geste.Base, greffe, id, geste, ct);
        if (cle is null) return IssueGeste.Refuser(AdressesCommandesWeb.AccesRefuse);
        if (cle.Origine == "MAN") return IssueGeste.Refuser(RejetCommandesWeb.SaisieAuGuichet);
        if (attendreLeGroupe && groupe.Any(m => m.Retient))
            return IssueGeste.Refuser(AttendGroupe);
        var pretes = groupe.Where(m => m.Pret).ToArray();
        var exclues = groupe.Where(m => m.EnAttente && !m.Pret).Select(m => m.Id).ToArray();
        string? avertissement = exclues.Length == 0 ? null : $"Pièces ou demande manquantes, commandes non incluses : {string.Join(", ", exclues)}.";
        if (pretes.Length == 0) return IssueGeste.Refuser(avertissement ?? "Aucune commande validée ne reste à mettre en file.");

        var operateur = await OperateurAsync(geste, ct);
        var editions = new List<(Validee Validation, ChoixPli Choix)>();
        foreach (var membre in pretes)
        {
            var choix = JsonSerializer.Deserialize<ChoixPli>(membre.Choix!);
            if (choix is null || !Delivrable(choix.Documents)) return IssueGeste.Refuser(RienADelivrer);
            if (editions.Count != 0 && choix.Documents.Any(d => d.Maquette == MaquetteLettre && d.Correction is not null))
                return IssueGeste.Refuser("Seule la première commande porte la lettre de l’enveloppe.");
            var (validation, refus) = await RelireValidationAsync(geste, greffe, membre, choix, operateur, ct);
            if (validation is null) return IssueGeste.Refuser($"Commande {membre.Id} non mise en file : {refus}.");
            editions.Add((validation, choix));
        }

        // TraiterCommandeWebService.cs:676-699. La demande mère reprend le nom de la première commande prête.
        var (mere, erreur) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, Processus, "V", ct);
        if (mere is null) return IssueGeste.Refuser(erreur!);
        await geste.EcrireAsync("""
            UPDATE rcs.Demande SET Nom=LEFT(@nom,255), IdCompte=@agent WHERE Id=@mere
            """, ct, new("@nom", NomDemande(cle.Origine, cle.Reference, pretes[0].Date)),
            new("@agent", (object?)operateur ?? DBNull.Value), new("@mere", mere.Id));

        // EcritureCommandesWeb.cs:388-482 et EnvoisCommandesWeb.cs:219-258,284-340.
        // On réutilise la même file, les modèles et les courriels par pièce. L'appelant ne choisit rien à ce stade.
        var demandesMail = new List<int>();
        async Task<string?> Editer(Validee v, ChoixPli choix, List<DocumentValidation> pieces)
        {
            var valeurs = new Dictionary<string, string>();
            if (choix.Imprimante is { } imprimante) valeurs[RoutesEnvoisCommandesWeb.ChampImprimante] = imprimante;
            var edition = geste.Pour(geste.Demande with { Valeurs = valeurs });
            var (ecrites, motif) = await EcrireEditionsAsync(edition, v, pieces, choix.Mails, ct);
            if (motif is not null || ecrites.Count != pieces.Count)
                return $"Enveloppe non mise en file : {motif ?? "pièce manquante"}.";
            if (pieces.Any(p => choix.Mails.ContainsKey(p.Maquette))) demandesMail.Add(v.Demande);
            return null;
        }

        var (premiere, premierChoix) = editions[0];
        if (premierChoix.Documents.FirstOrDefault(d => d.Maquette == MaquetteLettre) is { } lettre &&
            await Editer(premiere with { Demande = mere.Id, NumeroDemande = mere.Numero }, premierChoix, [lettre]) is { } refusLettre)
            return IssueGeste.Refuser(refusLettre);
        foreach (var (validation, choix) in editions)
        {
            if (await geste.EcrireAsync("""
                INSERT INTO rcs.LienDemande (IdDemande, IdDemandeOrigine, Nature)
                SELECT d.Id, @mere, N'Fille' FROM rcs.DemandeLiee AS d WITH (UPDLOCK) WHERE d.Id = @id AND d.IdDemandeMere IS NULL AND d.Etat = N'V' AND d.EstEnCours = 0
                """, ct, new("@mere", mere.Id), new("@id", validation.Demande)) != 1)
                return IssueGeste.Refuser("Le rattachement de la commande a changé.");
            if (await Editer(validation, choix, choix.Documents.FindAll(d => d.Maquette != MaquetteLettre)) is { } echec)
                return IssueGeste.Refuser(echec);
        }

        foreach (var membre in pretes)
            if (await geste.EcrireAsync("""
                DELETE FROM rec.EditionCommandeWeb WHERE IdCommande=@id AND IdDemande=@d
                """, ct, new("@id", membre.Id), new("@d", membre.Demande)) != 1)
                return IssueGeste.Refuser("Les pièces de la commande ont changé.");

        bool echecMail = false;
        foreach (int demande in demandesMail)
            if (await EnvoisCommandesWeb.DemanderAsync(geste, demande, ct) is not null) echecMail = true;
        var ids = pretes.Select(m => m.Id.ToString(CultureInfo.InvariantCulture)).ToArray();
        var message = $"Enveloppe mise en file pour {ids.Length} commande(s), expédition non confirmée.";
        if (avertissement is not null) message += " " + avertissement;
        if (echecMail) message += " Au moins un courriel n'a pas pu être mis en file.";
        return new IssueGeste.Fait(message, [.. ids.Select(i => new TraceGeste("demande", "la commande web", i,
            "a modifie", null, new { DemandeMere = mere.Id, MiseEnFile = true }))], ids)
        { Avertissement = avertissement is not null || echecMail };
    }
}
