using System.Globalization;
using System.Security;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Chronologique;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES EDITIONS A LA DEMANDE du registre (lot 24 du plan-9ec7f16d, 23/12/2026) : ce que RIG v2 ecrit pour les processus REGR (registres du RCS), BODCP et LBODCP (certificat de parution au
/// BODACC et sa liste), TRCJNRET (retour des demandes de B2). Leurs documents : Editions\FluxEditionsALaDemande.cs. Leurs ecrans : EcrivainRegistresRcs.cs, EcrivainParutionsBodacc.cs,
/// EcrivainRetoursCasier.cs.
/// SOURCE : le processus VB6 REGR (MODELE_PROCESSUS de RIG_DEV ; ULT_1CCREGCHRO, ULT_R9CREG, ULT_TITCERTREG) ; Edi\DLL\EdiMetier\EdiBodacc\BodaccEdiEntrant.cs:317-575 ;
/// EdiCasierJudiciaire\CasierJudiciaireEdiEntrant.cs:340-500. BODCP, LBODCP et TRCJNRET n'ont pas d'agent dans RIG v2 : le service EDI les pose au retour de la DILA ou du casier national. Une
/// reception de la V3 qui integre ces retours appelle les memes methodes (<see cref="CertificatAsync"/>, <see cref="ListeParutionsAsync"/>, <see cref="RetourCasierAsync"/>) dans son geste.
/// CE QUI S'ECRIT : la demande validee (arrivee, categorie, ligne du rapport), ses lignes d'edition « lot 1 » et leur destinataire, comme RIG v2 ; EN PLUS la demande d'edition de la V3
/// (edi.Edition) qui porte ce que le document couvre, d'ou « Visualiser » le fabrique.
/// </summary>
internal static class EditionsALaDemande
{
    /// <summary>Une demande de ces processus : <paramref name="Affaire"/> : le moteur VB6 en ouvre une (REGR), le service EDI non.</summary>
    internal sealed record Demande(string Processus, string Nom, bool Affaire = false, string ModeArrivee = "AUT")
    {
        public string? Indicatif { get; init; }
        public int? Action { get; init; }
        public int? Dossier { get; init; }
        public int? NonInscrit { get; init; }
        public string? Parametre { get; init; }
    }

    /// <summary>Une ligne d'edition et ce que son document couvre (FluxEditionsRcs.Param…). <paramref name="Parametres"/> vide : la lettre, qui se lit sur sa demande.</summary>
    internal sealed record Ligne(string Modele, short Ordre, string Sceau, (string Cle, string Valeur)[] Parametres, bool Differe = false, bool RectoVerso = false)
    {
        public string? Regle { get; init; }
        public bool Certifie { get; init; }
    }

    internal sealed record Posee(int Id, string Numero, int[] Lignes, int[] Editions);

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>La demande et ses lignes d'edition ; un refus (numerotation) annule le geste.</summary>
    internal static async Task<(Posee? Posee, string? Refus)> PoserAsync(GesteEnCours geste, Demande d, int destinataire, IReadOnlyList<Ligne> lignes, CancellationToken ct)
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return (null, refus);
        int? affaire = d.Affaire ? await geste.InsererAsync("rcs.Affaire", "Id", new Dictionary<string, object?> { ["CreeLe"] = geste.Maintenant }, ct) : null;
        var valeurs = new Dictionary<string, object?>
        {
            ["NumeroDemande"] = numero, ["Etat"] = "V", ["CodeFonction"] = d.Processus, ["Nom"] = d.Nom.Length > 255 ? d.Nom[..255] : d.Nom, ["NumeroIndicatif"] = d.Indicatif,
            ["IdAction"] = d.Action, ["IdDossier"] = d.Dossier, ["IdNonInscrit"] = d.NonInscrit, ["IdAffaire"] = affaire, ["Parametre"] = d.Parametre,
            ["EstArriveeSaisie"] = !d.Affaire, ["EstEnCours"] = false, ["CreeLe"] = geste.Maintenant, ["ModifieeLe"] = geste.Maintenant,
            ["ValideeLe"] = geste.Maintenant, ["NomAgent"] = geste.Agent.NomAffiche,
        };
        var id = await DemandesRcs.CreerAsync(geste, valeurs, ct);
        var (_, refusArrivee) = await CreationV2.EnregistrerDemandeAsync(geste, id, d.Processus, "V", ct, modeArrivee: d.ModeArrivee);
        if (refusArrivee is not null) return (null, refusArrivee);

        var compte = await DemandesRcs.CompteAsync(geste, ct);
        var (nom, bloc) = await DestinataireLuAsync(geste, destinataire, ct);
        var deLaLigne = await EditionsV2.ColonnesAsync(geste, "edi.LigneEdition", ct);
        var (posees, editions) = (new List<int>(), new List<int>());
        foreach (var l in lignes)
        {
            var ligne = await LignesEditionV2.AjouterAsync(geste, id, l.Modele, l.Ordre, null, l.Sceau, ct, rectoVerso: l.RectoVerso, idDestinataire: destinataire, idCompte: compte, differe: l.Differe);
            posees.Add(ligne);
            if (l.Regle is not null && deLaLigne.Contains("RegleDestinataire"))
                await geste.EcrireAsync("UPDATE edi.LigneEdition SET RegleDestinataire = @r WHERE Id = @l", ct, new SqlParameter("@r", l.Regle), new SqlParameter("@l", ligne));
            if (l.Certifie && deLaLigne.Contains("EstCertifiee"))
                await geste.EcrireAsync("UPDATE edi.LigneEdition SET EstCertifiee = 1, EstPdf = 1 WHERE Id = @l", ct, new SqlParameter("@l", ligne));
            if (!ModelesLotUn.ALaDemande.TryGetValue(l.Modele, out var libelle)) continue; // Un document que la V3 ne fabrique pas : sa ligne seule, l'ecran le dit.
            editions.Add(await EditionsV2.DemandeEditionAsync(geste, id, EditionsV2.SansParametre(libelle, ModelesLotUn.TypeGeneration), libelle, null, null, null, null, ct, new Dictionary<string, object?>
            {
                ["CodeMaquette"] = l.Modele, ["CodeProcessus"] = d.Processus, ["IdDestinataire"] = destinataire, ["NomDestinataire"] = nom, ["BlocAdresse"] = bloc,
                ["EstRectoVerso"] = l.RectoVerso, ["Parametres"] = "<PARAMETRES " + string.Join(" ", l.Parametres.Select(p => $"{p.Cle}=\"{SecurityElement.Escape(p.Valeur)}\"")) + " />",
            }));
        }
        return (new Posee(id, numero, [.. posees], [.. editions]), null);
    }

    private static async Task<(string? Nom, string? Bloc)> DestinataireLuAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Nom AS Nom, BlocAdresse AS BlocAdresse FROM edi.DestinataireEdition WHERE Id = @i", ct, new SqlParameter("@i", id));
        return await r.ReadAsync(ct) ? (r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1)) : (null, null);
    }

    /// <summary>LigneEdition.CreateInfoDestinataire, et ce que le processus y ajoute.</summary>
    internal static async Task<int> DestinataireAsync(GesteEnCours geste, IReadOnlyDictionary<string, object?> propres, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Transmission"] = "IMP", ["EstAdresseLibre"] = false, ["EstClient"] = false, ["EstPret"] = false, ["EstTransmis"] = false,
        };
        foreach (var (c, v) in propres) valeurs[c] = v;
        var presentes = await EditionsV2.ColonnesAsync(geste, "edi.DestinataireEdition", ct);
        return await geste.InsererAsync("edi.DestinataireEdition", "Id", valeurs.Where(v => v.Key == "Transmission" || presentes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }

    /// <summary>FileEdition.GetFileEdition(nom) puis son lot ouvert (GetTraitementEditionOuverte), cree s'il n'y en a pas ; null : le greffe n'a pas cette file.</summary>
    internal static async Task<int?> LotOuvertAsync(GesteEnCours geste, string? nom, CancellationToken ct)
    {
        int file;
        object? imprimante;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) f.Id, f.NomImprimante,
                   (SELECT TOP (1) t.Id FROM edi.Impression AS t WITH (UPDLOCK, HOLDLOCK) WHERE t.IdFileImpression = f.Id AND t.NumeroGroupe IS NULL AND t.Etat = N'I' ORDER BY t.Id)
            FROM edi.FileImpression AS f WHERE f.Code = @n ORDER BY f.Id
            """, ct, new SqlParameter("@n", (object?)nom ?? DBNull.Value)))
        {
            if (!await r.ReadAsync(ct)) return null;
            if (!r.IsDBNull(2)) return r.GetInt32(2);
            (file, imprimante) = (r.GetInt32(0), r[1]);
        }
        return await geste.InsererAsync("edi.Impression", "Id", new Dictionary<string, object?> { ["IdFileImpression"] = file, ["DebuteeLe"] = geste.Maintenant, ["NomImprimante"] = imprimante is DBNull ? null : imprimante }, ct);
    }

    /// <summary>La file d'edition de RIG v2 n'est pas au greffe : RIG v2 ne pose rien non plus (« échec récupération file édition différée »).</summary>
    internal static string SansFile(string nom) => $"La file d'édition « {nom} » n'existe pas dans ce greffe : rien n'est édité.";

    // ------------------------------------------------------------------------------------------------------------- LA PARUTION AU BODACC

    internal const string FileBodacc = "BODCP", FileCasier = "CASIER_JUDICIAIRE";

    /// <summary>Une annonce parue : son action, son dossier ou son non-inscrit (son dossier aussi, rcs.Dossier), et leur nom.</summary>
    internal sealed record Annonce(int Id, int Action, int? Dossier, int? NonInscrit, string Indicatif, string Designation);

    /// <summary>Les annonces dont RIG v2 edite le certificat : une vente (« A0107 » ou « A000… »), parue (etat 5, ou 10 pour un confirmatif), rattachee a une action (BodaccEdiEntrant._AvisPublie).</summary>
    internal const string EstAEditer = "(b.TypeAnnonce = 'A0107' OR b.TypeAnnonce LIKE 'A000%') AND b.Support = N'Bodacc' AND b.Etat IN ('5', '10')";

    internal static async Task<Annonce?> AnnonceAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        int action;
        int? dossier, nonInscrit;
        string indicatif;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) a.Id, a.IdDossier, a.IdNonInscrit, d.NumeroGestion, n.Numero FROM edi.Annonce AS b JOIN rcs.Action AS a ON a.IdAnnonceBodacc = b.Id
            LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier LEFT JOIN rcs.NonInscrit AS n ON n.IdDossier = a.IdNonInscrit WHERE b.Id = @b AND {EstAEditer} ORDER BY a.Id
            """, ct, new SqlParameter("@b", id)))
        {
            if (!await r.ReadAsync(ct)) return null;
            (action, dossier, nonInscrit) = (r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? null : r.GetInt32(2));
            indicatif = FormeLigne.Texte(r, nonInscrit is null ? "NumeroGestion" : "Numero").Trim();
        }
        return new Annonce(id, action, dossier, nonInscrit, indicatif, await FluxEditionsRcs.DesignationAsync(geste.Base, geste.Transaction, dossier, nonInscrit, ct));
    }

    /// <summary>BODCP : la lettre d'envoi puis le certificat de l'annonce, a l'adresse de la formalite d'origine.</summary>
    internal static async Task<(Posee? Posee, string? Refus)> CertificatAsync(GesteEnCours geste, Annonce a, CancellationToken ct)
    {
        if (await LotOuvertAsync(geste, FileBodacc, ct) is not { } lot) return (null, SansFile(FileBodacc));
        var destinataire = await DestinataireAsync(geste, new Dictionary<string, object?> { ["IdImpression"] = lot, ["Nom"] = Couper(a.Designation, 255), ["BlocAdresse"] = await AdresseDOrigineAsync(geste, a.Action, ct) }, ct);
        return await PoserAsync(geste, new Demande("BODCP", a.Designation) { Indicatif = Couper(a.Indicatif, 14), Action = a.Action, Dossier = a.NonInscrit is null ? a.Dossier : null, NonInscrit = a.NonInscrit }, destinataire,
        [
            new("EFORMA1_1_IMP", 1, "signature", [], Differe: true),
            new("ABODCP_1_IMP", 2, "sceau-et-signature", [(FluxEditionsRcs.ParamBodacc, a.Id.ToString(Inv))], Differe: true, RectoVerso: true),
        ], ct);
    }

    /// <summary>LBODCP : la liste des annonces parues ensemble.</summary>
    internal static async Task<(Posee? Posee, string? Refus)> ListeParutionsAsync(GesteEnCours geste, IReadOnlyList<Annonce> annonces, CancellationToken ct)
    {
        if (await LotOuvertAsync(geste, FileBodacc, ct) is not { } lot) return (null, SansFile(FileBodacc));
        var destinataire = await DestinataireAsync(geste, new Dictionary<string, object?> { ["IdImpression"] = lot, ["Nom"] = "Document interne" }, ct);
        return await PoserAsync(geste, new Demande("LBODCP", "Liste des certificats de parution au Bodacc"), destinataire,
            [new("LBODCP_1_IMP", 1, "", [(FluxEditionsRcs.ParamBodacc, string.Join(",", annonces.Select(a => a.Id)))], Differe: true, RectoVerso: true)], ct);
    }

    /// <summary>_getInfoDestinataireIniByBodacc : l'adresse de la premiere lettre d'envoi des demandes de l'action ; sinon celle de leur premiere edition imprimee ; sinon celle de leur premiere demande
    /// d'edition « EFORMA ». La premiere trouvee tranche, meme vide ou « Document interne ».</summary>
    private static async Task<string?> AdresseDOrigineAsync(GesteEnCours geste, int action, CancellationToken ct)
    {
        const string lignes = "SELECT TOP (1) i.BlocAdresse FROM rcs.DemandeLiee AS d JOIN edi.LigneEdition AS l ON l.IdDemande = d.Id JOIN edi.DestinataireEdition AS i ON i.Id = l.IdDestinataire WHERE d.IdAction = @a AND ";
        foreach (var requete in new[]
                 {
                     lignes + "l.CodeModele LIKE 'EFORMA1%' ORDER BY d.Id, l.Id",
                     lignes + "l.Transmission = 'IMP' AND l.CodeModele NOT IN ('ANOTIF_1_IMP', 'BRDART3_1_IMP', 'KBISXML_1_PDF', 'AINPI_1_IMP') ORDER BY d.Id, l.Id",
                     "SELECT TOP (1) i.BlocAdresse FROM rcs.DemandeLiee AS d JOIN edi.Edition AS e ON e.IdDemande = d.Id JOIN edi.DestinataireEdition AS i ON i.Id = e.IdDestinataire "
                     + "WHERE d.IdAction = @a AND e.CodeProcessus LIKE 'EFORMA%' ORDER BY d.Id, e.Id",
                 })
        {
            await using var r = await geste.LireAsync(requete, ct, new SqlParameter("@a", action));
            if (await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0) is { Length: > 0 } bloc && !bloc.Contains("Document interne", StringComparison.Ordinal)) return bloc;
        }
        return null;
    }

    // ------------------------------------------------------------------------------------------------------------- LE RETOUR DU CASIER JUDICIAIRE

    /// <summary>Les trois listes du retour (TRCJNRET) : leur modele, le nom de leur demande, les casiers qu'elles prennent (l'etat qu'IntegrerRig leur donne ; « IRAC » : agent commercial).</summary>
    internal static readonly (string Modele, string Nom, Func<string, string, bool> Prend)[] ListesDuCasier =
    [
        ("ACJNREPONS_1_IMP", "Réponse du casier judiciaire aux demandes de B2", (etat, _) => etat is FluxEditionsRcs.CasierNeant or FluxEditionsRcs.CasierACommuniquer),
        ("ACJNREJET_1_IMP", "Rejets de demandes de casier judiciaire", (etat, _) => etat == FluxEditionsRcs.CasierRejete),
        ("ACSCJN_1_IMP", "AC sans casier judiciaire", (etat, motif) => etat == FluxEditionsRcs.CasierNeant && motif == "IRAC"),
    ];

    /// <summary>TRCJNRET : une des listes, une demande.</summary>
    internal static async Task<(Posee? Posee, string? Refus)> RetourCasierAsync(GesteEnCours geste, string modele, string nom, IReadOnlyList<int> casiers, CancellationToken ct)
    {
        if (await LotOuvertAsync(geste, FileCasier, ct) is not { } lot) return (null, SansFile(FileCasier));
        var destinataire = await DestinataireAsync(geste, new Dictionary<string, object?>
        {
            ["IdImpression"] = lot, ["Transmission"] = "DOC", ["Nom"] = await CodeGreffeAsync(geste, ct),
        }, ct);
        return await PoserAsync(geste, new Demande("TRCJNRET", nom), destinataire, [new(modele, 1, "", [(FluxEditionsRcs.ParamCasiers, string.Join(",", casiers))], Differe: true)], ct);
    }

    private static Task<string> CodeGreffeAsync(GesteEnCours geste, CancellationToken ct) => GreffeEditions.CodeGreffeAsync(geste.Base, ct, geste.Transaction);

    // ------------------------------------------------------------------------------------------------------------- LES REGISTRES DU RCS

    /// <summary>La regle RREGR_1 de RIG v2 : le registre part au greffe lui-meme.</summary>
    internal static async Task<int> AuGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        var code = await CodeGreffeAsync(geste, ct);
        var valeurs = new Dictionary<string, object?> { ["ReferencesClient"] = code, ["EstAdresseLibre"] = true };
        await using (var r = await geste.LireAsync("""
            SELECT g.*, t.NomGreffeMinuscule AS NomDuGreffe, v.LibelleDeveloppe AS LibelleVoie, p.Libelle AS LibellePays, m.PRMED_DE_NOM_MIN AS DeVille
            FROM ref.Greffe AS g LEFT JOIN ref.TypeGreffe AS t ON t.Code = g.TypeGreffe LEFT JOIN ref.TypeVoie AS v ON v.Code = g.TypeVoie LEFT JOIN ref.Pays AS p ON p.Code = 'FRA'
            OUTER APPLY (SELECT TOP (1) PRMED_DE_NOM_MIN FROM v2.PARAM_EDITIONS) AS m WHERE g.Code = @c
            """, ct, new SqlParameter("@c", code)))
            if (await r.ReadAsync(ct))
            {
                string V(string c) => FormeLigne.Texte(r, c).Trim();
                object? Ou(string c) => V(c) is { Length: > 0 } v ? v : null;
                var nom = $"{V("NomDuGreffe")} {V("DeVille")}";
                valeurs["Nom"] = nom;
                valeurs["BlocAdresse"] = $"{nom}|{V("NumeroVoie")}  {V("LibelleVoie")} {V("NomVoie")}|{V("CodePostal")} - {V("LocalitePostale")}|{V("LibellePays")}";
                (valeurs["NumeroVoie"], valeurs["TypeVoie"], valeurs["NomVoie"], valeurs["CodePostal"], valeurs["Localite"], valeurs["Pays"])
                    = (Ou("NumeroVoie"), Ou("TypeVoie"), Ou("NomVoie"), Ou("CodePostal"), Ou("LocalitePostale"), "FRA");
            }
        return await DestinataireAsync(geste, valeurs, ct);
    }

    /// <summary>Un registre a certifier : ses bornes (la fin du precedent, sa derniere formalite), ses numeros, ses formalites.</summary>
    internal sealed record ACertifier(DateTime Debut, DateTime Fin, string Premier, string Dernier, int[] Formalites, int Anterieures);

    /// <summary>ULT_R9CREG : les formalites non certifiees, de la fin du registre precedent a la derniere du jour <paramref name="au"/>, hors dossiers « I1 », « I2 » et « AC ». Le precedent : le dernier de
    /// RIG v2 ou de la V3 (RegistreChronologique). Celles d'avant ce debut restent hors de tout registre, comme dans RIG v2 : comptees, l'ecran les dit.</summary>
    internal static async Task<ACertifier?> RegistreACertifierAsync(GesteEnCours geste, DateTime au, CancellationToken ct)
    {
        var debut = (await RegistreChronologique.PrecedentAsync(geste.Base, geste.Transaction, ct))?.Au;
        var toutes = await RegistreChronologique.NonCertifieesAsync(geste.Base, geste.Transaction, au.Date.AddDays(1), ct);
        var prises = toutes.Where(f => debut is null || f.Date >= debut).ToList();
        if (prises.Count == 0) return null;
        var numeros = prises.Select(f => f.Numero ?? "").Where(n => n.Length > 0).Order(StringComparer.Ordinal).ToList();
        return new ACertifier(debut ?? prises.Min(f => f.Date), prises.Max(f => f.Date), numeros.FirstOrDefault() ?? "", numeros.LastOrDefault() ?? "", [.. prises.Select(f => f.Id)], toutes.Count - prises.Count);
    }

    /// <summary>La certification : le numero RGCH, le registre (rcs.RegistreAuthentique), ses formalites rattachees.</summary>
    internal static async Task<(int Id, string Numero, string? Refus)> CertifierAsync(GesteEnCours geste, ACertifier r, CancellationToken ct)
    {
        var n = await geste.AttribuerNumeroAsync(new DemandeNumero(RoutesRegistreChronologique.SerieRegistre), ct);
        if (n.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(n.Numero)) return (0, "", $"Le numéro du registre (série {RoutesRegistreChronologique.SerieRegistre}) n'est pas donné : {n.Message}");
        var id = await geste.InsererAsync("rcs.RegistreAuthentique", "Id", new Dictionary<string, object?>
        {
            ["Numero"] = n.Numero, ["Premier"] = r.Premier, ["Dernier"] = r.Dernier, ["Du"] = r.Debut, ["Au"] = r.Fin,
        }, ct);
        foreach (var lot in r.Formalites.Chunk(1000))
            await geste.EcrireAsync($"UPDATE rcs.InscriptionRegistre SET IdRegistreAuthentique = @r WHERE Id IN ({string.Join(", ", lot)})", ct, new SqlParameter("@r", id));
        return (id, n.Numero, null);
    }

    internal static string Couper(string s, int n) => s.Length > n ? s[..n] : s;

    /// <summary>La trace d'une demande posee au journal des gestes.</summary>
    internal static TraceGeste Trace(string objet, Posee p, object apres) => new("demande", objet, p.Id.ToString(Inv), "a cree", null, new { Demande = p.Numero, Contenu = apres });

    /// <summary>Le geste ecrit : son message, ses demandes, « Visualiser » de chaque document.</summary>
    internal static async Task<IssueGeste> EcritAsync(GesteEnCours geste, string message, IReadOnlyList<Posee> posees, IEnumerable<TraceGeste> traces, CancellationToken ct)
        => new IssueGeste.Fait(message, [.. traces], [.. posees.Select(p => p.Id.ToString(Inv))]) { Editions = await EditionsV2.DuGesteAsync(geste, [.. posees.Select(p => p.Id)], ct) };
}
