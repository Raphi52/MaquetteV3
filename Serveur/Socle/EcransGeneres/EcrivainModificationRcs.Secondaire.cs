using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA MODIFICATION D'UN ETABLISSEMENT SECONDAIRE (MB2) ET CELLE QU'UN AUTRE GREFFE NOTIFIE (MY) : lot 4 du plan-30d57fd7, 26/12/2026. Le moteur, l'ecran et les textes sont ceux d'une MB1 ;
/// ce fichier dit ce qui leur est propre.
///
/// SOURCE : ULT_CMPMNTOBS.cls:499-505 (les textes d'un greffe hors ressort) et RIG_DEV, demandes validees depuis 2025 (826 MB2, 369 MY) :
///   - une MB2 porte sur un dossier « B2 » : son siege (HRM) est tenu par un autre greffe, son principal chez nous est un ESM. Jamais d'annonce ni de depot sans acte saisi ;
///   - une MY porte sur un dossier principal : un autre greffe y a ouvert (OETSN) ou ferme (FETSN) un etablissement de la societe, ou recoit le principal (TETSN, DAN). OETSN et FETSN
///     n'ecrivent que la liste des immatriculations hors ressort (HORS_RESSORT, ici rcs.ImmatriculationExterieure) ;
///   - la facture suit l'origine : 47 pour une notification, 44 ou 40 pour le guichet unique.
/// NON REPRIS, refuse par son nom : CESMN (2 demandes depuis 2025), et l'identite du nouveau locataire-gerant (MLOG).
/// </summary>
internal sealed partial class EcrivainModificationRcs
{
    /// <summary>Les evenements qu'un autre greffe notifie : ils nomment son ressort, et n'existent que dans une notification.</summary>
    private static readonly string[] HorsRessort = ["OETSN", "FETSN", "TETSN", "DAN"];

    /// <summary>L'ouverture d'un etablissement : creation, location-gerance, achat.</summary>
    private static readonly string[] Ouvertures = ["OETSC", "OETSL", "OETSA"];

    /// <summary>Les evenements qui se saisissent seuls sur leur ligne, et ceux qui ne designent pas d'etablissement inscrit.</summary>
    private static readonly string[] Seuls = [.. Ouvertures, "FETS", "DACR", "DAAC", "DAAP", "DALG", "TSSM", .. HorsRessort], SansDesignation = [.. Ouvertures, "DACR", "DAAC", "DAAP", "DALG", "TSSM", "OETSN", "FETSN", "DAN"];

    private static bool Secondaire(string code) => code is LecteurModificationRcs.CodeSecondaire or LecteurModificationRcs.CodeNotification or LecteurModificationRcs.CodeCivileSecondaire or LecteurModificationRcs.CodeGroupementSecondaire
        or LecteurModificationCommercant.CodeSecondaire || Transformations.TryGetValue(code, out var t) && t.Arrivee[1] == '2';

    /// <summary>Le refus d'une ligne hors ressort : hors d'une notification, sans greffe connu, ou d'un greffe ou la societe n'est pas inscrite.</summary>
    private static async Task<string?> RefusHorsRessortAsync(GesteEnCours geste, DossierModifie dossier, string processus, string code, string greffe, IReadOnlyCollection<EtablissementActif> actifs, CancellationToken ct)
    {
        if (!Secondaire(processus)) return $"« {code} » s'inscrit sur la notification d'un autre greffe ({LecteurModificationRcs.CodeNotification}).";
        if (greffe == await BodaccV2.CodeGreffeAsync(geste, ct)) return "le greffe de la notification est un autre greffe que le nôtre.";
        if (code == "DAN" && actifs.Any(e => EstPrincipal(e.Type))) return "la société a déjà un établissement principal : son début d'activité (DAN) ne s'inscrit plus.";
        if (code == "FETSN" && await ExterieureAsync(geste, dossier.Id, greffe, ct) is null) return $"la société n'a pas d'immatriculation en cours au greffe {greffe}.";
        return null;
    }

    private static async Task<int?> ExterieureAsync(GesteEnCours geste, int dossier, string greffe, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.ImmatriculationExterieure WHERE IdDossier = @d AND CodeGreffe = @g AND EstSupprimee = 0 AND EstAncienSiege = 0 ORDER BY Id DESC", ct,
            new SqlParameter("@d", dossier), new SqlParameter("@g", greffe));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>
    /// Ce qu'une ligne hors ressort change au dossier. OETSN : une immatriculation de plus, a la suite des autres. FETSN : la sienne est supprimee, sans date (246 fois sur 246), et les suivantes
    /// avancent d'un rang. TETSN et DAN : le principal est dans l'autre ressort, inscrit sans adresse ni activite (6814453, 6841383, 6895681, 7027722).
    /// </summary>
    private static async Task EcrireHorsRessortAsync(GesteEnCours geste, DossierModifie dossier, int idAction, Societe s, LigneEtablissement l, IReadOnlyCollection<EtablissementActif> actifs, CancellationToken ct)
    {
        var code = l.Codes[0];
        var nom = await EcrivainImmatriculation.NomGreffeAsync(geste, l.Greffe, ct);
        async Task<int> SuivantAsync(bool supprimees)
        {
            await using var r = await geste.LireAsync($"SELECT ISNULL(MAX(Ordre), {(supprimees ? 100_000 : 0)}) + 1 FROM rcs.ImmatriculationExterieure WHERE IdDossier = @d AND EstSupprimee = @x", ct,
                new SqlParameter("@d", dossier.Id), new SqlParameter("@x", supprimees));
            return await r.ReadAsync(ct) ? r.GetInt32(0) : 1;
        }
        switch (code)
        {
            case "OETSN":
                s.Jeton(code, "[GREFFE_HR]", nom);
                await geste.InsererAsync("rcs.ImmatriculationExterieure", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = dossier.Id, ["Ordre"] = await SuivantAsync(false), ["CodeGreffe"] = l.Greffe, ["TypeRcs"] = dossier.TypeRcs[..1] + "2",
                    ["EstAncienSiege"] = false, ["EstSupprimee"] = false, ["EstEtrangere"] = false,
                }, ct);
                return;
            case "FETSN":
                s.Jeton(code, "[GREFFE_HR_SUPPR]", nom);
                await geste.EcrireAsync("""
                    UPDATE rcs.ImmatriculationExterieure SET EstSupprimee = 1, Ordre = @o WHERE Id = @i;
                    UPDATE rcs.ImmatriculationExterieure SET Ordre = rangs.Rang
                    FROM rcs.ImmatriculationExterieure JOIN (SELECT Id AS IdRang, ROW_NUMBER() OVER (ORDER BY Ordre, Id) AS Rang FROM rcs.ImmatriculationExterieure WHERE IdDossier = @d AND EstSupprimee = 0) rangs ON rangs.IdRang = Id
                    WHERE Ordre <> rangs.Rang
                    """, ct, new SqlParameter("@o", await SuivantAsync(true)), new SqlParameter("@i", await ExterieureAsync(geste, dossier.Id, l.Greffe, ct)), new SqlParameter("@d", dossier.Id));
                return;
        }
        s.Jeton(code, "[GREFFE_PRI]", nom); s.Jeton(code, "[ADR_PRI]", "");
        if (code == "TETSN" && Designer([.. actifs], l.Designation).FirstOrDefault() is { } ancien)
            await FermerEtablissementAsync(geste, dossier.Id, ancien.Id, ancien.Type, idAction, "T", l.Devenir, ct, l);
        await geste.InsererAsync("rcs.Etablissement", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct), new Dictionary<string, object?>
        {
            ["IdDossier"] = dossier.Id, ["IdActionOuverture"] = idAction, ["TypeAdresse"] = dossier.Physique ? "EPP" : "EPM", ["Ordre"] = 1, ["Nic"] = NulSiVide(l.Nic), ["CodeGreffe"] = l.Greffe,
            ["Etat"] = code == "DAN" ? "O" : null, ["Categorie"] = "EP", ["EstCommercial"] = true, ["EstSupprime"] = false, ["EstDejaConnu"] = false, ["EstActiviteIdentique"] = false,
            ["EstAdresseIdentique"] = false, ["AvecSalarie"] = false, ["SansSalarie"] = false, ["EstPremierEnFrance"] = false,
        }), ct);
    }

    /// <summary>Le commentaire du titre facture : la reference de la formalite de l'autre greffe et le SIREN, tels que sa notification les porte (345 sur 345 depuis le 01/09/2025). Vide : la demande n'est pas
    /// nee d'une notification recue (5 demandes).</summary>
    private static async Task<string> FormaliteNotifieeAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        return await NotificationsGreffes.FormaliteRecueAsync(geste, idDemande, ct) is { } n ? $" No de formalité : {n.Reference} concernant le dossier : {n.Siren}" : "";
    }

    /// <summary>
    /// Les articles (RIG_DEV, demandes validees depuis le 01/11/2025). MY : son titre et 47. MB2 notifiee : RCMPM et 47, le titre seul pour une rue renommee. MB2 du guichet unique : 44, ou 40 pour
    /// une ouverture, 55 en plus quand un fonds s'y attache (location-gerance, achat) ; le titre seul pour une rue ; 833 avec l'activite du principal ; 47 et 49 quand le principal arrive chez nous.
    /// </summary>
    private static IEnumerable<FacturationV2.ArticleDemande> ArticlesSecondaire(string processus, string[] codes, string origineFonds, bool notification, bool depot, string denomination, string? taxe)
    {
        yield return new(processus == LecteurModificationRcs.CodeNotification ? "21-MY" : "21-RCMPM", 1, denomination);
        if (processus == LecteurModificationRcs.CodeNotification) yield return new("21-47", 1);
        else if (!codes.All(c => c is "RUE" or "RUEN" or "RUEDI"))
        {
            if (notification) yield return new("21-47", 1);
            else
            {
                yield return new(codes.All(Ouvertures.Contains) ? "21-40" : "21-44", 1);
                if (FactureFonds(codes, origineFonds)) yield return new("21-55", 1);
                if (codes.Contains("AACT2")) yield return new("833", 1);
                if (codes.Contains("TEPPM")) { yield return new("21-47", 1); yield return new("21-49", 1); }
            }
        }
        // La vente d'un fonds paraît, elle, au BODACC (3 OETSA sur 5, l'ABDA et l'ACHA depuis 2025).
        if (taxe is not null) yield return new(taxe, 1) { SansPrix = true, TauxGarde = true };
        if (depot) yield return new("21-52", 1);
    }

    /// <summary>Les editions : la lettre, la facture et le Kbis (trois exemplaires, quatre sur notification) ; une notification ajoute l'avis au greffe qui l'a faite, en deux exemplaires, et celui a l'INPI
    /// (161 MB2 et 187 MY depuis le 01/09/2025).</summary>
    private static IEnumerable<(string Code, short Rang, short Nombre, string Sceau, string Bac, string Sans, string Libelle)> EditionsSecondaire(string processus, bool notification)
    {
        yield return ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité");
        if (notification) yield return (processus == LecteurModificationRcs.CodeNotification ? AvisNotification : AvisSecondaire, 1, 2, "sceau-et-signature", "NORMAL", SansLettre, "avis au greffe qui notifie");
        yield return ("FACT_3_IMP", 2, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture");
        yield return ("KBISXML_1_PDF", 3, (short)(notification ? 4 : 3), "sceau-et-signature", "SB", SansKbis, "extrait Kbis");
        yield return ("CDAS_1_IMP", 6, 1, "sceau-et-signature", "SB", SansCertificat, "certificat de dépôt des actes");
        if (notification) yield return ("AINPI_1_IMP", (short)(processus == LecteurModificationRcs.CodeSecondaire ? 6 : 7), 1, "sceau-et-signature", "NORMAL", SansLettre, "avis à l'INPI");
    }

    private const string AvisNotification = "MOFRCSED_1_IMP", AvisSecondaire = "MOFRCSED2_1_IMP";
}
