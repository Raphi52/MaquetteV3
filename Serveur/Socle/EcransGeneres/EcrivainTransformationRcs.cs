using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA TRANSFORMATION D'UN DOSSIER EN UN AUTRE (MD1B1, MB1D1, MB1B2, MD1D2, MD2B2, MA1A2) : lot 11 du plan-30d57fd7, 30/12/2026. Un seul moteur, celui d'une modification (l'ecran, les evenements, les
/// textes) ; ce fichier dit le type de depart, celui d'arrivee, et ce que le passage de l'un a l'autre change.
///
/// SOURCE : ULT_7TYPEDOSS.cs, ULT_CTR_EXPERT.cls:447-457 et RIG_DEV, demandes validees depuis 2025 :
///   - UNE SOCIETE QUI CHANGE DE REGISTRE (civile en commerciale 48 fois, l'inverse 32) : sa nouvelle forme (FORM, 80 sur 80), un nouveau numero de gestion de la serie d'arrivee (RGB, RGD), l'ancien garde
///     dans DSSRC_NUM_ANTERIEUR et sur la demande ; articles RCMPM, 44, 52, 45 puis la taxe ;
///   - UN INSCRIT PRINCIPAL QUI DEVIENT SECONDAIRE (MB1B2 29, MD1D2 3, MA1A2 3), sur la notification du greffe qui recoit le siege : le dossier garde son numero ; le siege ferme, son successeur est
///     hors ressort (HRM, HRP pour un commercant), et ce qui reste ici devient l'etablissement principal du secondaire (ESM) ou un etablissement complementaire (EC) ;
///   - UNE SECONDAIRE QUI CHANGE DE REGISTRE (MD2B2, 1) : la forme et le type seuls, le numero reste.
/// La secondaire qui devient principale (MB2B1) se saisit dans « Immatriculation d'une société » (EcrivainImmatriculation.Transformation).
/// </summary>
internal sealed partial class EcrivainModificationRcs
{
    /// <summary>Le type de depart, celui d'arrivee.</summary>
    internal sealed record Transformation(string Depart, string Arrivee)
    {
        /// <summary>Le siege part dans le ressort d'un autre greffe.</summary>
        public bool DevientSecondaire => Depart[1] == '1' && Arrivee[1] == '2';

        /// <summary>La societe passe du registre civil au commercial, ou l'inverse.</summary>
        public bool ChangeRegistre => Depart[0] != Arrivee[0];

        /// <summary>La serie du nouveau numero de gestion ; null : le dossier garde le sien. Un secondaire qui change de registre en prend un aussi (6773807 : 2018D00912 devenu 2025B02077).</summary>
        public string? Serie => ChangeRegistre ? "RG" + Arrivee[0] : null;
    }

    internal static readonly Dictionary<string, Transformation> Transformations = new(StringComparer.Ordinal)
    {
        ["MD1B1"] = new("D1", "B1"), ["MB1D1"] = new("B1", "D1"), ["MB1B2"] = new("B1", "B2"), ["MD1D2"] = new("D1", "D2"), ["MD2B2"] = new("D2", "B2"), ["MA1A2"] = new("A1", "A2"),
    };

    /// <summary>Le transfert du siege (TSSM, TSSEP) ou du commerce (TSPP) vers le greffe qui l'immatricule.</summary>
    private static readonly string[] Departs = ["TSSM", "TSSEP", "TSPP"];

    private static bool PartAilleurs(DossierModifie dossier, string code) => dossier.Vers is { DevientSecondaire: true } && Departs.Contains(code);

    /// <summary>Ce qui manque a une transformation pour en etre une ; null si rien.</summary>
    private static (string Etape, string Champ, string Message)? RefusTransformation(DossierModifie dossier, Societe societe)
    {
        if (dossier.Vers is not { } vers) return null;
        if (vers.ChangeRegistre && societe.Forme.Length == 0)
            return (EtapeSociete, ChampForme, $"La société passe du type {vers.Depart} au type {vers.Arrivee} : saisissez sa nouvelle forme juridique.");
        if (vers.DevientSecondaire && !societe.Etablissements.Any(l => Departs.Contains(l.Codes[0])))
            return (EtapeEtablissements, ChampEtablissements, $"L'immatriculation devient secondaire : saisissez le transfert ({(dossier.Physique ? "TSPP" : "TSSM ou TSSEP")}), sa nouvelle adresse et le greffe qui la reçoit.");
        return null;
    }

    /// <summary>
    /// Le siege part, ce qui reste ici devient secondaire. TSSM : le siege ferme « T », le principal ferme « S » et revient sous l'immatriculation secondaire (ESM, « demeure établissement principal », 6788746 ;
    /// EC, « devient établissement secondaire », 6810044). TSSEP et TSPP : les deux partent, l'ancien lieu reste un secondaire (6796205, 6897813) ou ferme (6918079).
    /// </summary>
    private static async Task EcrireDepartAsync(GesteEnCours geste, DossierModifie dossier, int idAction, Societe s, LigneEtablissement l, IReadOnlyCollection<EtablissementActif> actifs, int adresse, bool inpi, CancellationToken ct)
    {
        var code = l.Codes[0];
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct);
        var (siege, principal) = (actifs.FirstOrDefault(e => EstSiege(e.Type)), actifs.FirstOrDefault(e => EstPrincipal(e.Type)));
        var quitte = dossier.Physique ? principal! : siege!;
        var devenir = l.DevenirDit ? l.Devenir : code == "TSSM" ? DevientPrincipal : "SEC";
        Task<string> Ligne(int? a) => a is { } x ? EcrivainImmatriculation.AdresseSurUneLigneAsync(geste, x, ct) : Task.FromResult("");
        foreach (var (avant, apres) in new[] { ("[ADR_SIEGE_ANC]", "[ADR_SIEGE]"), ("[ADR_ETAB_TRAN_ANC]", "[ADR_ETAB_TRAN]") })
        {
            s.Jeton(code, avant, await Ligne(quitte.IdAdresse));
            s.Jeton(code, apres, await Ligne(adresse));
        }
        await FermerEtablissementAsync(geste, dossier.Id, quitte.Id, quitte.Type, idAction, "T", devenir, ct, l);
        if (principal is not null && principal != quitte)
            await FermerEtablissementAsync(geste, dossier.Id, principal.Id, principal.Type, idAction, code == "TSSM" ? "S" : "T", code == "TSSM" ? null : devenir, ct, memeRang: true);
        await geste.InsererAsync("rcs.Etablissement", "Id", Present(colonnes, new Dictionary<string, object?>
        {
            ["IdDossier"] = dossier.Id, ["IdAdresse"] = adresse, ["IdActionOuverture"] = idAction, ["TypeAdresse"] = dossier.Physique ? "HRP" : "HRM", ["Ordre"] = 1, ["CodeGreffe"] = l.Greffe,
            ["Nic"] = NulSiVide(l.Nic), ["Categorie"] = code == "TSSEP" ? "SEP" : "S", ["EstCommercial"] = true, ["EstSupprime"] = false, ["EstDejaConnu"] = false, ["EstActiviteIdentique"] = false,
            ["EstAdresseIdentique"] = false, ["AvecSalarie"] = false, ["SansSalarie"] = false, ["EstPremierEnFrance"] = false,
        }), ct);
        if (devenir is not (DevientPrincipal or "SEC") || (principal ?? siege) is not { } reste) return;
        var demeure = devenir == DevientPrincipal;
        // Ce qui reste ne reprend de l'ancienne activite ni permanence, ni resume, ni nature, ni lieu d'exercice, recue du guichet ou non (12 sur 12) ; le principal demeure sans la reponse sur ses salaries (7 sur 8),
        // et il n'est pas commercial dans une societe civile (3 sur 3).
        var salaries = demeure || dossier.Physique ? new Dictionary<string, object?> { ["AvecSalarie"] = false, ["SansSalarie"] = false } : [];
        if (dossier.Physique) salaries["CodeAdresseBodacc"] = "SEC";
        await RecreerEtablissementAsync(geste, reste.Id, reste.IdActivite, true, dossier.NonCommerciale, [], Present(colonnes, new Dictionary<string, object?>(salaries)
        {
            ["EstCommercial"] = !dossier.NonCommerciale, ["TypeAdresse"] = demeure ? "ESM" : "EC", ["IdActionOuverture"] = idAction, ["Ordre"] = 1, ["Etat"] = "C", ["Categorie"] = demeure ? "EP" : "ES",
        }), ct);
    }

    /// <summary>L'ancien siege demeure l'etablissement principal, ici, d'une societe dont le siege est ailleurs.</summary>
    private const string DevientPrincipal = "P";

    /// <summary>Le dossier change de type ; de registre, il prend un nouveau numero de gestion et garde l'ancien. Rend le numero neuf, null s'il ne change pas.</summary>
    private static async Task<(string? Gestion, string? Refus)> TransformerAsync(GesteEnCours geste, DossierModifie dossier, int idAction, DateTime jour, CancellationToken ct)
    {
        if (dossier.Vers is not { } vers) return (null, null);
        string? gestion = null;
        if (vers.Serie is { } serie)
        {
            (gestion, var refus) = await NumeroAsync(geste, serie, jour.Year, ct);
            if (gestion is null) return (null, refus);
        }
        await geste.EcrireAsync("UPDATE rcs.Dossier SET TypeRcs = @t, NumeroAnterieur = CASE WHEN @g IS NULL THEN NumeroAnterieur ELSE NumeroGestion END, NumeroGestion = COALESCE(@g, NumeroGestion) WHERE Id = @d", ct,
            new SqlParameter("@t", vers.Arrivee), new SqlParameter("@g", System.Data.SqlDbType.VarChar, 16) { Value = (object?)gestion ?? DBNull.Value }, new SqlParameter("@d", dossier.Id));
        // L'etablissement principal, celui qui reste comme celui que la formalite ferme, devient commercial ou cesse de l'etre (MD1B1 : 132 sur 133 depuis 2024 ; MB1D1 : 46 sur 54).
        if (vers.ChangeRegistre)
            await geste.EcrireAsync("UPDATE rcs.Etablissement SET EstCommercial = @c WHERE IdDossier = @d AND (TypeAdresse = 'EPM' AND EstSupprime = 0 OR TypeAdresse = 'AEPM' AND IdActionFermeture = @a)", ct,
                new SqlParameter("@c", vers.Arrivee[0] != 'D'), new SqlParameter("@d", dossier.Id), new SqlParameter("@a", idAction));
        return (gestion, null);
    }

    /// <summary>Les articles d'une societe qui change de registre : le depot 52 avant la forme 45 et la taxe (80 demandes sur 80 depuis 2025).</summary>
    private static IEnumerable<FacturationV2.ArticleDemande> ArticlesTransformation(string? taxe, bool depot, string denomination)
    {
        yield return new("21-RCMPM", 1, denomination);
        yield return new("21-44", 1);
        if (depot) yield return new("21-52", 1);
        yield return new("21-45", 1);
        if (taxe is not null) yield return new(taxe, 1) { SansPrix = true, TauxGarde = true };
    }
}
