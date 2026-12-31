using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.FicheBateau;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Bateaux et navires » (PROC_BATEAU) : CREER et CORRIGER un navire ou un bateau fluvial, et EDITER l'etat des inscriptions d'un navire. Lot 7 du plan-502d009e, 30/12/2026.
///
/// SOURCE : EtapeRCS\Rig_Etape_Endettement\ETP_INSCRIPTION\OPEG_BATEAU.cs, OPE_COPROPRIETE.cs (navire), OPE_BATEAU_HF.cs (bateau fluvial) et RigMetier\Inscription\Bateau.cs (Sauve, :265 et suivantes) :
///   - navire : numero d'enregistrement, nom et port obligatoires ; des coproprietaires, chacun nomme (et prenomme s'il est une personne physique), une part jamais nulle, 100 % ensemble ;
///   - bateau fluvial : nom et numero d'immatriculation obligatoires ; ni port ni copropriete, un proprietaire en texte ;
///   - UN NAVIRE CORRIGE FAIT UNE NOUVELLE FICHE (EstDerniere), copropriete comprise : les inscriptions deja prises gardent la leur. Un bateau fluvial se corrige sur place.
/// EN PLUS de RIG v2 : un numero deja pris est refuse a la creation (RIG v2 rechargeait le bateau connu dans la meme etape) ; le numero d'un navire deja greve ne change plus, l'etat par navire
/// (Bateau.cs:354-385) cherche ses inscriptions par ce numero.
/// ECARTS NOMMES : « Interroger la DAM » (la base des affaires maritimes, un service externe) n'est pas repris, ni le controle de competence du port qui en venait : la fiche se tape. Un
/// coproprietaire garde son SIREN, pas son SIRET.
/// L'ETAT PAR BATEAU de RIG v2 (PlugIn_E_ETAT_ENDETTEMENT.cs:51, GetLastBateauByNumEnr) ne connait que les navires : une hypotheque fluviale sort dans l'etat d'endettement de son debiteur.
/// </summary>
internal sealed class EcrivainBateaux : IEcrivainEcran
{
    internal const string Etat = "Éditer l'état des inscriptions";

    public string Procedure => "PROC_BATEAU";
    public string Ecran => "Bateaux et navires";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Agir];

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Type == TypeGeste.Ajouter) return EnregistrerAsync(geste, null, ct);
        if (geste.Demande.Ids is not [var id] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var cle)) return Task.FromResult(IssueGeste.Refuser("Choisissez un seul bateau."));
        return geste.Demande switch
        {
            { Type: TypeGeste.Modifier } => EnregistrerAsync(geste, cle, ct),
            { Type: TypeGeste.Agir, Nom: Etat } => EditerEtatAsync(geste, cle, ct),
            var d => Task.FromResult(IssueGeste.Refuser($"Geste {d.Type} « {d.Nom} » : un bateau se crée, se corrige, et son état s'édite.")),
        };
    }

    /// <summary>Un coproprietaire tel qu'il s'ecrira : ses cellules, sa part, sa date, et la ligne deja enregistree qu'il corrige.</summary>
    private sealed record Saisi(Dictionary<string, string> Cellules, decimal Taux, DateTime? Debut, Part? Connue)
    {
        public string this[string titre] => Cellules.GetValueOrDefault(titre) ?? "";
        public bool Physique => this[Part.Civilite] is not (EntreeRepertoire.CiviliteMorale or "");
        public string Dit => FormeLigne.Joindre(FormeLigne.Joindre(this[Part.Qui], this[Part.Prenoms]).Replace(" · ", " ", StringComparison.Ordinal), $"{Nombre(Taux)} %", this[Part.Gerant] == "oui" ? "gérant" : "");
    }

    private static async Task<IssueGeste> EnregistrerAsync(GesteEnCours geste, int? id, CancellationToken ct)
    {
        Dictionary<string, string>? avant = null;
        var connues = new List<Part>();
        var navire = geste.Valeur(SectionBateau, Nature)?.Trim() != Fluvial;
        if (id is { } cle)
        {
            await using (var r = await geste.LireAsync($"SELECT {Colonnes} FROM rcs.Navire AS b WITH (UPDLOCK, HOLDLOCK) WHERE b.Id = @id", ct, new SqlParameter("@id", cle)))
            {
                if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Ce bateau n'est plus dans la base : rouvrez la liste.");
                (avant, navire, var derniere) = Lire(r);
                if (navire && !derniere) return IssueGeste.Refuser(Depassee);
            }
            await using var p = await geste.LireAsync(Part.Requete, ct, new SqlParameter("@id", cle));
            while (await p.ReadAsync(ct)) connues.Add(Part.Lire(p));
        }
        var champs = Champs.Where(c => c.DuNavire is null || c.DuNavire == navire).ToArray();
        var v = champs.ToDictionary(c => c.Libelle, c => Propre(c.Libelle, geste.Valeur(SectionBateau, c.Libelle)) ?? avant?[c.Libelle] ?? "");
        var erreurs = new List<ChampEnErreur>();
        var parts = navire ? await LirePartsAsync(geste, connues, erreurs, ct) : [];
        var changes = champs.Where(c => v[c.Libelle] != (avant?[c.Libelle] ?? "")).Select(c => c.Libelle).ToHashSet();
        var partsChangees = parts.Count != connues.Count || parts.Any(p => p.Connue is null || Titres(p, p.Connue).Any());
        if (avant is not null && changes.Count == 0 && !partsChangees) return IssueGeste.Refuser("Rien n'a changé : le bateau garde sa fiche.");

        await ControlerAsync(geste, id, v, avant, changes, champs, navire, erreurs, ct);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var valeurs = champs.ToDictionary(c => c.Colonne, object? (c) => v[c.Libelle] is not { Length: > 0 } t ? null : c.Libelle switch
        {
            Longueur or Jauge => CriteresConsultation.Montant(t), DateImmatriculation => CriteresConsultation.Date(t), _ => t,
        });
        int ecrit;
        if (!navire && id is { } fluvial)
        {
            await geste.EcrireAsync($"UPDATE rcs.Navire SET {string.Join(", ", valeurs.Keys.Select(c => $"{c} = @{c}"))} WHERE Id = @id", ct,
                [.. valeurs.Select(x => Parametre(x.Key, x.Value)), new SqlParameter("@id", fluvial)]);
            ecrit = fluvial;
        }
        else
        {
            valeurs["EstNavire"] = navire;
            if (navire)
            {
                (valeurs["EstDerniere"], valeurs["Abrege"]) = (true, v[Enregistrement]);   // Bateau.cs:265 et suivantes
                if (id is { } ancienne)
                {
                    // Ce que la fiche d'un navire ne montre pas (repris de RIG v2) suit la nouvelle fiche.
                    await using (var r = await geste.LireAsync("SELECT DateImmatriculation, LieuImmatriculation, Proprietaire, Historique FROM rcs.Navire WHERE Id = @id", ct, new SqlParameter("@id", ancienne)))
                        if (await r.ReadAsync(ct)) for (var i = 0; i < r.FieldCount; i++) valeurs[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                    await geste.EcrireAsync("UPDATE rcs.Navire SET EstDerniere = 0 WHERE NumeroEnregistrement = @n OR Id = @id", ct, new SqlParameter("@n", avant![Enregistrement]), new SqlParameter("@id", ancienne));
                }
            }
            ecrit = await geste.InsererAsync("rcs.Navire", "Id", valeurs, ct);
            foreach (var p in parts) await EcrirePartAsync(geste, ecrit, p, ct);
        }
        var genre = navire ? "Navire" : "Bateau";
        var texte = $"{genre} {v[Nom]} ({v[navire ? Enregistrement : Immatriculation]}) " + (id is null ? "enregistré." : navire ? "corrigé. Les inscriptions déjà prises gardent la fiche précédente." : "corrigé.");
        var apres = v.Where(x => changes.Contains(x.Key)).ToDictionary();
        if (partsChangees) apres[Coproprietaires] = string.Join(" ; ", parts.Select(p => p.Dit));
        var numero = ecrit.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit(texte, [numero], new TraceGeste("reglage", $"le {genre.ToLowerInvariant()} {v[Nom]}", numero, id is null ? "a cree" : "a modifie", avant is null ? null : changes.ToDictionary(c => c, c => avant[c]), apres));
    }

    private static SqlParameter Parametre(string colonne, object? valeur) => valeur is null
        ? new("@" + colonne, colonne == "DateImmatriculation" ? System.Data.SqlDbType.Date : System.Data.SqlDbType.NVarChar) { Value = DBNull.Value } : new("@" + colonne, valeur);

    /// <summary>Les numeros et le nom en capitales (CharacterCasing des Designer), un nombre et une date dans leur forme de fiche ; une valeur illisible reste telle quelle, pour etre refusee.</summary>
    private static string? Propre(string libelle, string? saisie) => saisie?.Trim() is not { } s ? null : libelle switch
    {
        Enregistrement or Immatriculation => s.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant(),
        Nom or Port or Domaine => s.ToUpperInvariant(),
        Longueur or Jauge when CriteresConsultation.Montant(s) is { } n => Nombre(n),
        DateImmatriculation when CriteresConsultation.Date(s) is { } d => FormeLigne.DateFiche(d),
        _ => s,
    };

    private static async Task ControlerAsync(GesteEnCours geste, int? id, Dictionary<string, string> v, Dictionary<string, string>? avant, HashSet<string> changes, ChampBateau[] champs, bool navire,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        void Rouge(string champ, string message) => erreurs.Add(IssueGeste.Champ(SectionBateau, champ, message));
        foreach (var champ in navire ? new[] { Enregistrement, Nom, Port } : [Immatriculation, Nom])
            if (v[champ].Length == 0) Rouge(champ, CreationV2.Obligatoire(champ));
        foreach (var c in champs.Where(c => c.Longueur > 0 && changes.Contains(c.Libelle) && c.Libelle is not (Port or Domaine) && v[c.Libelle].Length > c.Longueur))
            Rouge(c.Libelle, $"« {c.Libelle} » : {c.Longueur.ToString(CultureInfo.InvariantCulture)} caractères au plus.");
        if (navire && changes.Contains(Port) && v[Port].Length > 0 && !QuartiersMaritimes.Connu(v[Port])) Rouge(Port, $"« {v[Port]} » n'est pas un port de la liste.");
        if (navire && changes.Contains(Domaine) && v[Domaine].Length > 0 && await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.DeFermee("TYPE_DOMAINE_COMMERCE_NAVIRE"), v[Domaine], ct))
            Rouge(Domaine, $"« {v[Domaine]} » n'est pas un domaine de la liste.");
        foreach (var champ in navire ? new[] { Longueur, Jauge } : [])
            if (changes.Contains(champ) && v[champ].Length > 0 && CriteresConsultation.Montant(v[champ]) is not (>= 0 and < 1_000_000)) Rouge(champ, $"« {champ} » : un nombre est attendu, « 12,5 » par exemple.");
        if (!navire && v[DateImmatriculation].Length > 0 && CriteresConsultation.Date(v[DateImmatriculation]) is null) Rouge(DateImmatriculation, $"« {DateImmatriculation} » : date illisible ({v[DateImmatriculation]}).");

        var cle = navire ? Enregistrement : Immatriculation;
        if (v[cle].Length == 0 || !changes.Contains(cle)) return;
        // Sous verrou jusqu'a la fin du geste : deux agents ne creent pas le meme bateau.
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) b.Nom FROM rcs.Navire AS b WITH (UPDLOCK, HOLDLOCK) WHERE b.{(navire ? "NumeroEnregistrement" : "Abrege")} = @n AND {LecteurBateaux.EstNavire("b")} = @navire AND b.Id <> @id ORDER BY b.Id DESC
            """, ct, new SqlParameter("@n", v[cle]), new SqlParameter("@navire", navire ? 1 : 0), new SqlParameter("@id", id ?? 0)))
            if (await r.ReadAsync(ct)) { Rouge(cle, $"Le numéro {v[cle]} est déjà celui de {FormeLigne.Texte(r, "Nom")} : ouvrez sa fiche pour la corriger."); return; }
        if (!navire || avant is null) return;
        await using var i = await geste.LireAsync("SELECT TOP (1) 1 AS Un FROM rcs.Surete AS s JOIN rcs.Navire AS a ON a.Id = s.IdNavire WHERE a.NumeroEnregistrement = @n", ct, new SqlParameter("@n", avant[Enregistrement]));
        if (await i.ReadAsync(ct)) Rouge(cle, "Des inscriptions sont prises sous ce numéro : il ne change plus. Créez un autre navire si c'en est un autre.");
    }

    // ------------------------------------------------------------------------------------------------ La copropriete

    /// <summary>Les titres d'un coproprietaire qui different de sa ligne enregistree.</summary>
    private static IEnumerable<string> Titres(Saisi p, Part connue) => Part.Titres.Where(t => p[t] != connue.Cellules[t]);

    private static async Task<List<Saisi>> LirePartsAsync(GesteEnCours geste, List<Part> connues, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var texte = geste.Valeur(SectionCopropriete, Coproprietaires);
        var messages = new List<string>();
        var parts = new List<Saisi>();
        List<Dictionary<string, JsonElement>>? lues = null;
        try { if (!string.IsNullOrWhiteSpace(texte)) lues = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(texte); }
        catch (JsonException) { messages.Add("La liste des copropriétaires est illisible."); }
        var lignes = texte is null ? connues.Select(c => c.Cellules)
            : (lues ?? []).Select(l => l.ToDictionary(c => c.Key, c => (c.Value.ValueKind == JsonValueKind.String ? c.Value.GetString() ?? "" : c.Value.ToString()).Trim()));
        foreach (var l in lignes.Where(l => l.Any(c => c.Key != "id" && c.Value.Length > 0)))
        {
            string C(string titre) => l.GetValueOrDefault(titre) ?? "";
            var connue = connues.FirstOrDefault(c => c.Cellules["id"] == C("id"));
            var rang = parts.Count + 1;
            void Faute(string? message) { if (message is not null) messages.Add($"Copropriétaire {rang.ToString(CultureInfo.InvariantCulture)} : {message}"); }
            var taux = CriteresConsultation.Montant(C(Part.Taux));
            var debut = CriteresConsultation.Date(C(Part.Debut));
            var physique = C(Part.Civilite).ToUpperInvariant() is not ("" or EntreeRepertoire.CiviliteMorale);
            var cellules = Part.Titres.ToDictionary(t => t, t => t switch
            {
                Part.Civilite => physique ? C(t).ToUpperInvariant() : EntreeRepertoire.CiviliteMorale,
                Part.Siren => physique ? "" : C(t).Replace(" ", "", StringComparison.Ordinal),
                Part.Forme => physique ? "" : C(t).ToUpperInvariant(),
                Part.Prenoms or Part.NomUsage => physique ? C(t) : "",
                Part.Nationalite => physique ? C(t).ToUpperInvariant() : "",
                Part.Taux => taux is { } n ? Nombre(n) : C(t), Part.Debut => debut is { } d ? FormeLigne.DateFiche(d) : C(t),
                Part.Gerant => FormeLigne.Case(CriteresConsultation.OuiNon(C(t))), Part.Ville => C(t).ToUpperInvariant(), _ => C(t),
            });
            var p = new Saisi(cellules, taux ?? 0, debut, connue);
            parts.Add(p);
            bool Change(string titre) => connue is null || p[titre] != connue.Cellules[titre];
            if (p[Part.Qui].Length == 0) Faute(CreationV2.Obligatoire(physique ? "Nom" : "Raison sociale"));
            if (physique && p[Part.Prenoms].Length == 0) Faute(CreationV2.Obligatoire(Part.Prenoms));
            if (p[Part.Taux].Length > 0 && taux is null) Faute("la part se lit en pour cent, « 50 » ou « 33,33 ».");
            else if (p.Taux <= 0 || p.Taux > 100) Faute("Les parts de détention ne peuvent pas être égales à 0.");
            if (p[Part.Debut].Length > 0 && debut is null) Faute($"« {Part.Debut} » : date illisible ({p[Part.Debut]}).");
            if (Change(Part.Siren) && p[Part.Siren].Length > 0 && !PersonnesRcs.SirenValide(p[Part.Siren])) Faute("Numéro de Siren invalide.");
            if (physique && Change(Part.Civilite)) Faute(await PersonnesRcs.CiviliteInconnueAsync(geste, p[Part.Civilite], ct));
            if (Change(Part.Nationalite)) Faute(await PersonnesRcs.NationaliteInconnueAsync(geste, p[Part.Nationalite], ct));
            if (Change(Part.Forme) && p[Part.Forme].Length > 0 && await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("FORME_JURIDIQUE_UTI"), p[Part.Forme], ct))
                Faute($"« {p[Part.Forme]} » n'est pas une forme juridique de la liste.");
            if (new[] { Part.Voie, Part.CodePostal, Part.Ville }.Count(t => p[t].Length > 0) is 1 or 2 && (Change(Part.Voie) || Change(Part.CodePostal) || Change(Part.Ville)))
                Faute("une adresse se donne avec sa voie, son code postal et sa ville.");
            foreach (var (titre, max) in new[] { (Part.Qui, 128), (Part.Prenoms, 70), (Part.NomUsage, 70), (Part.Voie, 70), (Part.CodePostal, 10), (Part.Ville, 70) })
                if (Change(titre) && p[titre].Length > max) Faute($"« {titre} » : {max.ToString(CultureInfo.InvariantCulture)} caractères au plus.");
        }
        if (messages.Count == 0 && parts.Sum(p => p.Taux) is var somme && somme != 100) messages.Add($"La somme des parts est différente de 100 ({Nombre(somme) switch { "" => "0", var s => s }}).");
        if (messages.Count > 0) erreurs.Add(IssueGeste.Champ(SectionCopropriete, Coproprietaires, string.Join(" ", messages)));
        return parts;
    }

    /// <summary>Le coproprietaire d'une nouvelle fiche. Un coproprietaire deja la reste la meme personne : la meme identite si rien d'elle ne change, sinon une de plus (PersonnesRcs.ChangerAsync).</summary>
    private static async Task EcrirePartAsync(GesteEnCours geste, int navire, Saisi p, CancellationToken ct)
    {
        var changes = p.Connue is { } c ? Titres(p, c).ToHashSet() : [.. Part.Titres];
        var adresse = p.Connue?.Adresse;
        if (changes.Overlaps([Part.Voie, Part.CodePostal, Part.Ville]))
            adresse = p[Part.Voie].Length == 0 ? null : await FacturationV2.InsererAdresseAsync(geste, new FacturationV2.AdresseSaisie(p[Part.Voie], p[Part.CodePostal], p[Part.Ville]), ct);
        var nom = new Dictionary<string, object?>
        {
            ["Civilite"] = p[Part.Civilite], ["Denomination"] = p.Physique ? null : p[Part.Qui], ["Patronyme"] = p.Physique ? p[Part.Qui] : null, ["Prenoms"] = Vide(p[Part.Prenoms]),
            ["NomUsage"] = Vide(p[Part.NomUsage]), ["Nationalite"] = Vide(p[Part.Nationalite]), ["SirenDeclare"] = Vide(p[Part.Siren]), ["FormeJuridique"] = Vide(p[Part.Forme]), ["IdAdresse"] = adresse,
        };
        // Un autre SIREN, ou une personne physique devenue societe : c'est quelqu'un d'autre.
        var autre = p.Connue is not { } deja || deja.Cellules[Part.Siren].Length > 0 && changes.Contains(Part.Siren)
                    || (deja.Cellules[Part.Civilite] == EntreeRepertoire.CiviliteMorale) == p.Physique;
        var identite = autre ? await PersonnesRcs.CreerAsync(geste, p.Physique ? PersonnesRcs.Physique : PersonnesRcs.Morale, nom, ct, entreprise: false)
            : changes.Any(t => t is not (Part.Taux or Part.Gerant or Part.Debut)) ? await PersonnesRcs.ChangerAsync(geste, p.Connue!.Identite, nom, ct, courante: null) : p.Connue!.Identite;
        await geste.InsererAsync("rcs.CoproprieteNavire", "Id", new Dictionary<string, object?>
        {
            ["IdNavire"] = navire, ["IdIdentite"] = identite, ["IdAdresse"] = adresse, ["Part"] = p.Taux, ["EstGerant"] = p[Part.Gerant] == "oui", ["DateDebut"] = p.Debut,
        }, ct);
    }

    private static object? Vide(string valeur) => valeur.Length == 0 ? null : valeur;

    // ------------------------------------------------------------------------------------------------ L'etat des inscriptions du navire

    /// <summary>L'etat des inscriptions en vigueur d'un navire, neant compris (LOT2_ETAT_END_BATEAU_HM), sans facture : celui qu'un tiers commande passe par le guichet, comme dans RIG v2.</summary>
    private static async Task<IssueGeste> EditerEtatAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        string numero;
        await using (var r = await geste.LireAsync($"SELECT b.NumeroEnregistrement, {LecteurBateaux.EstNavire("b")} AS Navire FROM rcs.Navire AS b WHERE b.Id = @id", ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Ce bateau n'est plus dans la base : rouvrez la liste.");
            if (CriteresConsultation.EntierDe(r, "Navire") != 1) return IssueGeste.Refuser("L'état par bateau n'existe que pour un navire. Les inscriptions d'un bateau fluvial sortent sur l'état d'endettement de leur débiteur.");
            numero = FormeLigne.Texte(r, "NumeroEnregistrement");
        }
        if (await PiecesRequi.LireNavireAsync(geste, numero, ct) is not { } navire) return IssueGeste.Refuser("Ce navire n'a pas de fiche en cours : enregistrez-la d'abord.");
        var (sortie, refusSortie) = await EcritureDocumentsRequi.SortieAsync(geste, null, await EcritureCommandesWeb.OperateurAsync(geste, ct), ct);
        if (sortie is null) return IssueGeste.Refuser(refusSortie!);
        var (demande, numeroDemande, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, "LPLURI", $"État des inscriptions - navire {navire.Nom}", ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        await EcritureDocumentsRequi.SurLeNavireAsync(geste, sortie, demande, new EcritureDocumentsRequi.Commande(1, new(null, null, null, "", navire.Nom, "", "", null)) { Navire = numero }, ct);
        return new IssueGeste.Fait($"État des inscriptions du navire {navire.Nom} édité, à visualiser avant l'impression.",
            [new TraceGeste("demande", $"l'état des inscriptions du navire {navire.Nom}", demande.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Demande = numeroDemande, Navire = numero })],
            [id.ToString(CultureInfo.InvariantCulture)])
        { Editions = await EditionsV2.DuGesteAsync(geste, [demande], ct) };
    }
}
