using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;
using static RigV3.Serveur.Socle.EcransGeneres.EcrivainImmatriculation;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES BENEFICIAIRES EFFECTIFS D'UNE MODIFICATION (BEEFFECTIF, FORMALBE ; lot 1 du plan-30d57fd7, 23/12/2026) : MBE une modification, MBEG une modification
/// gratuite (54 depuis 2025 : une rue renommee ; son seul article est le titre MBEG, sans prix), BEFH une regularisation, BEF une premiere declaration.
///
/// OU VA L'EVENEMENT (RIG_DEV, MB1 et MD1 validees depuis 2025) : dans une DEUXIEME ACTION, avec son arrivee, son inscription de type B et sa mention, des
/// que la modification inscrit autre chose (4 780 demandes) ; dans la PREMIERE, en tete, quand elle ne porte sinon que des evenements sans mention -- donation,
/// devolution, cession, statuts, apport, partage (1 278 demandes, 0 avec une deuxieme action) : l'inscription est alors de type B, et ces evenements ne sont plus
/// objet du depot. MBE n'a ni texte ni, dans la premiere action, date d'effet.
/// LES LIGNES (6983882, 6980408, 6991934) : le nouveau « N » cree le jour ; le modifie « M » sur place, sa date de modification ; celui qui part « P »,
/// supprime a sa date de depart (une premiere declaration : BEIMM et 84-1, sans lettre). LES SIGNALEMENTS DE DIVERGENCE que la declaration regle (ULT_ADD_FACTBE.cs, _AddDivergence ; ULT_7BEDIVERG.cs) : ceux du dossier en
/// cours (DIVERGENCE, statut 0) passent traites (1), et chacun se facture par relance de sa diligence SDIVBE47 : BEDIVLR en recommande (type A), BEDIV sinon. ARTICLES : BEEMOD et sa composition (84-2, 801) ; une regularisation, BEEHISTO (44-2, 801). EDITION : KBISXML_2_PDF.
/// </summary>
internal sealed partial class EcrivainModificationRcs
{
    /// <summary>Le plus grand total accepté : RIG v2 additionne les détentions (199,91 au plus haut depuis le 01/09/2025) ; au-delà, une faute de frappe (500, 6856181).</summary>
    private const double CumulMaximum = 300;
    internal const string EtapeBeneficiaires = "Bénéficiaires effectifs", ChampNatureBe = "Nature de la déclaration", ChampEffetBe = "Date d'effet", ChampNouveauxBe = "Nouveaux bénéficiaires",
                          ChampModifiesBe = "Bénéficiaires modifiés", ChampPartantsBe = "Bénéficiaires qui partent", ChampDetentions = "Modalités de détention",
                          ColonneEstDirigeant = "Dirigeant", ColonneDepart = "Date de départ", ChampDivergences = "Signalements de divergence traités";

    private static readonly (string Libelle, string Code)[] NaturesBe = [("Modification", "MBE"), ("Modification gratuite", "MBEG"), ("Régularisation", "BEFH"), ("Première déclaration", "BEF")];

    /// <summary>Les evenements sans mention qui laissent les beneficiaires dans la premiere action.</summary>
    private static readonly HashSet<string> AvecBeneficiaires = ["DONA", "DEVO", "CPAR", "MSTA", "APPO", "PART", "ATIT"];

    private sealed record BeneficiaireSaisi(string Nom, string Prenoms, string? Civilite, string? NomUsage, DateTime? Naissance, string? Lieu, string? Departement, string Pays, string Nationalite,
        AdresseSaisie? Adresse, int? Dirigeant, int? AdresseDirigeant, double? Capital, double? Votes, DateTime? Effet, List<Detention> Parts, string? FonctionArrivant = null);

    private sealed class Beneficiaires
    {
        public string Code = "MBE";
        public DateTime? Effet;
        public List<BeneficiaireSaisi> Nouveaux { get; } = [];
        public List<(int Id, BeneficiaireSaisi Saisie)> Modifies { get; } = [];
        public List<(int Id, string Nom, DateTime? Depart)> Partants { get; } = [];
        /// <summary>La deuxieme action, sa mention au numero de son inscription ; null : les beneficiaires sont dans la premiere.</summary>
        public string? Arrivee, Chrono;
        /// <summary>Les signalements de divergence que la declaration regle, et leurs lettres a facturer.</summary>
        public List<int> Divergences { get; } = [];
        public int LettresSimples, LettresRecommandees;
    }

    private static bool MemeNom(string saisi, string nom, string prenoms) => string.Equals(string.Join(' ', saisi.Split(' ', StringSplitOptions.RemoveEmptyEntries)), $"{nom} {prenoms}".Trim(), StringComparison.OrdinalIgnoreCase);

    private static async Task<Beneficiaires?> LireBeneficiairesAsync(GesteEnCours geste, DossierModifie dossier, IReadOnlyCollection<(string Fonction, string Nom)> arrivants, DateTime jour, List<ChampEnErreur> erreurs,
        List<string> avertissements, CancellationToken ct)
    {
        string S(string champ) => Saisi(geste, EtapeBeneficiaires, champ);
        void Rouge(string champ, string message) => erreurs.Add(IssueGeste.Champ(EtapeBeneficiaires, champ, message));
        if (new[] { ChampNatureBe, ChampEffetBe, ChampNouveauxBe, ChampModifiesBe, ChampPartantsBe, ChampDetentions }.All(c => S(c).Length == 0) && !Coche(S(ChampDivergences))) return null;
        var b = new Beneficiaires();
        if (S(ChampNatureBe) is { Length: > 0 } nature)
        {
            if (NaturesBe.FirstOrDefault(n => string.Equals(n.Libelle, nature, StringComparison.OrdinalIgnoreCase)) is { Code: { } code }) b.Code = code;
            else Rouge(ChampNatureBe, $"« {nature} » n'est pas une nature de déclaration : {string.Join(", ", NaturesBe.Select(n => $"« {n.Libelle} »"))}.");
        }
        if (S(ChampEffetBe) is { Length: > 0 } effet && ((b.Effet = Date(effet)?.Date) is null || b.Effet > jour)) Rouge(ChampEffetBe, $"« {effet} » n'est pas une date d'effet antérieure ou égale à la date du jour.");

        var inscrits = await InscritsBeAsync(geste, dossier.Id, ct);
        (int Id, string Nom, string Prenoms)? Trouver(ListeSaisie.Ligne l, string champ)
        {
            var memes = inscrits.Where(i => string.Equals(i.Nom, l[ChampNom], StringComparison.OrdinalIgnoreCase) && (l[ChampPrenoms].Length == 0 || string.Equals(i.Prenoms, l[ChampPrenoms], StringComparison.OrdinalIgnoreCase))).ToList();
            if (memes.Count == 1) return memes[0];
            Rouge(champ, $"Ligne {l.Rang} : {(memes.Count == 0 ? "aucun bénéficiaire effectif" : "plusieurs bénéficiaires effectifs")} « {l[ChampNom]} {l[ChampPrenoms]} » au dossier. Inscrits : {(inscrits.Count == 0 ? "aucun" : string.Join(", ", inscrits.Select(i => $"{i.Nom} {i.Prenoms}")))}.");
            return null;
        }
        async Task<BeneficiaireSaisi?> LigneAsync(ListeSaisie.Ligne l, string champ, bool nouveau)
        {
            void RougeLigne(string message) => Rouge(champ, $"Ligne {l.Rang} : {message}");
            DirigeantInscrit? dirigeant = null;
            string? arrivant = null;
            if (nouveau && l[ColonneEstDirigeant].Length > 0)
            {
                dirigeant = (await DirigeantsAsync(geste, dossier.Id, l[ColonneEstDirigeant].ToUpperInvariant(), l[ChampNom], ct)).FirstOrDefault(d => l[ChampPrenoms].Length == 0 || string.Equals(d.Prenoms, l[ChampPrenoms], StringComparison.OrdinalIgnoreCase));
                // Le dirigeant qui arrive dans cette modification n'est pas encore inscrit (6941086) : sa ligne se retrouve a l'ecriture.
                if (dirigeant is null && arrivants.Any(a => a.Fonction == l[ColonneEstDirigeant].ToUpperInvariant() && string.Equals(a.Nom, l[ChampNom], StringComparison.OrdinalIgnoreCase))) arrivant = l[ColonneEstDirigeant].ToUpperInvariant();
                else if (dirigeant is null) { RougeLigne($"aucun dirigeant « {l[ColonneEstDirigeant].ToUpperInvariant()} » nommé « {l[ChampNom]} » n'est inscrit au dossier ni n'arrive dans cette modification : saisissez sa fonction, ou videz « {ColonneEstDirigeant} » et donnez son adresse."); return null; }
            }
            var (pays, refusPays) = await PaysAsync(geste, l[ColonnePaysAdresse], ct);
            if (refusPays is not null) { RougeLigne(refusPays); return null; }
            var requis = !nouveau ? [ChampNom] : dirigeant is not null || arrivant is not null ? new[] { ChampNom, ChampPrenoms } : pays != "FRA" ? [ChampNom, ChampPrenoms, ChampVoie, ChampCommune] : [ChampNom, ChampPrenoms, ChampVoie, ChampCodePostal, ChampCommune];
            if (requis.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } manquants) { RougeLigne(Manquent(manquants)); return null; }
            if (!PourcentageValide(l[EcrivainImmatriculation.ColonneCapital], out var capital, CumulMaximum) || !PourcentageValide(l[EcrivainImmatriculation.ColonneVotes], out var votes, CumulMaximum)) { RougeLigne($"un pourcentage est un nombre de 0 à 100 ({CumulMaximum} au plus pour un cumul de détentions)."); return null; }
            if (capital > 100 || votes > 100) avertissements.Add($"{l[ChampNom]} {l[ChampPrenoms]} dépasse 100 % : vérifiez que c'est bien la somme de plusieurs détentions.");
            DateTime? naissance = null, effetLigne = null;
            if (l[ChampNaissance].Length > 0 && ((naissance = ListeSaisie.Date(l[ChampNaissance])) is null || naissance >= jour)) { RougeLigne($"« {l[ChampNaissance]} » n'est pas une date de naissance (jj/mm/aaaa)."); return null; }
            if (l[ChampEffetBe].Length > 0 && ((effetLigne = ListeSaisie.Date(l[ChampEffetBe])) is null || effetLigne > jour)) { RougeLigne($"« {l[ChampEffetBe]} » n'est pas une date d'effet (jj/mm/aaaa) antérieure ou égale à la date du jour."); return null; }
            if (nouveau && dirigeant is null && arrivant is null && await PersonnesRcs.EtatCivilInconnuAsync(geste, l[ChampCivilite].ToUpperInvariant(), l[ChampPays].ToUpperInvariant(), l[ChampNationalite].ToUpperInvariant(), ct) is { } codeInconnu) { RougeLigne(codeInconnu); return null; }
            var adresse = l[ChampVoie].Length == 0 ? null : new AdresseSaisie("", "", l[ChampVoie], "", l[ChampCodePostal], l[ChampCommune], pays);
            return new BeneficiaireSaisi(l[ChampNom].ToUpperInvariant(), l[ChampPrenoms], NulSiVide(l[ChampCivilite].ToUpperInvariant()), NulSiVide(l[ChampNomUsage]), naissance, NulSiVide(l[ChampLieu]), NulSiVide(l[ChampDepartement]),
                l[ChampPays] is { Length: > 0 } naissanceA ? naissanceA.ToUpperInvariant() : "FRA", l[ChampNationalite] is { Length: > 0 } nationalite ? nationalite.ToUpperInvariant() : "FRA", adresse, dirigeant?.Id, dirigeant?.IdAdresse, capital, votes, effetLigne, [], arrivant);
        }
        foreach (var l in ListeSaisie.Lire(S(ChampNouveauxBe), EtapeBeneficiaires, ChampNouveauxBe, erreurs))
            if (await LigneAsync(l, ChampNouveauxBe, true) is { } nouveau) b.Nouveaux.Add(nouveau);
        foreach (var l in ListeSaisie.Lire(S(ChampModifiesBe), EtapeBeneficiaires, ChampModifiesBe, erreurs))
            if (await LigneAsync(l, ChampModifiesBe, false) is { } modifie && Trouver(l, ChampModifiesBe) is { } inscrit) b.Modifies.Add((inscrit.Id, modifie with { Prenoms = inscrit.Prenoms }));
        foreach (var l in ListeSaisie.Lire(S(ChampPartantsBe), EtapeBeneficiaires, ChampPartantsBe, erreurs))
        {
            DateTime? depart = null;
            if (l[ColonneDepart].Length > 0 && (depart = ListeSaisie.Date(l[ColonneDepart])) is null) { Rouge(ChampPartantsBe, $"Ligne {l.Rang} : « {l[ColonneDepart]} » n'est pas une date de départ (jj/mm/aaaa)."); continue; }
            if (Trouver(l, ChampPartantsBe) is not { } parti) continue;
            if (b.Modifies.Any(m => m.Id == parti.Id)) Rouge(ChampPartantsBe, $"Ligne {l.Rang} : {parti.Nom} {parti.Prenoms} est aussi modifié : il part, ou il reste.");
            else b.Partants.Add((parti.Id, $"{parti.Nom} {parti.Prenoms}", depart));
        }
        foreach (var l in ListeSaisie.Lire(S(ChampDetentions), EtapeBeneficiaires, ChampDetentions, erreurs))
        {
            void RougePart(string message) => Rouge(ChampDetentions, $"Ligne {l.Rang} : {message}");
            var mode = LireMode(l[EcrivainImmatriculation.ColonneMode]);
            NatureDetention? natureDetention = l[EcrivainImmatriculation.ColonneNature].Length == 0 ? NatureDetention.PleinePropriete : LireNature(l[EcrivainImmatriculation.ColonneNature]);
            if (mode is null || natureDetention is null) { RougePart("le mode est « directe », « indivision » ou « personne morale », la nature « pleine propriété » (vide), « nue-propriété », « usufruit » ou « non précisée »."); continue; }
            var qui = b.Nouveaux.Concat(b.Modifies.Select(m => m.Saisie)).Where(x => MemeNom(l["Bénéficiaire"], x.Nom, x.Prenoms) || MemeNom(l["Bénéficiaire"], x.Nom, "")).ToList();
            if (qui.Count != 1) { RougePart($"« {l["Bénéficiaire"]} » n'est pas un bénéficiaire nouveau ou modifié de cette déclaration (son nom et ses prénoms)."); continue; }
            if (!PourcentageValide(l[EcrivainImmatriculation.ColonneCapital], out var capital, CumulMaximum) || !PourcentageValide(l[EcrivainImmatriculation.ColonneVotes], out var votes, CumulMaximum) || (capital is null && votes is null))
            { RougePart($"un pourcentage du capital ou des droits de vote (de 0 à 100, {CumulMaximum} au plus pour un cumul) est obligatoire."); continue; }
            if (mode == ModeDetention.Directe && natureDetention == NatureDetention.NonPrecisee) { RougePart("une détention directe dit sa nature : pleine propriété, nue-propriété ou usufruit."); continue; }
            if (qui[0].Parts.Any(p => p.Mode == mode && p.Nature == natureDetention)) { RougePart("cette détention est saisie deux fois : saisissez leur total sur une ligne."); continue; }
            qui[0].Parts.Add(new Detention(mode.Value, natureDetention.Value, capital, votes));
        }
        if (await FormeInscriteAsync(geste, dossier.Id, ct) is { Length: > 0 } forme)
        {
            var majeurs = new List<(string, DateTime?, DateTime?, double?, double?, IReadOnlyList<Detention>)>();
            foreach (var (id, x) in b.Nouveaux.Select(n => ((int?)null, n)).Concat(b.Modifies.Select(m => ((int?)m.Id, m.Saisie))))
                majeurs.Add(($"{x.Nom} {x.Prenoms}", x.Naissance ?? await NaissanceAsync(geste, id, x.Dirigeant, ct), x.Effet ?? b.Effet ?? jour, x.Capital, x.Votes, x.Parts));
            avertissements.AddRange(await EcrivainImmatriculation.AlertesDroitsVoteAsync(geste, forme, majeurs, ct));
        }
        // Une declaration peut ne rien changer aux beneficiaires inscrits (MBE 7020965 : un seul des deux est touche) ; une regularisation en nomme.
        if (b.Code is "BEFH" or "BEF" && b.Nouveaux.Count == 0 && erreurs.Count == 0) Rouge(ChampNouveauxBe, "Une première déclaration ou une régularisation nomme au moins un bénéficiaire effectif.");
        await LireDivergencesAsync(geste, dossier.Id, b, Coche(S(ChampDivergences)), Rouge, avertissements, ct);
        return b;
    }

    private static async Task<string?> FormeInscriteAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT FormeJuridique FROM rcs.InscritMoral WHERE IdDossier = @d", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : null;
    }

    /// <summary>La naissance d'un bénéficiaire déjà inscrit, ou du dirigeant qui le devient, que l'agent ne ressaisit pas.</summary>
    private static async Task<DateTime?> NaissanceAsync(GesteEnCours geste, int? beneficiaire, int? dirigeant, CancellationToken ct)
    {
        if ((beneficiaire ?? dirigeant) is not { } id) return null;
        await using var r = await geste.LireAsync($"SELECT DateNaissance FROM {(beneficiaire is null ? "rcs.DirigeantNomme" : "rcs.BeneficiaireNomme")} WHERE Id = @i", ct, new SqlParameter("@i", id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetDateTime(0) : null;
    }

    /// <summary>Les signalements de divergence en cours du dossier : regles si la case le dit, sinon signales a l'agent sans le bloquer (ULT_9BEDIVWARN.cs).</summary>
    private static async Task LireDivergencesAsync(GesteEnCours geste, int dossier, Beneficiaires b, bool traites, Action<string, string> rouge, List<string> avertissements, CancellationToken ct)
    {
        var ouverts = new List<(int Id, bool Materielle, int Recommandees, int Simples, bool Diligence)>();
        if (await DemandeClotureeV2.TableAsync(geste, "rcs.Divergence", ct))
        {
            await using var r = await geste.LireAsync("""
                SELECT v.Id, v.EstErreurMaterielle, g.Id,
                       (SELECT COUNT(*) FROM rcs.Relance AS x WHERE x.IdDiligence = g.Id AND x.TypeRelance = 'A'), (SELECT COUNT(*) FROM rcs.Relance AS x WHERE x.IdDiligence = g.Id AND ISNULL(x.TypeRelance, '') <> 'A')
                FROM rcs.Divergence AS v OUTER APPLY (SELECT TOP (1) d.Id FROM rcs.Diligence AS d WHERE d.IdActionRcs = v.IdAction AND d.NatureDiligence IN ('SDIVBE47', 'SDIVBE47-1') ORDER BY d.Id) AS g
                WHERE v.IdDossier = @d AND v.Statut = 0 ORDER BY v.Id
                """, ct, new SqlParameter("@d", dossier));
            while (await r.ReadAsync(ct)) ouverts.Add((r.GetInt32(0), r.GetBoolean(1), r.GetInt32(3), r.GetInt32(4), !r.IsDBNull(2)));
        }
        if (!traites)
        {
            if (ouverts.Count > 0) avertissements.Add($"le dossier a {ouverts.Count} signalement{(ouverts.Count > 1 ? "s" : "")} de divergence sur ses bénéficiaires effectifs, non traité{(ouverts.Count > 1 ? "s" : "")} : cochez « {ChampDivergences} » si la déclaration les règle.");
            return;
        }
        if (ouverts.Count == 0) { rouge(ChampDivergences, "Le dossier n'a pas de signalement de divergence en cours : décochez cette case."); return; }
        b.Divergences.AddRange(ouverts.Select(o => o.Id));
        // Une erreur materielle ne se facture pas ; un signalement sans diligence compte une lettre simple.
        foreach (var o in ouverts.Where(o => !o.Materielle)) (b.LettresRecommandees, b.LettresSimples) = (b.LettresRecommandees + o.Recommandees, b.LettresSimples + (o.Diligence ? o.Simples : 1));
    }

    private static async Task<List<(int Id, string Nom, string Prenoms)>> InscritsBeAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        var liste = new List<(int, string, string)>();
        await using var r = await geste.LireAsync(
            "SELECT Id, ISNULL(RTRIM(Patronyme), ''), ISNULL(RTRIM(Prenoms), '') FROM rcs.BeneficiaireNomme WHERE IdDossier = @d AND EstSupprime = 0 ORDER BY Id", ct, new SqlParameter("@d", dossier));
        while (await r.ReadAsync(ct)) liste.Add((r.GetInt32(0), r.GetString(1), r.GetString(2)));
        return liste;
    }

    /// <summary>Ecrit la deuxieme action s'il en faut une (son inscription B, son evenement, sa mention), puis les beneficiaires. Rend l'action des beneficiaires.</summary>
    private static async Task<int> EcrireBeneficiairesAsync(GesteEnCours geste, DossierModifie dossier, DemandeRecue demande, Beneficiaires b, int idAction, int rang, DateTime arrivee, DateTime effet, DateTime jour, CancellationToken ct)
    {
        var declaration = b.Effet ?? effet;
        if (b.Arrivee is not null)
        {
            var inscription = await geste.InsererAsync("rcs.InscriptionRegistre", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.InscriptionRegistre", ct), new Dictionary<string, object?>
            { ["NumeroChrono"] = b.Chrono, ["TypeInscription"] = "B", ["DateFormalite"] = geste.Maintenant, ["EstEnvoyeeInpi"] = true, ["EtatInpi"] = "0" }), ct);
            // L'etat de la premiere (109 sur 109).
            string etat;
            await using (var r = await geste.LireAsync("SELECT RTRIM(EtatAction) FROM rcs.Action WHERE Id = @a", ct, new SqlParameter("@a", idAction))) etat = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : "1";
            idAction = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
            { ["IdDossier"] = dossier.Id, ["IdInscriptionRegistre"] = inscription, ["NumeroArrivee"] = b.Arrivee, ["DateArrivee"] = arrivee, ["CodeProcessus"] = demande.Code, ["EtatAction"] = etat }, ct);
            await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
            {
                ["IdAction"] = idAction, ["Ordre"] = (short)rang, ["TypeEvenement"] = b.Code, ["DateEffet"] = declaration, ["EstObjetDepot"] = true,
                ["Texte"] = await TexteEvenementBeAsync(geste, b, declaration, ct),
            }, ct);
            await EcrireMentionsAsync(geste, dossier.Id, idAction, b.Chrono!, jour, [(b.Code, declaration, null, null)], new Dictionary<string, string>(), ct);
        }
        foreach (var divergence in b.Divergences)
            await geste.EcrireAsync("UPDATE rcs.Divergence SET Statut = 1, ModifieLe = @m WHERE Id = @i", ct, new SqlParameter("@m", geste.Maintenant), new SqlParameter("@i", divergence));
        foreach (var saisi in b.Nouveaux)
        {
            var n = saisi.FonctionArrivant is not { } fonction ? saisi
                : saisi with { Dirigeant = (await DirigeantsAsync(geste, dossier.Id, fonction, saisi.Nom, ct)).FirstOrDefault(d => string.Equals(d.Prenoms, saisi.Prenoms, StringComparison.OrdinalIgnoreCase))?.Id };
            // Le dirigeant qu'il est : la meme personne, sous le meme nom. Sinon une personne a lui.
            var identite = n.Dirigeant is { } g ? await IdentiteDirigeantAsync(geste, g, ct) : await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Physique, new Dictionary<string, object?>
            {
                ["Civilite"] = n.Civilite, ["Patronyme"] = n.Nom, ["Prenoms"] = n.Prenoms, ["NomUsage"] = n.NomUsage ?? n.Nom, ["DateNaissance"] = n.Naissance, ["LieuNaissance"] = n.Lieu,
                ["DepartementNaissance"] = n.Departement, ["PaysNaissance"] = n.Pays, ["Nationalite"] = n.Nationalite,
            }, ct, entreprise: false);
            var adresse = n.Adresse is { } a ? await AdresseAsync(geste, "", "", a.Voie, "", a.CodePostal, a.Commune, ct, a.Pays) : await AdresseDirigeantAsync(geste, n.Dirigeant, ct) ?? n.AdresseDirigeant;
            await geste.InsererAsync("rcs.BeneficiaireEffectif", "Id", new Dictionary<string, object?>(LigneModalites(n.Capital, n.Votes, n.Parts))
            {
                ["IdDossier"] = dossier.Id, ["IdIdentite"] = identite, ["IdAdresse"] = adresse, ["IdDirigeant"] = n.Dirigeant, ["DateEffet"] = n.Effet ?? declaration, ["TypeModification"] = "N",
                ["CreeLe"] = geste.Maintenant,
            }, ct);
        }
        foreach (var (id, m) in b.Modifies)
        {
            // Les pourcentages saisis remplacent ceux d'avant, modalites comprises : une detention qui n'est plus declaree n'est plus.
            var valeurs = m.Capital is null && m.Votes is null && m.Parts.Count == 0 ? [] : LigneModalites(m.Capital, m.Votes, m.Parts);
            (valeurs["TypeModification"], valeurs["ModifieLe"]) = ("M", geste.Maintenant);
            if (m.Effet is { } e) valeurs["DateEffet"] = e;
            if (m.Adresse is { } a) valeurs["IdAdresse"] = await AdresseAsync(geste, "", "", a.Voie, "", a.CodePostal, a.Commune, ct, a.Pays);
            await MettreAJourAsync(geste, "rcs.BeneficiaireEffectif", "Id", id, valeurs, ct);
        }
        foreach (var (id, _, depart) in b.Partants)
            await MettreAJourAsync(geste, "rcs.BeneficiaireEffectif", "Id", id, new Dictionary<string, object?>
            { ["EstSupprime"] = true, ["TypeModification"] = "P", ["DateDepart"] = depart ?? declaration, ["ModifieLe"] = geste.Maintenant }, ct);
        return idAction;
    }

    /// <summary>« Bénéficiaire effectif du 25/02/2008 » ; MBE n'a pas de libelle developpe dans RIG v2 : son evenement n'a pas de texte.</summary>
    private static async Task<string?> TexteEvenementBeAsync(GesteEnCours geste, Beneficiaires b, DateTime declaration, CancellationToken ct)
        => b.Code == "MBE" ? null : $"{(await CodeEvenementAsync(geste, b.Code, ct)).Developpe ?? "Bénéficiaire effectif"} du {declaration:dd/MM/yyyy}";

    /// <summary>L'adresse du dirigeant au moment d'ecrire : il a pu demenager dans la meme modification (6983450).</summary>
    private static async Task<int?> AdresseDirigeantAsync(GesteEnCours geste, int? dirigeant, CancellationToken ct)
    {
        if (dirigeant is null) return null;
        await using var r = await geste.LireAsync("SELECT IdAdresse FROM rcs.Dirigeant WHERE Id = @d", ct, new SqlParameter("@d", dirigeant));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
    }
}
