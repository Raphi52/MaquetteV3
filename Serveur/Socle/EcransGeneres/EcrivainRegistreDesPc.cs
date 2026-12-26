using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Registre des procédures collectives » (LISTEPC, « Réédition des fiches PC » de RIG v2 ; lot 39 du plan-9ec7f16d, 25/12/2026) : l'agent choisit les evenements, deux dates et au besoin un juge ou un
/// mandataire ; la demande LISTEPC et sa demande d'edition LOT2_REG_PC s'ecrivent, le document s'ouvre par « Visualiser » (Editions\RegistreDesPc.cs, les regles de recherche de RIG v2).
/// SOURCE : le processus VB6 LISTEPC (`RigV3.Repetition modele-processus LISTEPC`), ULT_LISTEPC_D.cls. Son premier type de recherche, « par date de PC », fait 85 des 86 demandes depuis 2025.
/// NON REPRIS, une demande depuis 2025 a eux tous : les sept autres types (audience, cabinet, fin de periode d'observation, organes, mandataires designes, EDCP, tous organes).
/// </summary>
internal sealed class EcrivainRegistreDesPc : IEcrivainEcran
{
    public string Procedure => "PROC_LISTEPC";
    public string Ecran => "Registre des procédures collectives";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    private const string Procedures = "Procédures", Organe = "Juge ou mandataire";
    private const string ChampType = "Événements", ChampDu = "Date de début", ChampAu = "Date de fin", ChampFonction = "Fonction", ChampNom = "Nom ou abrégé";

    /// <summary>Les types de la liste LISTEPC_DATE de RIG v2 : leur nom a l'ecran, leur libelle dans le titre du registre.</summary>
    private static readonly Dictionary<string, (string Code, string Libelle)> Types = new()
    {
        ["Tous les événements"] = ("TOUS", "Tous"), ["Clôtures"] = ("CLOT", "Clôture"), ["Ouvertures en redressement ou liquidation"] = ("RJ-LIJI", "RJ-LIJI"), ["Liquidations après redressement"] = ("LJ", "LJ"),
        ["Ouvertures et liquidations"] = ("RJ-LIJI-LJ", "RJ-LIJI-LJ"), ["Ouvertures, liquidations et plans"] = ("RJ-LIJI-LJ-PLAN", "RJ-LIJI-LJ-PLAN"), ["Plans"] = ("PLAN", "Plans"), ["Sauvegardes"] = ("SAUV", "Sauvegarde"),
        ["Ouvertures et sauvegardes"] = ("RJ-LIJI-SAUV", "RJ-LIJI-SAUV"), ["Rétablissements professionnels"] = ("RP", "Rétablissement professionnel"), ["Traitements de sortie de crise"] = ("TSC", "Traitement de sortie de crise"),
    };

    /// <summary>Les fonctions de RIG v2 (FONCTION_PC), et « Représentant, Mandataire ou Liquidateur ».</summary>
    private static readonly Dictionary<string, (string Code, string Titre)> Fonctions = new()
    {
        ["Juge-commissaire titulaire"] = ("JCT", "juge-commissaire titulaire"), ["Juge-commissaire suppléant"] = ("JCS", "juge-commissaire suppléant"), ["Administrateur judiciaire"] = ("ADJ", "administrateur judiciaire"),
        ["Mandataire ou liquidateur"] = (RegistreDesPc.FonctionMandataires, "Représentant, Mandataire ou Liquidateur"), ["Commissaire à l'exécution du plan"] = ("CEP", "commissaire à l'exécution du plan"),
        ["Commissaire-priseur"] = ("COP", "commissaire-priseur"),
    };

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string V(string section, string champ) => CreationV2.Saisi(geste, section, champ);
        var erreurs = new List<ChampEnErreur>();
        if (!Types.TryGetValue(V(Procedures, ChampType), out var type)) erreurs.Add(IssueGeste.Champ(Procedures, ChampType, "Choisissez les événements à lister."));
        var (duTexte, auTexte) = (V(Procedures, ChampDu), V(Procedures, ChampAu));
        var (du, au) = (CreationV2.Date(duTexte), CreationV2.Date(auTexte));
        if (duTexte.Length == 0) erreurs.Add(IssueGeste.Champ(Procedures, ChampDu, "Choisissez la date de début."));
        else if (du is null) erreurs.Add(IssueGeste.Champ(Procedures, ChampDu, "Cette date n'est pas valide."));
        if (auTexte.Length > 0 && au is null) erreurs.Add(IssueGeste.Champ(Procedures, ChampAu, "Cette date n'est pas valide."));
        // Une seule date : le registre de ce jour, comme RIG v2.
        if (auTexte.Length == 0) au = du;
        if (du > au) erreurs.Add(IssueGeste.Champ(Procedures, ChampAu, "La date de fin est avant la date de début."));
        var (fonctionSaisie, nom) = (V(Organe, ChampFonction), V(Organe, ChampNom));
        (string Code, string Titre) fonction = ("", "");
        if (fonctionSaisie.Length > 0 && !Fonctions.TryGetValue(fonctionSaisie, out fonction)) erreurs.Add(IssueGeste.Champ(Organe, ChampFonction, "Choisissez une fonction de la liste."));
        else if (fonction.Code.Length > 0 && nom.Length == 0) erreurs.Add(IssueGeste.Champ(Organe, ChampNom, "Indiquez le juge ou le mandataire."));
        else if (fonction.Code.Length == 0 && nom.Length > 0) erreurs.Add(IssueGeste.Champ(Organe, ChampFonction, "Choisissez la fonction de cette personne."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var (abrege, designation) = ("", "");
        if (fonction.Code.Length > 0)
        {
            var trouves = await OrganesAsync(geste, fonction.Code is "JCT" or "JCS", nom, ct);
            if (trouves.Count == 0) return IssueGeste.Refuser(IssueGeste.Champ(Organe, ChampNom, $"Personne ne répond à « {nom} »."));
            if (trouves.Count > 1) return IssueGeste.Refuser(IssueGeste.Champ(Organe, ChampNom, "Plusieurs personnes répondent, indiquez l'abrégé : " + string.Join(", ", trouves.Take(8).Select(t => $"{t.Abrege} ({t.Nom})")) + (trouves.Count > 8 ? "…" : "") + "."));
            (abrege, designation) = trouves[0];
        }
        var choix = new RegistreDesPc.Choix(type.Code, du!.Value, au!.Value, fonction.Code, abrege);
        var nombre = await RegistreDesPc.CompterAsync(geste.Base, geste.Transaction, choix, ct);
        var periode = du == au ? $"du {FormeLigne.Date(du)}" : $"du {FormeLigne.Date(du)} au {FormeLigne.Date(au)}";
        // RIG v2 n'offre pas l'edition d'une liste vide.
        if (nombre == 0) return IssueGeste.Refuser(IssueGeste.Champ(Procedures, ChampDu, $"Aucune procédure collective {periode} pour ce choix."));
        geste.Calculer($"Le registre prendra {nombre} procédure(s) collective(s).");

        var (posee, refus) = await EditionsALaDemande.PoserAsync(geste, new EditionsALaDemande.Demande("LISTEPC", "", Affaire: true, ModeArrivee: "PTT"), 0, [], ct);
        if (posee is null) return IssueGeste.Refuser(refus!);
        var titre = $"Liste des {nombre} procédures collectives du {EditionsEtatsV2.Jour(du.Value)} au {EditionsEtatsV2.Jour(au.Value)}{(abrege.Length > 0 ? $" pour {designation} ({fonction.Titre})" : "")} - {type.Libelle}";
        const string libelle = "registre des PC-1";
        await EditionsV2.DemandeEditionAsync(geste, posee.Id, EditionsV2.SansParametre(libelle, "FUSION_CRYSTAL"), libelle, null, null, "Emission directe", null, ct, new Dictionary<string, object?>
        {
            ["DMNED_CODE_MAQUETTE"] = RegistreDesPc.Maquette, ["DMNED_DESIGNATION_DESTINATAIRE"] = "Document interne", ["DMNED_AFF_AVANT_IMPRESSION"] = true, ["DMNED_GROUPAGE_AUTOMATIQUE"] = false,
            ["DMNED_PARAMETRE_GENERATION"] = RegistreDesPc.Parametres(choix, await GreffeAsync(geste, ct), titre, posee.Numero),
        });
        return await EditionsALaDemande.EcritAsync(geste, $"Registre des procédures collectives {periode} édité : {nombre} procédure(s), demande {posee.Numero} validée.", [posee],
            [EditionsALaDemande.Trace($"le registre des procédures collectives {periode}", posee, new { Type = type.Libelle, Etendue = periode, Organe = abrege, Procedures = nombre })], ct);
    }

    /// <summary>« GREFFE DU TRIBUNAL DE COMMERCE » et la ville, en capitales (PARAM_EDITIONS.PRMED_DE_NOM_MAJ).</summary>
    private static async Task<string> GreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.PARAM_EDITIONS", ct)) return "GREFFE DU TRIBUNAL DE COMMERCE";
        await using var r = await geste.LireAsync("SELECT TOP (1) PRMED_DE_NOM_MAJ FROM v2.PARAM_EDITIONS", ct);
        return $"GREFFE DU TRIBUNAL DE COMMERCE {(await r.ReadAsync(ct) ? FormeLigne.Texte(r, "PRMED_DE_NOM_MAJ").Trim() : "")}".Trim();
    }

    /// <summary>Le juge ou le mandataire : son abrege exact, a defaut son nom.</summary>
    private static async Task<List<(string Abrege, string Nom)>> OrganesAsync(GesteEnCours geste, bool juge, string saisi, CancellationToken ct)
    {
        var trouves = new List<(string Abrege, string Nom)>();
        await using (var r = await geste.LireAsync(juge
                ? $"SELECT DISTINCT j.JUG_ABREGE AS Abrege, {OrganesPc.CiviliteNomPrenom("j.JUG_CIVILITE", "j.JUG_NOM", "j.JUG_PRENOM")} AS Nom FROM v2.JUGE AS j WHERE ISNULL(j.JUG_ABREGE, '') <> '' AND (j.JUG_ABREGE = @t OR j.JUG_NOM LIKE @contient) ORDER BY 1"
                : $"SELECT DISTINCT m.MNDPC_ABREGE AS Abrege, {OrganesPc.CiviliteNomPrenom("m.MNDPC_CIVILITE", "m.MNDPC_NOM", "m.MNDPC_COMPLEMENT_NOM")} AS Nom FROM v2.MANDATAIRE_PC AS m WHERE ISNULL(m.MNDPC_ABREGE, '') <> '' AND (m.MNDPC_ABREGE = @t OR m.MNDPC_NOM LIKE @contient) ORDER BY 1",
                ct, new SqlParameter("@t", saisi), new SqlParameter("@contient", FormeLigne.Contient(saisi))))
            while (await r.ReadAsync(ct)) trouves.Add((FormeLigne.Texte(r, "Abrege").Trim(), FormeLigne.Texte(r, "Nom").Trim()));
        var exacts = trouves.Where(t => t.Abrege.Equals(saisi, StringComparison.OrdinalIgnoreCase)).ToList();
        return exacts.Count > 0 ? [exacts[0]] : trouves;
    }
}
