using System.Data;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using Contenu = RigV3.Serveur.Socle.EcransGeneres.ContenuInscriptionV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Rechercher une inscription » (PROC_RECHERCHE_INSCRIPTIONS) : la recherche des inscriptions d'endettement, et la fiche de l'une d'elles. Lecture seule ; ses quatre boutons :
/// EcrivainRechercheInscriptions.cs. Lot 3 du plan-502d009e, 30/12/2026.
///
/// SOURCE (ancien RIG) : la recherche, OPE_RECHERCHE_INSCRIPTIONS.cs (PROC_RECHERCHE_INSCRIPTIONS) ; la fiche, PROC_VINS (OPE_INFOS_GENERALES).
/// ETATS, comme sa requête : « en vigueur » = péremption après la date de fraîcheur des inscriptions (WINS) et pas de radiation ; « radiées » = une radiation ; « périmées » = péremption à cette
/// date ou avant, radiées comprises. L'écran nomme « Radiée » une inscription radiée puis périmée. Tri : les plus récentes d'abord (date, puis numéro), plafond compris.
/// REFUS : une date de début qui n'est pas avant la date de fin. L'écran le dit (ResultatsEnColonnes.tsx) ; ici, la liste est vide.
/// ECARTS, voulus :
///   - sans critère, ou avec l'état seul, les 50 dernières inscriptions : RIG v2 refusait de chercher (lot 10, 30/12/2026) ;
///   - RIG v2 ne cherche que le SIREN, les dates, les types et l'état ; le numéro, le nom, le numéro de gestion et le créancier s'y ajoutent (demande du plan) ;
///   - un débiteur se cherche sur TOUS ceux de l'inscription : RIG v2 ne lit que le premier et rate les autres (6 384 inscriptions de RIG_DEV en ont plusieurs) ;
///   - une inscription sans premier débiteur ou sans créancier est gardée : la jointure de RIG v2 la cachait (727 et 237 sur 258 707) ;
///   - RIG v2 s'arrête à 50 lignes sans le dire ; ici le plafond du serveur, et le nombre total s'affiche.
/// HISTORIQUE : RIG v2 ne garde ni qui a changé quel champ, ni quand. XINSH n'est pas un journal : c'est la saisie d'une inscription reprise d'un ancien registre. L'historique réunit donc ce que la
/// base sait : ses demandes, ses passages au registre, et le journal des gestes, qui nomme les champs corrigés.
/// </summary>
internal sealed partial class LecteurRechercheInscriptions : IRechercheEcran, IFicheEcran, IChoixEcran
{
    internal const string CodeProcedure = "PROC_RECHERCHE_INSCRIPTIONS", Groupe = "Inscriptions";
    public string Procedure => CodeProcedure;

    internal const string CritereNumero = "Numéro d'inscription", CritereDebiteur = "Nom du débiteur", CritereSiren = "SIREN du débiteur", CritereGestion = "Numéro de gestion",
                          CritereCreancier = "Créancier", CritereType = "Type", CritereDates = "Date d'inscription", CritereEtat = "État";
    /// <summary>Une inscription sans débiteur ou sans créancier : RIG_DEV en a (727 et 237 sur 258 707), l'écran le dit.</summary>
    private const string NonRenseigne = "Non renseigné";
    internal const string EnVigueur = "En vigueur", Radiees = "Radiées", Perimees = "Périmées";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereNumero, CritereDebiteur, CritereSiren, CritereGestion, CritereCreancier, CritereType, CritereDates, CritereEtat];

    /// <summary>Sans critère : les dernières inscriptions, au nombre que dit l'invite du descripteur (Pont/EcransGeneres/RechercheInscriptions.cs).</summary>
    private const int DernieresSansCritere = 50;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    private const string NomPartie = "COALESCE(NULLIF(LTRIM(RTRIM({0}.Denomination)), ''), NULLIF(LTRIM(RTRIM({0}.Designation)), ''), LTRIM(RTRIM(CONCAT({0}.Patronyme, ' ', {0}.Prenoms))))";
    internal static string Nom(string alias) => string.Format(CultureInfo.InvariantCulture, NomPartie, alias);

    internal static string Partie(string qualite, string filtre) => $"i.Id IN (SELECT b.IdSurete FROM rcs.PartieSureteNommee AS b WHERE b.Qualite = N'{qualite}' AND ({filtre}))";
    internal static string ParNom(string qualite, string p) => Partie(qualite, $"b.Denomination LIKE {p} OR b.Designation LIKE {p} OR CONCAT(b.Patronyme, ' ', b.Prenoms) LIKE {p}");

    /// <summary>Le débiteur est l'entreprise du dossier : la même personne, ou le même SIREN.</summary>
    private static string ParGestion(string p) => $"""
        i.Id IN (SELECT b.IdSurete FROM rcs.Dossier AS d JOIN rcs.Identite AS c ON c.Id = d.IdIdentite JOIN rcs.Identite AS x ON x.IdPersonne = c.IdPersonne
                 JOIN rcs.PartieSurete AS b ON b.IdIdentite = x.Id AND b.Qualite = N'Debiteur' WHERE d.Genre = N'Rcs' AND d.NumeroGestion LIKE {p}
                 UNION SELECT b.IdSurete FROM rcs.Dossier AS d JOIN rcs.PartieSureteNommee AS b ON b.Siren = d.Siren AND b.Qualite = N'Debiteur'
                 WHERE d.Genre = N'Rcs' AND d.NumeroGestion LIKE {p} AND LEN(d.Siren) = 9)
        """;

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        static string Debut(string v) => FormeLigne.Contient(CriteresConsultation.Numero(v))[1..];
        var f = new FiltresRecherche();
        if (recherche.Texte?.Trim() is { Length: > 0 } texte)
        {
            var gestion = NumeroDeGestion().IsMatch(CriteresConsultation.Numero(texte));
            var clause = $"i.NumeroInscription LIKE @texteNumero OR {ParNom("Debiteur", "@texte")} OR {ParNom("Creancier", "@texte")} OR {Partie("Debiteur", "b.Siren = @texteSiren")}";
            (string, object?)[] valeurs = [("@texte", FormeLigne.Contient(texte)), ("@texteNumero", FormeLigne.Contient(CriteresConsultation.Numero(texte))), ("@texteSiren", CriteresConsultation.Numero(texte))];
            if (gestion) f.Ajouter($"{clause} OR {ParGestion("@texteGestion")}", [.. valeurs, ("@texteGestion", Debut(texte))]);
            else f.Ajouter(clause, valeurs);
        }
        if (recherche.Critere(CritereNumero) is { } numero) f.Ajouter("i.NumeroInscription LIKE @numero", ("@numero", FormeLigne.Contient(CriteresConsultation.Numero(numero))));
        if (recherche.Critere(CritereDebiteur) is { } debiteur) f.Ajouter(ParNom("Debiteur", "@debiteur"), ("@debiteur", FormeLigne.Contient(debiteur)));
        if (recherche.Critere(CritereSiren) is { } siren) f.Ajouter(Partie("Debiteur", "b.Siren = @siren"), ("@siren", CriteresConsultation.Numero(siren)));
        if (recherche.Critere(CritereGestion) is { } dossier) f.Ajouter(ParGestion("@gestion"), ("@gestion", Debut(dossier)));
        if (recherche.Critere(CritereCreancier) is { } creancier) f.Ajouter(ParNom("Creancier", "@creancier"), ("@creancier", FormeLigne.Contient(creancier)));
        if (recherche.Critere(CritereType) is { } types)
        {
            var codes = types.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).Select((c, n) => ($"@type{n}", (object?)c)).ToArray();
            if (codes.Length > 0) f.Ajouter($"i.TypeSurete IN ({string.Join(", ", codes.Select(c => c.Item1))})", codes);
        }
        if (recherche.Critere(CritereDates) is { } dates)
        {
            var (du, au) = dates.Split('|') is [var a, var b] ? (a, b) : (dates, "");
            var (debut, fin) = (CriteresConsultation.Date(du), CriteresConsultation.Date(au));
            // Une date qui ne se lit pas ne retrouve rien, comme deux dates dans le mauvais ordre.
            if (debut is null && du.Trim().Length > 0 || fin is null && au.Trim().Length > 0 || debut >= fin) return new LignesLues([], 0);
            if (debut is { } d) f.Ajouter("i.DateInscription >= @du", ("@du", d));
            if (fin is { } x) f.Ajouter("i.DateInscription <= @au", ("@au", x));
        }
        if (f.Vide)
        {
            f.Ajouter("i.DateInscription <= @jour", ("@jour", aujourdhui.Date));
            plafond = Math.Min(plafond, DernieresSansCritere);
        }
        var fraicheur = await DemandeInscriptionV2.FraicheurAsync(Hors(baseGreffe), ct) ?? aujourdhui.Date;
        const string radiee = "EXISTS (SELECT 1 FROM rcs.FormaliteSurete AS x WHERE x.IdSurete = i.Id AND x.Nature = N'Radiation')";
        switch (recherche.Critere(CritereEtat)?.Trim())
        {
            case EnVigueur: f.Ajouter($"i.DatePeremption > @f AND NOT {radiee}"); break;
            case Radiees: f.Ajouter(radiee); break;
            case Perimees: f.Ajouter("i.DatePeremption <= @f"); break;
        }
        return await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT i.Id, i.NumeroInscription, i.DateInscription, i.DatePeremption, i.MontantTotal, i.Monnaie, p.Total, r.DateEffet AS DateRadiation, r.Id AS IdRadiation, t.Libelle AS TypeClair, i.TypeSurete,
                   COALESCE(NULLIF(m.LibelleAbrege, ''), i.Monnaie) AS MonnaieClaire,
                   (SELECT TOP (1) {Nom("b")} FROM rcs.PartieSureteNommee AS b WHERE b.IdSurete = i.Id AND b.Qualite = N'Debiteur' ORDER BY b.Ordre, b.Id) AS Debiteur,
                   (SELECT TOP (1) {Nom("c")} FROM rcs.PartieSureteNommee AS c WHERE c.IdSurete = i.Id AND c.Qualite = N'Creancier' ORDER BY c.Ordre, c.Id) AS Creancier
            FROM (SELECT TOP (@plafond) i.Id, COUNT(*) OVER () AS Total FROM rcs.Surete AS i WHERE 1 = 1{f.EnSuite} ORDER BY i.DateInscription DESC, i.NumeroInscription DESC) AS p
            JOIN rcs.Surete AS i ON i.Id = p.Id LEFT JOIN rcs.TypeSurete AS t ON t.Code = i.TypeSurete LEFT JOIN ref.Monnaie AS m ON m.Code = i.Monnaie
            OUTER APPLY (SELECT TOP (1) x.Id, x.DateEffet FROM rcs.FormaliteSurete AS x WHERE x.IdSurete = i.Id AND x.Nature = N'Radiation' ORDER BY x.Ordre) AS r
            ORDER BY i.DateInscription DESC, i.NumeroInscription DESC
            """, r => Ligne(r, fraicheur), ct, f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@f", SqlDbType.Date) { Value = fraicheur }));
    }

    private static LigneLue Ligne(SqlDataReader r, DateTime fraicheur)
    {
        var (numero, type, peremption, radiation) = (FormeLigne.Texte(r, "NumeroInscription"), Clair(FormeLigne.Texte(r, "TypeClair"), FormeLigne.Texte(r, "TypeSurete")), FormeLigne.DateDe(r, "DatePeremption"), FormeLigne.DateDe(r, "DateRadiation"));
        var (etat, libelle) = EtatDe(r["IdRadiation"] is not DBNull, peremption, fraicheur);
        var (debiteur, creancier, montant) = (FormeLigne.Texte(r, "Debiteur"), FormeLigne.Texte(r, "Creancier"), CriteresConsultation.Decimal(r, "MontantTotal"));
        return new LigneLue(debiteur.Length > 0 ? debiteur : "Débiteur non renseigné", FormeLigne.Joindre($"Inscription {numero}", type, $"du {FormeLigne.Date(FormeLigne.DateDe(r, "DateInscription"))}"), Groupe, etat, [])
        {
            Id = $"I{r.GetInt32(0).ToString(CultureInfo.InvariantCulture)}",
            Valeurs = [numero, type, FormeLigne.DateFiche(FormeLigne.DateDe(r, "DateInscription")), libelle, FormeLigne.DateFiche(radiation), FormeLigne.DateFiche(peremption),
                       // L'écran met « € » ; une autre monnaie s'écrit entière.
                       FormeLigne.Texte(r, "Monnaie") is "EUR" ? CriteresConsultation.MontantFiche(montant) : Montant(montant, FormeLigne.Texte(r, "MonnaieClaire")), debiteur.Length > 0 ? debiteur : "Sans débiteur", creancier.Length > 0 ? creancier : NonRenseigne],
        };
    }

    /// <summary>L'état d'une inscription à la date de fraîcheur : son code d'écran et son nom.</summary>
    private static (string Code, string Libelle) EtatDe(bool radiee, DateTime? peremption, DateTime fraicheur)
        => radiee ? ("Validee", "Radiée") : peremption is null ? ("AFaire", "Sans péremption") : peremption <= fraicheur ? ("EnCours", "Périmée") : ("AFaire", EnVigueur);

    /// <summary>Le nom d'un type d'inscription, le même sur tous les écrans ; un type propre au greffe garde le sien.</summary>
    internal static string Clair(string libelle, string code) => TypesInscription.Libelle(code) ?? (libelle.Length > 0 ? Majuscule(libelle) : code);
    private static string Majuscule(string t) => t.Length == 0 ? t : char.ToUpper(t[0], CultureInfo.GetCultureInfo("fr-FR")) + t[1..];
    internal static string Montant(decimal? m, string monnaie) => m is null ? "" : $"{CriteresConsultation.Euros(m)[..^2]} {monnaie}".TrimEnd();
    internal static DemandeInscriptionV2.Lecture Hors(SqlConnection cn) => (sql, ct, p) => LectureV2.LireAsync(cn, sql, ct, p);

    [GeneratedRegex(@"^\d{4}[A-Z]\d+$")]
    private static partial Regex NumeroDeGestion();

    /// <summary>Les types à cocher, à leur libellé.</summary>
    public async Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct)
        => new(null, new Dictionary<string, InscritAuDossier[]>(), new Dictionary<string, CodeAChoisir[]>
        {
            ["types"] = TypesInscription.Nommer(await InscritsDuDossier.CodesAsync(baseGreffe, "SELECT Code, COALESCE(NULLIF(RTRIM(Libelle), ''), Code) FROM rcs.TypeSurete WHERE EstActif = 1 OR EXISTS (SELECT 1 FROM rcs.Surete AS i WHERE i.TypeSurete = Code) ORDER BY 2", ct)),
        });

    // ------------------------------------------------------------------------------------------------------------------ LA FICHE

    /// <summary>Dite dès la première section ; « Radiation » en garde le texte et le numéro au registre.</summary>
    internal const string DateRadiation = "Date de radiation";
    internal const string SectionInscription = "Inscription", SectionCreance = "Créance", SectionParties = "Débiteurs et créanciers", SectionBiens = "Biens concernés", SectionMentions = "Mentions en marge",
                          SectionRadiation = "Radiation", SectionRenouvellements = "Renouvellements", SectionActes = "Actes et warrant", SectionPieces = "Pièces et éditions", SectionHistorique = "Historique";

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (id.Length < 2 || id[0] != 'I' || !int.TryParse(id[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        var lire = Hors(baseGreffe);
        if (await DemandeInscriptionV2.LireAsync(lire, n, false, ct) is not { } i) return null;
        var fraicheur = await DemandeInscriptionV2.FraicheurAsync(lire, ct) ?? maintenant.Date;
        async Task<List<Rangee>> Lignes(string sql) => await Rangee.ToutesAsync(baseGreffe, sql, ct, new SqlParameter("@i", n));
        var radiation = (await Lignes("SELECT TOP (1) DateEffet, DateFormalite, NumeroRegistre, Texte FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'Radiation' ORDER BY Ordre")).FirstOrDefault();
        var type = (await Lignes("SELECT t.Libelle FROM rcs.Surete AS i JOIN rcs.TypeSurete AS t ON t.Code = i.TypeSurete WHERE i.Id = @i")).FirstOrDefault()?.T("Libelle") ?? "";
        var debiteurs = await Lignes(RequeteParties.Replace("/*q*/", "Debiteur", StringComparison.Ordinal));
        var creanciers = await Lignes(RequeteParties.Replace("/*q*/", "Creancier", StringComparison.Ordinal));
        var clairs = new Clairs(baseGreffe);
        // Une seule connexion : ses lectures se suivent.
        var (lesDebiteurs, lesCreanciers) = (await clairs.LignesAsync(Contenu.Debiteurs, n, ct), await clairs.LignesAsync(Contenu.Creanciers, n, ct));

        var inscription = (await Contenu.LireAsync(baseGreffe, null, Contenu.Inscription, n, ct))[0].Cellules;
        var creance = (await Contenu.LireAsync(baseGreffe, null, Contenu.Creance, n, ct)).FirstOrDefault()?.Cellules;
        var monnaie = creance is null ? "" : creance["Monnaie"] == "EUR" ? "€" : await clairs.DireAsync("ref.Monnaie", creance["Monnaie"], ct);
        ChampFiche Creance(string titre) => new(titre, creance?.GetValueOrDefault(titre) ?? "");
        ChampFiche Somme(string titre) => new(titre, decimal.TryParse(creance?.GetValueOrDefault(titre), CultureInfo.InvariantCulture, out var m) ? Montant(m, monnaie) : "");
        // fix-ok: le taux est rangé avec ses décimales nulles (« 3.420000 ») et s'affichait tel quel, sans unité.
        ChampFiche Taux(string titre) => new(titre, decimal.TryParse(creance?.GetValueOrDefault(titre), CultureInfo.InvariantCulture, out var t) ? t.ToString("0.####", CultureInfo.GetCultureInfo("fr-FR")) + " %" : creance?.GetValueOrDefault(titre) ?? "");
        ChampFiche Reprise(string titre) => new(titre, inscription[titre]);

        var commentaires = await clairs.LignesAsync(Contenu.Commentaires, n, ct);
        var warrant = await clairs.LignesAsync(Contenu.Warrant, n, ct);
        var mentions = await Lignes("SELECT m.DateEffet, m.DateFormalite, m.NumeroRegistre, m.Texte, COALESCE(NULLIF(t.Libelle, ''), m.TypeMention) AS TypeClair FROM rcs.FormaliteSurete AS m LEFT JOIN rcs.TypeMentionSurete AS t ON t.Code = m.TypeMention WHERE m.IdSurete = @i AND m.Nature = N'Mention' ORDER BY m.Ordre, m.Id");
        var affaire = await LectureDossierJudiciaire.LireAsync(baseGreffe, i.Numero, ct);

        var nom = debiteurs.Select(d => d.T("Nom")).FirstOrDefault(x => x.Length > 0);
        return new FicheEcran(CodeProcedure, id, FormeLigne.Joindre($"Inscription {i.Numero}", Clair(type, i.Type), nom),
        [
            new(SectionInscription,
            [
                new(CritereNumero, i.Numero), new("Type d'inscription", Clair(type, i.Type)), new(CritereEtat, EtatDe(radiation is not null, i.Peremption, fraicheur).Libelle),
                Reprise("Date d'inscription"), Reprise("Date d'effet"), Reprise("Date de péremption"), new(DateRadiation, FormeLigne.DateFiche(radiation?.D("DateEffet"))), Reprise("Date de diffusion"), new("Numéro au registre", i.Registre ?? ""),
                Reprise("Renouvelable"), Reprise("Par transfert"),
            ]),
            new(SectionCreance,
            [
                Somme("Montant total"), Somme("Montant principal"), Somme("Montant des accessoires"), Taux("Taux d'intérêt"), Creance("Date d'expiration"), Creance("Date d'échéance"), Creance("Durée"),
                Creance("Créances futures"), new("Clauses particulières", string.Join(" · ", Contenu.Creance.Colonnes.Where(c => c.Nature == Contenu.Nature.Case && creance?[c.Titre] == "oui").Select(c => c.Titre))),
            ]),
            new(SectionParties,
            [
                CriteresConsultation.Tableau("Débiteurs", ["Débiteur", "SIREN", "Dossier au registre", "Adresse", "Précisions"],
                    [.. debiteurs.Select(d => new[] { d.T("Nom"), FormeLigne.Siren(d.T("Siren")), FormeLigne.NumeroGestion(d.T("NumeroGestion")), Adresse(d, ""), PrecisionsDe(lesDebiteurs, d) })]),
                CriteresConsultation.Tableau("Créanciers", ["Créancier", "SIREN", "Adresse", "Domicile élu", "Précisions"],
                    [.. creanciers.Select(c => new[] { c.T("Nom"), FormeLigne.Siren(c.T("Siren")), Adresse(c, ""), string.Join(", ", new[] { c.T("DomicileElu"), Adresse(c, "Elu") }.Where(x => x.Length > 0)), PrecisionsDe(lesCreanciers, c) })]),
                CriteresConsultation.Tableau("Autres acteurs", ["Acteur", "SIREN", "Adresse", "Précisions"], await clairs.TableauAsync(Contenu.Acteurs, n, ct, ["Raison sociale", "Patronyme", "Prénoms"], ["SIREN"], Lieu)),
            ]),
            new(SectionBiens,
            [
                CriteresConsultation.Tableau("Biens", ["Catégorie", "Description", "Valeur", "Adresse", "Précisions"], await clairs.TableauAsync(Contenu.Biens, n, ct, ["Catégorie"], ["Description"], ["Valeur"], Lieu)),
                CriteresConsultation.Tableau("Parts nanties", ["Société", "SIREN", "Nombre de parts", "Valeur nominale", "Précisions"], await clairs.TableauAsync(Contenu.Parts, n, ct, ["Dénomination"], ["SIREN"], ["Nombre de parts"], ["Valeur nominale"])),
            ]),
            new(SectionMentions,
            [
                CriteresConsultation.Tableau("Mentions", ["Date", "Type de mention", "Texte", "Numéro au registre"], [.. mentions.Select(m => new[] { FormeLigne.Date(m.D("DateEffet") ?? m.D("DateFormalite")), Majuscule(m.T("TypeClair")), m.T("Texte"), m.T("NumeroRegistre") })]),
                CriteresConsultation.Tableau("Commentaires", ["Commentaire", "Publiable"], [.. commentaires.Select(c => new[] { c["Commentaire"], c["Publiable"] == "oui" ? "Oui" : "Non" })]),
            ]),
            new(SectionRadiation, [new("Radiée le", FormeLigne.DateFiche(radiation?.D("DateEffet"))), new("Texte de la radiation", radiation?.T("Texte") ?? ""), new("Radiation au registre", radiation?.T("NumeroRegistre") ?? "")]),
            new(SectionRenouvellements, [CriteresConsultation.Tableau("Chaîne des renouvellements", ["Numéro", "Lien", "Date", "Péremption", "État"], await RenouvellementsAsync(baseGreffe, n, fraicheur, ct))]),
            new(SectionActes,
            [
                CriteresConsultation.Tableau("Actes", ["Nature de l'acte", "Date", "Auteur", "Enregistrement", "Précisions"], await clairs.TableauAsync(Contenu.Actes, n, ct, ["Code de l'acte"], ["Date de l'acte"], ["Auteur", "Localisation de l'auteur"], ["Date d'enregistrement", "Lieu d'enregistrement"])),
                CriteresConsultation.Tableau("Warrant", ["Clause", "Valeur"], [.. warrant.SelectMany(w => w.Where(x => x.Value.Length > 0).Select(x => new[] { x.Key, x.Value == "oui" ? "Oui" : x.Value }))]),
            ]),
            new(SectionPieces, [Pieces("Pièces", affaire?.Documents ?? []), Pieces("Éditions", affaire?.Editions ?? [])]),
            new(SectionHistorique, [CriteresConsultation.Tableau("Ce qui a été fait", ["Date", "Qui", "Ce qui a été fait", "Détail"], await HistoriqueAsync(baseGreffe, i, ct))]),
        ])
        {
            GestesInactifs = await EcrivainRechercheInscriptions.InactifsAsync(lire, i, ct),
            NumeroDeLaPage = affaire is { } a && a.Documents.Length + a.Editions.Length > 0 ? i.Numero : null,
        };
    }

    private static readonly string[] Lieu = ["Adresse", "Code postal", "Ville"];

    // Les parties d'une qualité, leur adresse, et pour un débiteur son dossier au registre : le plus récent non radié, sinon le plus récent (LectureDossierJudiciaire.RequeteDebiteurs), par sa personne ou son SIREN.
    private static readonly string RequeteParties = $"""
        SELECT b.Id, {Nom("b")} AS Nom, b.Siren, b.DomicileElu, s.NumeroGestion, {Voie("a", "")}, {Voie("e", "Elu")}
        FROM rcs.PartieSureteNommee AS b LEFT JOIN rcs.Adresse AS a ON a.Id = b.IdAdresse LEFT JOIN rcs.Adresse AS e ON e.Id = b.IdAdresseDomicileElu
        OUTER APPLY (SELECT TOP (1) d.NumeroGestion FROM rcs.Dossier AS d WHERE b.Qualite = N'Debiteur' AND d.Genre = N'Rcs' AND ({PersonnesRcs.MemePersonne("d.IdIdentite", "b.IdIdentite")} OR LEN(b.Siren) = 9 AND d.Siren = b.Siren)
                     ORDER BY CASE WHEN d.DateRadiation IS NULL THEN 0 ELSE 1 END, d.Id DESC) AS s
        WHERE b.IdSurete = @i AND b.Qualite = N'/*q*/' ORDER BY b.Ordre, b.Id
        """;

    private static string Voie(string a, string suffixe)
        => $"LTRIM(RTRIM(CONCAT({a}.NumeroVoie + ' ', {a}.ComplementNumero + ' ', {a}.TypeVoie + ' ', {a}.NomVoie))) AS Voie{suffixe}, {a}.CodePostal AS CodePostal{suffixe}, {a}.Localite AS Localite{suffixe}";
    private static string Adresse(Rangee r, string suffixe) => Adresse(r.T("Voie" + suffixe), r.T("CodePostal" + suffixe), r.T("Localite" + suffixe));
    private static string Adresse(string voie, string codePostal, string ville) => string.Join(", ", new[] { voie, $"{codePostal} {ville}".Trim(' ', '.', ',') }.Where(x => x.Length > 0));

    /// <summary>Ce que les colonnes d'une partie ne montrent pas : sa naissance, sa forme juridique...</summary>
    private static string PrecisionsDe(List<Dictionary<string, string>> lignes, Rangee partie)
        => Clairs.Precisions(lignes.First(l => l["Id"] == partie.N("Id")!.Value.ToString(CultureInfo.InvariantCulture)),
            ["Id", "Nom", "Dénomination", "Désignation", "Patronyme", "Prénoms", "SIREN", "Domicile élu", .. Lieu, "Adresse du domicile élu", "Code postal du domicile élu", "Ville du domicile élu"]);

    private static ChampFiche Pieces(string libelle, ElementLu[] elements) => CriteresConsultation.Tableau(libelle, ["Date", "Document", "Origine", "Fichier"],
        [.. elements.Select(e => new[] { FormeLigne.Date(e.Date), e.Libelle, e.Origine, e.Document?.Etat switch
        {
            EtatDocument.Base or EtatDocument.Web => "Disponible", EtatDocument.VidiGed => "Archivé, pas encore repris ici", EtatDocument.NonNumerise => "Pas encore numérisé",
            EtatDocument.NonNumerisable => "Sans fichier", _ => "Fichier absent",
        } })]);

    /// <summary>La chaîne entière : celles que cette inscription renouvelle, et celles qui la renouvellent.</summary>
    private static async Task<string[][]> RenouvellementsAsync(SqlConnection cn, int id, DateTime fraicheur, CancellationToken ct)
        => [.. (await Rangee.ToutesAsync(cn, """
            WITH avant AS (SELECT i.Id, i.IdSuretePrecedente, 0 AS Rang FROM rcs.Surete AS i WHERE i.Id = @i
                           UNION ALL SELECT p.Id, p.IdSuretePrecedente, a.Rang - 1 FROM avant AS a JOIN rcs.Surete AS p ON p.Id = a.IdSuretePrecedente WHERE a.Rang > -50),
                 apres AS (SELECT i.Id, 0 AS Rang FROM rcs.Surete AS i WHERE i.Id = @i
                           UNION ALL SELECT s.Id, a.Rang + 1 FROM apres AS a JOIN rcs.Surete AS s ON s.IdSuretePrecedente = a.Id WHERE a.Rang < 50)
            SELECT i.NumeroInscription, i.DateInscription, i.DatePeremption, c.Rang, CASE WHEN EXISTS (SELECT 1 FROM rcs.FormaliteSurete AS r WHERE r.IdSurete = i.Id AND r.Nature = N'Radiation') THEN 1 ELSE 0 END AS Radiee
            FROM (SELECT Id, Rang FROM avant UNION SELECT Id, Rang FROM apres) AS c JOIN rcs.Surete AS i ON i.Id = c.Id ORDER BY c.Rang, i.DateInscription, i.Id
            """, ct, new SqlParameter("@i", id))) is { Count: > 1 } chaine
            ? chaine.Select(l => new[] { l.T("NumeroInscription"), l.N("Rang") switch { 0 => "Cette inscription", < 0 => "Avant elle", _ => "Son renouvellement" },
                FormeLigne.Date(l.D("DateInscription")), FormeLigne.Date(l.D("DatePeremption")), EtatDe(l.N("Radiee") == 1, l.D("DatePeremption"), fraicheur).Libelle })
            : []];

    /// <summary>Ses demandes, ses passages au registre et le journal des gestes, les plus récents d'abord.</summary>
    private static async Task<string[][]> HistoriqueAsync(SqlConnection cn, DemandeInscriptionV2.Inscription i, CancellationToken ct)
    {
        var lignes = new List<(DateTime Quand, bool Heure, string Qui, string Quoi, string Detail)>();
        foreach (var d in await Rangee.ToutesAsync(cn, $"""
            SELECT d.NumeroDemande, d.CreeLe, d.ValideeLe, d.NomAgent, COALESCE(NULLIF(f.Libelle, ''), d.CodeFonction) AS Traitement, e.Libelle AS EtatClair
            FROM rcs.DemandeLiee AS d LEFT JOIN soc.Fonction AS f ON f.Code = d.CodeFonction LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = d.Etat WHERE d.IdSurete = @i AND d.CreeLe IS NOT NULL
            """, ct, new SqlParameter("@i", i.Id)))
            lignes.Add((d.D("CreeLe")!.Value, true, d.T("NomAgent"), $"Demande {d.T("NumeroDemande")} : {d.T("Traitement")}", FormeLigne.Joindre(d.T("EtatClair"), d.D("ValideeLe") is { } v ? $"validée le {FormeLigne.Date(v)}" : null)));
        foreach (var f in await Rangee.ToutesAsync(cn, """
            SELECT f.Nature, f.DateFormalite, f.NumeroRegistre, t.Libelle FROM rcs.FormaliteSurete AS f LEFT JOIN rcs.TypeMentionSurete AS t ON t.Code = f.TypeMention WHERE f.IdSurete = @i AND f.DateFormalite IS NOT NULL
            """, ct, new SqlParameter("@i", i.Id)))
            lignes.Add((f.D("DateFormalite")!.Value, false, "Greffe", f.T("Nature") switch { "Mention" => "Mention portée au registre", "Radiation" => "Radiation portée au registre", _ => "Inscription portée au registre" },
                FormeLigne.Joindre(Majuscule(f.T("Libelle")), f.T("NumeroRegistre") is { Length: > 0 } registre ? $"n° {registre}" : null)));
        // Le journal n'est rangé que par instant : rien n'y est avant l'inscription.
        foreach (var j in await Rangee.ToutesAsync(cn, """
            SELECT j.Instant, j.Agent, j.Verbe, j.Apres FROM soc.Journal AS j
            WHERE j.Instant >= @d AND j.Famille = 'dossier' AND j.Verbe <> 'a ouvert' AND (j.Objet = @objet OR j.Objet LIKE @demande)
            """, ct, new SqlParameter("@d", i.Date), new SqlParameter("@objet", $"l'inscription {i.Numero}"), new SqlParameter("@demande", $"%(inscription {i.Numero})")))
        {
            var (quoi, detail) = Geste(j.T("Verbe"), j.T("Apres"));
            lignes.Add((DateTime.SpecifyKind(j.D("Instant")!.Value, DateTimeKind.Utc).ToLocalTime(), true, j.T("Agent"), quoi, detail));
        }
        return [.. lignes.OrderByDescending(l => l.Quand).Select(l => new[] { l.Heure && l.Quand.TimeOfDay > TimeSpan.Zero ? $"{FormeLigne.Date(l.Quand)} à {l.Quand:HH:mm}" : FormeLigne.Date(l.Quand), l.Qui, l.Quoi, l.Detail })];
    }

    /// <summary>Un geste du journal, en mots : ce que l'écrivain a noté (EcrivainRadiationInscription, EcrivainRenouvellementInscription, EcrivainCorrectionInscription, EcrivainMentionsEnMarge).</summary>
    private static (string Quoi, string Detail) Geste(string verbe, string apres)
    {
        Dictionary<string, JsonElement> lu = [];
        try { if (apres.Length > 0) lu = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(apres) ?? []; }
        catch (JsonException) { /* une trace qui n'est pas un objet : le geste se dit sans détail */ }
        string V(string cle) => lu.TryGetValue(cle, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString()!.Trim(), JsonValueKind.Array => string.Join(", ", v.EnumerateArray().Select(x => x.ToString())), JsonValueKind.Null => "", _ => v.ToString(),
        } : "";
        string? Avec(string mot, string cle) => V(cle) is { Length: > 0 } v ? $"{mot} {v}" : null;
        var quoi = lu.ContainsKey("Corrige") ? "Correction" : lu.ContainsKey("RenouveleePar") || lu.ContainsKey("Renouvelle") ? "Renouvellement" : lu.ContainsKey("Radiee") ? "Radiation"
                 : verbe switch { "a cree" => "Création", "a supprime" => "Suppression", _ => "Traitement de la demande" };
        return (quoi, FormeLigne.Joindre(Avec("corrigé :", "Corrige"), Avec("renouvelée par", "RenouveleePar"), Avec("renouvelle", "Renouvelle"), Avec("radiée le", "Radiee"), V("Texte"), V("Etat"), Avec("demande", "Demande")));
    }

    /// <summary>Le contenu d'une inscription avec ses codes en clair ; chaque table de libellés et chaque liste ne se lisent qu'une fois par fiche.</summary>
    private sealed class Clairs(SqlConnection cn)
    {
        private readonly Dictionary<string, Dictionary<string, string>> _tables = [];
        private readonly Dictionary<string, List<Dictionary<string, string>>> _listes = [];

        private static readonly Dictionary<string, string> Qualites = new() { ["PROPRIETAIRE"] = "Propriétaire", ["LOCAT_SANS_AVIS"] = "Locataire, sans avis au propriétaire", ["LOCAT_AVEC_AVIS"] = "Locataire, avec avis au propriétaire" };

        internal async Task<string> DireAsync(string table, string code, CancellationToken ct)
        {
            if (code.Length == 0) return "";
            if (!_tables.TryGetValue(table, out var libelles))
            {
                _tables[table] = libelles = new(StringComparer.OrdinalIgnoreCase);
                foreach (var l in await Rangee.ToutesAsync(cn, $"SELECT Code, Libelle FROM {table}", ct)) libelles[l.T("Code")] = l.T("Libelle");
            }
            return libelles.GetValueOrDefault(code) is { Length: > 0 } clair ? Majuscule(clair) : code;
        }

        internal async Task<List<Dictionary<string, string>>> LignesAsync(Contenu.Liste liste, int inscription, CancellationToken ct)
        {
            if (_listes.TryGetValue(liste.Champ, out var deja)) return deja;
            var lignes = new List<Dictionary<string, string>>();
            foreach (var l in await Contenu.LireAsync(cn, null, liste, inscription, ct))
            {
                var clair = new Dictionary<string, string>(StringComparer.Ordinal) { ["Id"] = l.Id.ToString(CultureInfo.InvariantCulture) };
                foreach (var c in liste.Colonnes)
                {
                    var valeur = l.Cellules[c.Titre];
                    clair[c.Nu] = c.Reference is { } table ? await DireAsync(table, valeur, ct)
                        : c.Nom == "CodeGreffe" ? await DireAsync("ref.Greffe", valeur, ct)
                        : c.Nature == Contenu.Nature.Montant && decimal.TryParse(valeur, CultureInfo.InvariantCulture, out var m) ? Montant(m, "")
                        : c.Titre == "SIREN" ? FormeLigne.Siren(valeur) : Qualites.GetValueOrDefault(valeur, valeur);
                }
                lignes.Add(clair);
            }
            return _listes[liste.Champ] = lignes;
        }

        /// <summary>Les lignes d'une liste, une cellule par groupe de titres ; la dernière dit tout le reste.</summary>
        internal async Task<string[][]> TableauAsync(Contenu.Liste liste, int inscription, CancellationToken ct, params string[][] colonnes)
            => [.. (await LignesAsync(liste, inscription, ct)).Select(l => colonnes.Select(c => c == Lieu ? Adresse(l[c[0]], l[c[1]], l[c[2]]) : string.Join(" ", c.Select(t => l[t]).Where(v => v.Length > 0)))
                .Append(Precisions(l, ["Id", .. colonnes.SelectMany(c => c)])).ToArray())];

        internal static string Precisions(Dictionary<string, string> ligne, string[] montrees)
            => string.Join(" · ", ligne.Where(c => c.Value.Length > 0 && !montrees.Contains(c.Key)).Select(c => c.Value == "oui" ? c.Key : $"{c.Key} : {c.Value}"));
    }
}
