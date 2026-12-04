using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurFacturationExpresso;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Facturation Expresso » (PROC_PARAMEXPRESSO) : ENREGISTRER la valeur d'un parametre de facturation, depuis sa fiche. Mode d'emploi :
/// EcrivainEcran.cs ; les lignes et la fiche : LecteurFacturationExpresso.cs. Plan « RIG v3 100 % fonctionnel », lot 15, 27/11/2026.
///
/// SOURCE (ancien RIG) : PROC_PARAMEXPRESSO.DoValider (PROC_PARAMEXPRESSO.cs:39-54) -> MetierParametrage.SaveAll
/// (Metier\MetierParametrage.cs:39-58) : pour chaque cle PARAMETRAGE changee, Parametrage.UpdateValeurParametrage(cle, valeur) (:42-47),
/// soit la VALEUR d'un reglage existant de soc.Reglage en V3. Chaque operation pose sa valeur par son controle (SetValue, cite dans
/// <see cref="Ecrite"/>) : un montant ecrit decimal.ToString() en culture francaise (« 1,30 », la forme des valeurs de RIG_DEV), une
/// case « 1 » / « 0 », le pied de page « GREFFE_PARAMETRE » ou « CODE_GREFFE » (ses deux boutons radio, OPE_PIED_PAGE.Designer.cs:108-111),
/// un mode de paiement le code d'un mode (ComboBoxModePaiement), un texte tel quel. La V3 tient ces controles a l'enregistrement : une
/// valeur que le controle de la V2 ne laisserait pas saisir est refusee, rien n'est ecrit.
/// ECRITURE : par GesteEnCours.ModifierReglageAsync, l'ecriture partagee des reglages (EcritureReglage.cs, lot 14 ; decision du chef du
/// 27/11/2026 : un geste ne change que la valeur d'un reglage existant, par cette seule porte) -- ni creation ni suppression, 1 000
/// caracteres au plus (refus au message de la V2, PARAMETRAGE.cs:242), auteur et date poses, ligne du journal rendue au socle. Le droit :
/// l'agent admis, comme tout geste ; la V2 ne controle aucun droit dans PROC_PARAMEXPRESSO (refus du chef du 27/11/2026, lot 14).
/// LES COLONNES GREFFE_PARAMETRE (GRPAR_*, :49-51 ; soc.ParametreGreffe en V3) s'enregistrent dans « Paramètres du greffe » (PROC_PARAM,
/// EcrivainParametresGreffe.cs, la porte du socle ModifierParametreGreffeAsync ; lot 15 du plan-0b5d53ce, 04/12/2026) : ici, un refus qui
/// y renvoie. CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce) : une valeur refusee met « Paramètre › Valeur » en rouge.
/// LA DEMANDE de la V2 (lot 15 du plan-0b5d53ce, 04/12/2026) : DoValider passe « PARAMEXPRESSO » (PROC_PARAMEXPRESSO.cs:43-44) ; une valeur
/// PARAMETRAGE changee ecrit la demande close « Modification du paramétrage en base » (MetierParametrage.cs:52-55 ; les 5 demandes
/// PARAMEXPRESSO de RIG_DEV, etat V, lues le 04/12/2026) -- DemandeClotureeV2.EcrireAsync.
/// LA BANQUE D'UN MODE (Id « MODE:<code> », « Banque du mode › Banque » = le code d'une banque du greffe, ou vide / « Aucune » : la banque
/// nulle, MetierBanques.cs:40-41) : MetierBanques.SetValue / SaveAll (:59-106) -- le lien MODE_PAIEMENT_BANQUE cree, modifie ou supprime
/// (l'ecriture d'EcrivainModesPaiement.LierBanqueAsync, la meme table), et sa demande close du meme processus : « Ajout d'une liaison à la
/// banque pour mode de paiement <code> » (aucune banque avant, :101-106), « Modification de liaison à la banque pour mode de paiement
/// <code> » (une banque avant et apres, :93-100), « Suppression de liaison à la banque pour mode de paiement <code> » (plus de banque,
/// :88-92). Une banque inconnue est refusee en rouge sur le champ.
/// NON REPRIS (nommes) : la creation d'EXPRESSO_TYPE_PIED_PAGE absent a l'ouverture (OPE_PIED_PAGE.cs:22-29 : ni creation de reglage) ; la
/// demande « Modification du paramétrage en base » que la V2 cree puis marque supprimee (etat X, :56-59) quand AUCUNE valeur PARAMETRAGE ne
/// change (le seul changement d'une banque) : une demande supprimee n'est la trace d'aucun geste, et RIG_DEV n'en porte aucune (04/12/2026).
/// </summary>
internal sealed class EcrivainFacturationExpresso : IEcrivainEcran
{
    public string Procedure => "PROC_PARAMEXPRESSO";
    public string Ecran => "Facturation Expresso";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Le code du processus des demandes : celui que DoValider passe (PROC_PARAMEXPRESSO.cs:43-44 ; DMND_CODE_PROSS de RIG_DEV).</summary>
    internal const string CodeProcessus = "PARAMEXPRESSO";

    internal const string DemandeParametrage = "Modification du paramétrage en base";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (id.StartsWith(PrefixeMode, StringComparison.Ordinal)) return await BanqueDuModeAsync(geste, id[PrefixeMode.Length..], ct);
        if (!Parametres.Any(p => p.Cle == id)) return IssueGeste.Refuser($"Paramètre inconnu de Facturation Expresso : « {id} ».");
        if (!Ecrite.TryGetValue(id, out var controle))
            return Rouge(id.StartsWith("GRPAR_", StringComparison.Ordinal)
                ? $"{id} est une colonne de GREFFE_PARAMETRE (paramètre du greffe) : elle s'enregistre dans « Paramètres du greffe ». Rien n'est enregistré ici."
                : $"{id} n'est que lu par Facturation Expresso dans RIG v2 : rien n'est enregistré.");
        var cle = $"{SectionParametre} › {ChampValeur}";
        if (!geste.Demande.Valeurs.TryGetValue(cle, out var saisie)) return IssueGeste.Refuser($"Aucun champ n'est modifié : {id} garde sa valeur.");

        var valeur = await NormaliserAsync(geste, controle.Saisie, saisie.Trim(), ct);
        if (valeur.Refus is { } refus) return Rouge(refus.Replace("{cle}", id, StringComparison.Ordinal));

        return await geste.ModifierReglageAsync(id, valeur.Ecrite!, ct) switch
        {
            ReglageEcrit.TropLong t => Rouge(t.Motif),
            ReglageEcrit.Absent => IssueGeste.Refuser($"Le réglage {id} n'existe pas dans la base du greffe : la V3 ne crée pas de réglage. Rien n'est enregistré."),
            ReglageEcrit.Modifie m when m.Avant.Valeur == m.Apres.Valeur => IssueGeste.Refuser($"Rien à enregistrer : {id} vaut déjà « {m.Apres.Valeur} »."),
            ReglageEcrit.Modifie m => await DemandeAsync(geste, DemandeParametrage, ct) is { } refusDemande ? IssueGeste.Refuser(refusDemande)
                : IssueGeste.Ecrit($"Paramètre {id} enregistré : {EnMots(m.Apres.Valeur)} (avant : {EnMots(m.Avant.Valeur)}).", [id], m.Trace),
            _ => IssueGeste.Refuser($"Le réglage {id} n'a pas pu être enregistré."),
        };
    }

    /// <summary>La demande close <paramref name="nom"/> du processus PARAMEXPRESSO ; le refus de la numerotation, ou null.</summary>
    private static async Task<string?> DemandeAsync(GesteEnCours geste, string nom, CancellationToken ct)
        => (await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus, nom, null, ct)).Refus;

    /// <summary>MetierBanques.SetValue / SaveAll (:59-106) : la banque d'un mode ACTIF (la grille n'a qu'eux, :47), son lien et sa demande.</summary>
    private static async Task<IssueGeste> BanqueDuModeAsync(GesteEnCours geste, string mode, CancellationToken ct)
    {
        int? avant;
        await using (var r = await geste.LireAsync("""
            SELECT mb.MODBQ_ID_BANQU FROM v2.MODE_PAIEMENT AS m
            LEFT JOIN v2.MODE_PAIEMENT_BANQUE AS mb WITH (UPDLOCK) ON mb.MODBQ_MODE_PAIEMENT = m.R_MODEPAIEME_VALEUR
            WHERE m.R_MODEPAIEME_VALEUR = @m AND m.R_MODEPAIEME_UTILISABLE_SAISIE = 1
            """, ct, new SqlParameter("@m", mode)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser($"Mode de paiement actif introuvable dans la base du greffe ({mode}).");
            avant = r.IsDBNull(0) ? null : r.GetInt32(0);
        }
        var cle = $"{SectionBanque} › {ChampBanque}";
        if (!geste.Demande.Valeurs.TryGetValue(cle, out var saisie)) return IssueGeste.Refuser($"Aucun champ n'est modifié : le mode {mode} garde sa banque.");
        var code = saisie.Trim();
        int? apres = null;
        if (code.Length > 0 && code != EcrivainModesPaiement.Aucune)
        {
            await using var r = await geste.LireAsync("SELECT BANQU_ID_BANQU FROM v2.BANQUE WHERE BANQU_CODE = @c", ct, new SqlParameter("@c", code));
            if (!await r.ReadAsync(ct))
            {
                var motif = $"« {ChampBanque} » : la banque {code} n'existe pas dans la base du greffe (le code d'une banque, ou « {EcrivainModesPaiement.Aucune} »).";
                return IssueGeste.Refuser(motif, [IssueGeste.Champ(SectionBanque, ChampBanque, motif)]);
            }
            apres = r.GetInt32(0);
        }
        if (apres == avant) return IssueGeste.Refuser($"Rien à enregistrer : le mode {mode} est déjà associé à {(apres is null ? "aucune banque" : $"la banque {code}")}.");
        var nom = (avant, apres) switch
        {
            (null, _) => $"Ajout d'une liaison à la banque pour mode de paiement {mode}",
            (_, null) => $"Suppression de liaison à la banque pour mode de paiement {mode}",
            _ => $"Modification de liaison à la banque pour mode de paiement {mode}",
        };
        await EcrivainModesPaiement.LierBanqueAsync(geste, mode, apres, ct);
        if (await DemandeAsync(geste, nom, ct) is { } refus) return IssueGeste.Refuser(refus);
        var texte = apres is null ? "aucune banque" : $"la banque {code}";
        return IssueGeste.Ecrit($"Mode {mode} associé à {texte}.", [PrefixeMode + mode],
            new TraceGeste("reglage", $"la banque du mode de paiement {mode}", mode, "a modifie", new { Banque = avant }, new { Banque = apres }));
    }

    /// <summary>Un refus de la valeur saisie, EN ROUGE sur le champ « Paramètre › Valeur » de la fiche.</summary>
    private static IssueGeste Rouge(string motif) => IssueGeste.Refuser(motif, [IssueGeste.Champ(SectionParametre, ChampValeur, motif)]);

    /// <summary>Une valeur dans un message : entre guillemets, ou « vide ».</summary>
    private static string EnMots(string? valeur) => string.IsNullOrEmpty(valeur) ? "vide" : $"« {valeur} »";

    /// <summary>La valeur que le controle de la V2 aurait ecrite, ou le refus (« {cle} » : la cle du parametre).</summary>
    private static async Task<(string? Ecrite, string? Refus)> NormaliserAsync(GesteEnCours geste, Saisie saisie, string texte, CancellationToken ct)
    {
        switch (saisie)
        {
            case Saisie.Montant:
                // Un montant saisi « 1,30 », « 1.30 » ou « 1 » ; ecrit comme la V2 (decimal du controle, culture francaise, deux decimales).
                if (!decimal.TryParse(texte.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var montant))
                    return (null, $"{{cle}} est un montant (contrôle montant de RIG v2) : « {texte} » n'en est pas un. Rien n'est enregistré.");
                return (montant.ToString("0.00", Francais), null);
            case Saisie.Case:
                return texte.ToLowerInvariant() switch
                {
                    "oui" or "1" or "true" => ("1", null),
                    "" or "non" or "0" or "false" => ("0", null),
                    _ => (null, $"{{cle}} est une case (« 1 » ou « 0 » dans RIG v2) : « {texte} » n'en est pas une. Rien n'est enregistré."),
                };
            case Saisie.PiedDePage:
                return texte is "GREFFE_PARAMETRE" or "CODE_GREFFE"
                    ? (texte, null)
                    : (null, $"{{cle}} vaut « GREFFE_PARAMETRE » (adresse saisie) ou « CODE_GREFFE » (adresse du code greffe) : « {texte} » n'est pas un choix de RIG v2. Rien n'est enregistré.");
            case Saisie.Mode:
                if (texte.Length == 0) return ("", null);
                await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.MODE_PAIEMENT WHERE R_MODEPAIEME_VALEUR = @m", ct, new SqlParameter("@m", texte)))
                {
                    await r.ReadAsync(ct);
                    if (r.GetInt32(0) == 0) return (null, $"{{cle}} est un mode de paiement du greffe : « {texte} » n'en est pas un. Rien n'est enregistré.");
                }
                return (texte, null);
            default:
                return (texte, null);
        }
    }
}
