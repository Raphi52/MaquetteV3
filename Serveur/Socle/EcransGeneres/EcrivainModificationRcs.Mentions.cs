using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES MENTIONS D'UNE MODIFICATION ET LEUR TEXTE, ET LES EVENEMENTS QUI NE CHANGENT AUCUNE DONNEE DU DOSSIER (lot 4 du plan-9ec7f16d, 23/12/2026).
///
/// SOURCE : VB6\Bin Ult\ULT_CPETIOT\ULT_CMPMNTOBS.cls -- le texte par defaut du code mention (CODE_MENTION, ici rcs.TypeMention.TexteParDefaut) dont
/// chaque jeton est remplace : [TEXTE_DIRIGEANT] (TexteHistoDirigeant :1528, TexteDirigeantPP :1779, TexteDirigeantPM :1623), [DIRI_ADR_MOD]
/// (AdresseDirigeant :2089), [CAPITAL] et [CAPITAL_ANC] (:333-362), [ADR_SIEGE] et [ADR_SIEGE_ANC] (:227-265), [ADR_LIQUIDATION] (:197),
/// [JAL_DISSOLUTION] (TagJAL :1210), [DENO] et [DENO_ANC] (:536-543), [DATE_EFFET], [DATE_CESSATION], [DATE_DISSOLUTION].
/// UN EVENEMENT SANS CODE DE MENTION N'EN A PAS (MSTA, CPAR, DONA, DEVO, PART, RMAND) : copie de RIG_DEV, MB1 et MD1 validees depuis 2023, 0 mention
/// pour les 9 MSTA, les 2 RMAND et la DEVO, une pour chacun des 27 DSTE, 8 DOMID, 5 CAPI, 2 DENO et 2 TSSEP.
/// fix-ok: cause mesuree -- la mention d'une MB1 etait ecrite sans son texte (OBSRC_TEXTE_MENTION, rcs.Mention.Texte), et une MSTA en aurait eu une.
/// </summary>
internal sealed partial class EcrivainModificationRcs
{
    /// <summary>L'etape des evenements sans donnee : une ligne de grille chacun, sa date d'effet (vide : celle de la modification) et le texte de sa
    /// mention (vide : celui du code).</summary>
    internal const string EtapeAutres = "Autres évènements", ChampAutres = "Autres évènements", ColonneEvenement = "Évènement", ColonneDateEffet = "Date d'effet",
                          ColonneTexteMention = "Texte de la mention", ColonneDiffusee = "Diffusée sur l'extrait (oui ou non)", ColonneHistorique = "Diffusée dans l'historique (oui ou non)",
                          ChampObservations = EcrivainImmatriculation.ChampObservations;

    /// <summary>Les evenements que la modification inscrit sans rien changer au dossier : statuts, cessions et transmissions de parts, apports, pertes,
    /// substitution d'actes, réduction et augmentation du capital, société à mission et de l'économie sociale (leur seule case change). VENTE et RESLG accompagnent la fermeture qu'elles expliquent (9 et 5 fois depuis 2025, jamais seules). Tout autre code est refuse par son nom : l'inscrire seul laisserait le dossier faux.</summary>
    private static readonly string[] SansDonnee = ["MSTA", "CPAR", "DONA", "DEVO", "PART", "APPO", "RMAND", "PERT", "RECP", "SUBST", "SUBRP", "RCAP", "ACAP", "EURO", "SCISS", "VENTE", "RESLG", "AESS", "MISSI"];

    /// <summary>Un evenement a inscrire : son code, sa date d'effet, son texte saisi (null : celui du code) ; <paramref name="Precise"/> : la ligne
    /// ne fait que donner sa date et son texte a un evenement saisi dans son etape.</summary>
    private sealed record AutreEvenement(string Code, DateTime? Effet, string? Texte, bool Precise = false, bool? Diffusee = null, bool? Historique = null);

    private static async Task<List<AutreEvenement>> LireAutresAsync(GesteEnCours geste, DossierModifie dossier, DateTime jour, HashSet<string> saisis, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var autres = new List<AutreEvenement>();
        foreach (var l in ListeSaisie.Lire(Saisi(geste, EtapeAutres, ChampAutres), EtapeAutres, ChampAutres, erreurs))
        {
            void Rouge(string message) => erreurs.Add(IssueGeste.Champ(EtapeAutres, ChampAutres, $"Ligne {l.Rang} : {message}"));
            var code = l[ColonneEvenement].ToUpperInvariant();
            if (code.Length == 0) { Rouge(Manquent([ColonneEvenement])); continue; }
            var precise = saisis.Contains(code);
            // Des dirigeants qui changent à deux dates font deux évènements (73 modifications de dirigeants sur 2 590 depuis le 01/09/2025 ; 6805490) : une ligne chacun, la deuxième avec sa seule date.
            if (autres.Any(a => a.Code == code) && precise && code is "DSTE" or "ASCI" or "ASSO" or "CAC" or "DGIE" or "MGIE" && ListeSaisie.Date(l[ColonneDateEffet]) is { } seconde && seconde <= jour && l[ColonneTexteMention].Length == 0)
            {
                autres.Add(new AutreEvenement(code, seconde, null));
                continue;
            }
            if (autres.Any(a => a.Code == code) && precise) { Rouge($"« {code} » est déjà précisé sur une autre ligne : une deuxième ne donne qu'une autre date d'effet, à des dirigeants."); continue; }
            // Une rue renommée s'écrit à la main pour un commerçant : elle n'a pas de dirigeant à désigner (6930898).
            var libre = dossier.Physique && code == "RUEDI";
            if (!precise && !libre && Evenements.FirstOrDefault(e => e.Code == code) is { Champ: { } champ, Etape: { } etape }) { Rouge($"« {code} » se saisit dans « {etape} » (« {champ} »)."); continue; }
            if (!precise && !libre && Etape(code) is { } sienne) { Rouge($"« {code} » se saisit dans « {sienne} »."); continue; }
            if (!precise && !SansDonnee.Contains(code) && !Automatiques.Contains(code) && !libre)
            {
                Rouge($"« {code} » ne s'inscrit pas encore dans la V3 : il change le dossier. Ceux qui s'inscrivent ici : {string.Join(", ", SansDonnee.Concat(Automatiques))}.");
                continue;
            }
            if (!precise && await CompatibleAsync(geste, code, dossier.Types, ct) is { } refus) { Rouge(refus); continue; }
            DateTime? effet = null;
            if (l[ColonneDateEffet].Length > 0 && ((effet = ListeSaisie.Date(l[ColonneDateEffet])) is null || effet > jour && !dossier.Physique))
            {
                Rouge($"« {l[ColonneDateEffet]} » n'est pas une date (jj/mm/aaaa) antérieure ou égale à la date du jour.");
                continue;
            }
            if (code == "MDAP" && (await PatrimoinesAsync(geste, dossier.Id, ct)).Count == 0) { Rouge("le dossier n'a pas de patrimoine affecté : il n'y a pas de déclaration à modifier."); continue; }
            var texte = NulSiVide(l[ColonneTexteMention]);
            var defaut = await EcrivainImmatriculation.TexteMentionAsync(geste, CodeMention(code), ct);
            if (texte is not null && texte != Retiree && defaut is null) { Rouge($"« {code} » n'a pas de mention au registre : videz son texte."); continue; }
            if (!precise && texte is null && defaut?.Replace("[DATE_EFFET]", "", StringComparison.Ordinal).Replace("[DAP_DENO]", "", StringComparison.Ordinal).Contains('[') == true)
            {
                Rouge($"la mention de « {code} » n'a pas de texte tout fait : saisissez-le (« {defaut.ReplaceLineEndings(" ")} »).");
                continue;
            }
            bool? diffusee = l[ColonneDiffusee].ToLowerInvariant() switch { "" => null, "oui" => true, "non" => false, _ => null };
            if (diffusee is null && l[ColonneDiffusee].Length > 0) { Rouge($"« {l[ColonneDiffusee]} » : la mention est diffusée sur l'extrait, « oui » ou « non »."); continue; }
            // L'agent de RIG v2 retire souvent de l'historique le déménagement d'une personne dont l'adresse devient confidentielle (16 DOMID sur les 51 accompagnés d'une OCDOM depuis le 01/11/2025).
            bool? historique = l[ColonneHistorique].ToLowerInvariant() switch { "oui" => true, "non" => false, _ => null };
            if (historique is null && l[ColonneHistorique].Length > 0) { Rouge($"« {l[ColonneHistorique]} » : la mention est diffusée dans l'historique, « oui » ou « non »."); continue; }
            autres.Add(new AutreEvenement(code, effet, texte, precise, diffusee, historique));
        }
        return autres;
    }

    /// <summary>L'etape qui saisit un evenement portant une donnee (EcrivainModificationRcs.Societe.cs et .Beneficiaires.cs) ; null pour les autres.</summary>
    private static string? Etape(string code) => EvenementsEtablissement.ContainsKey(code) ? EtapeEtablissements : code switch
    {
        "FORM" or "GAEAR" or "NODOM" or "MACTM" or "SIGL" or "EXER" or "DURE" or "PEXE" => EtapeSociete, "TUPA" => $"{EtapeDissolution} › {ChampTupa}", "OCDOM" => $"{EtapeDomicile} › {ChampOccultes}", "COLPM" => $"{EtapeDirigeants} › {ChampConjoints}", "FUSI" or "APAF" => EtapeFusion,
        "MBE" or "MBEG" or "BEFH" or "BEF" => EtapeBeneficiaires, "OBS" => $"{EtapeAutres} › {ChampObservations}",
        "DOMI" or "RUEPP" or "NUSA" or "NOPA" or "COLL" or "CTEM" => EtapeCommercant, _ => null,
    };

    /// <summary>Le refus d'un evenement que RIG v2 n'admet pas pour ce type de dossier (R_CODEEVENEM_TYPE_RCS : ASCI, les associes, une societe civile
    /// seulement) ; null s'il convient, ou si la base ne le dit pas.</summary>
    private static async Task<string?> CompatibleAsync(GesteEnCours geste, string code, string typeRcs, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "rcs.TypeEvenementRegistre", "TypesRcs", ct)) return null;
        await using var r = await geste.LireAsync("SELECT ISNULL(TypesRcs, '') FROM rcs.TypeEvenementRegistre WHERE Code = @c", ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct) || r.GetString(0) is not { Length: > 0 } types) return null;
        return types.Split(';', StringSplitOptions.TrimEntries).Intersect(typeRcs.Split(';')).Any() ? null
            : $"l'évènement « {code} » ne concerne pas un dossier de type {typeRcs.Replace(";", " ou ", StringComparison.Ordinal)} ({types.Replace(";", ", ", StringComparison.Ordinal)}).";
    }

    // ------------------------------------------------------------------ LES PHRASES

    /// <summary>« Ecrit » de RIG v2 (:1614) : le texte et une espace, ou rien.</summary>
    private static string Mot(string? texte) => string.IsNullOrWhiteSpace(texte) ? "" : texte.Trim() + " ";

    /// <summary>« NOM Prenoms nom d'usage : NOM Prenom  devient gérant » (TexteDirigeantPP), son saut de ligne compris.</summary>
    private static string LigneDirigeant(string nom, string prenoms, string? nomUsage, string? prenomUsage, bool part, string fonction)
        => $"{Mot(nom)}{Mot(prenoms)}{(string.IsNullOrWhiteSpace(nomUsage) ? "" : $"nom d'usage : {Mot(nomUsage)}{Mot(prenomUsage)}")} {(part ? "n'est plus" : "devient")} {Mot(fonction)}\r\n";

    /// <summary>« Société par actions simplifiée MIAL devient liquidateur » (TexteDirigeantPM), et l'ajout de son representant.</summary>
    private static string LigneDirigeantPm(string forme, string denomination, bool part, string fonction, string representants)
        => $"{Mot(forme)}{Mot(denomination)}{(part ? "n'est plus" : "devient")} {Mot(fonction)}{SansRetour(representants)}\r\n";

    private static async Task<string> LigneDirigeantAsync(GesteEnCours geste, DirigeantInscrit d, bool part, string fonction, CancellationToken ct, string representants = "")
    {
        var developpe = await FonctionAsync(geste, fonction, ct) ?? fonction;
        return d.FormePm is { } forme ? LigneDirigeantPm(await DeveloppeAsync(geste, "ref.FormeJuridique", forme, ct), d.Patronyme, part, developpe, representants)
                                      : LigneDirigeant(d.Patronyme, d.Prenoms, d.NomUsage, d.PrenomUsage, part, developpe);
    }

    /// <summary>Le dirigeant qui demenage : « Monsieur NOM Prenom » (nom et prenom d'usage) ou la denomination, l'ancienne et la nouvelle adresse.</summary>
    private static async Task<string> LigneAdresseAsync(GesteEnCours geste, DirigeantInscrit d, int nouvelle, CancellationToken ct)
    {
        var qui = d.FormePm is not null ? d.Patronyme : $"{await DeveloppeAsync(geste, "ref.Civilite", d.Civilite ?? "", ct)} {d.NomUsage ?? d.Patronyme} {d.PrenomUsage ?? d.Prenoms}".Trim();
        var ancienne = d.IdAdresse is { } a ? $"\r\nAncienne Adresse : {await EcrivainImmatriculation.AdresseSurUneLigneAsync(geste, a, ct)}" : "";
        return $"\r\n{qui}{ancienne}\r\nNouvelle Adresse : {await EcrivainImmatriculation.AdresseSurUneLigneAsync(geste, nouvelle, ct)}";
    }

    /// <summary>Le libelle developpe d'un code (DeveloppeEdit), sinon le code.</summary>
    private static async Task<string> DeveloppeAsync(GesteEnCours geste, string table, string code, CancellationToken ct)
    {
        if (code.Length == 0 || !await DemandeClotureeV2.ColonneAsync(geste, table, "LibelleDeveloppe", ct)) return code;
        await using var r = await geste.LireAsync($"SELECT COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), NULLIF(RTRIM(Libelle), ''), Code) FROM {table} WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? r.GetString(0) : code;
    }

    /// <summary>« 179889.82 EUROS » (:333-347 : le montant tel que la base le donne).</summary>
    private static async Task<string> CapitalEcritAsync(GesteEnCours geste, decimal? montant, decimal? minimum, string? monnaie, CancellationToken ct)
        => (montant ?? minimum) is not { } m ? "" : $"{(montant is null ? "minimum statutaire : " : "")}{m.ToString("0.####", CultureInfo.InvariantCulture)} {await DeveloppeAsync(geste, "ref.Monnaie", monnaie ?? "", ct)}";

    /// <summary>« - Publicité dans un journal d'annonces légales : Affiches.fr du 31/01/2026 » (TagJAL).</summary>
    private static async Task<string> JournalEcritAsync(GesteEnCours geste, string code, DateTime? date, CancellationToken ct)
    {
        if (code.Length == 0) return "";
        var nom = code;
        if (await DemandeClotureeV2.ColonneAsync(geste, "edi.JournalAnnonces", "LibelleDeveloppe", ct))
        {
            await using var r = await geste.LireAsync("SELECT ISNULL(RTRIM(LibelleDeveloppe), '') FROM edi.JournalAnnonces WHERE Code = @c", ct, new SqlParameter("@c", code));
            if (await r.ReadAsync(ct) && r.GetString(0) is { Length: > 0 } developpe) nom = developpe;
        }
        return $" - Publicité dans un journal d'annonces légales : {nom}{(date is { } d ? $" du {d:dd/MM/yyyy}" : "")}";
    }

    /// <summary>Vrai si RIG v2 publie ce dirigeant (FonctionDirigeantPubliable, ULT_GERBODIMR.cls) : ni un membre d'organe collegial ou de groupement, ni
    /// l'associe d'une societe qui n'est pas en nom collectif ou en commandite.</summary>
    private static bool Publiable(string fonction, string? formeSociete)
        => fonction is not ("" or "COLPM" or "MBGI") && !(fonction == "ASSO" && !(formeSociete ?? "").StartsWith("CP", StringComparison.OrdinalIgnoreCase)
                                                                             && !(formeSociete ?? "").StartsWith("NC", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Ecrit la mention de chaque evenement qui a un code de mention, a la suite du dossier : diffusable au Kbis et a l'historique selon ce code, son texte
    /// saisi, ou celui du code dont <paramref name="jetons"/> remplit les jetons ([DATE_EFFET] : la date de l'evenement).
    /// </summary>
    private static async Task EcrireMentionsAsync(GesteEnCours geste, int idDossier, int idAction, string chrono, DateTime jour,
        IEnumerable<(string Code, DateTime Effet, string? Texte, bool? Diffusee)> evenements, IReadOnlyDictionary<string, string> jetons, CancellationToken ct,
        IReadOnlyDictionary<string, Dictionary<string, string>>? parEvenement = null, IReadOnlyDictionary<string, bool>? historiques = null)
    {
        short rang;
        await using (var r = await geste.LireAsync("SELECT ISNULL(MAX(Ordre), 0) FROM rcs.Mention WHERE IdDossier = @d", ct, new SqlParameter("@d", idDossier)))
            rang = await r.ReadAsync(ct) ? Convert.ToInt16(r.GetValue(0), CultureInfo.InvariantCulture) : (short)0;
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.Mention", ct);
        var avecTextes = await DemandeClotureeV2.ColonneAsync(geste, "rcs.TypeMention", "TexteParDefaut", ct);
        foreach (var (code, effet, saisi, diffusee) in evenements)
        {
            // « - » : l'agent a retiré la mention de cet évènement (26 des 340 MACTM depuis le 01/09/2025, quand l'activité de l'établissement la dit déjà ; 6809296).
            if (saisi == Retiree) continue;
            // Le principal venu d'un autre ressort (TEPMH) a la mention du transfert, comme à l'immatriculation (8 sur 8 depuis 2025).
            var mention = code == "TEPMH" ? "TEPPM" : code;
            var texte = saisi ?? await EcrivainImmatriculation.TexteMentionAsync(geste, mention, ct);
            if (texte is null && avecTextes) continue;
            texte = texte?.Replace("[DATE_EFFET]", effet.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal);
            foreach (var (jeton, valeur) in parEvenement?.GetValueOrDefault(code) ?? []) texte = texte?.Replace(jeton, valeur, StringComparison.Ordinal);
            foreach (var (jeton, valeur) in jetons) texte = texte?.Replace(jeton, valeur, StringComparison.Ordinal);
            var (kbis, historique) = await MentionDiffusableAsync(geste, mention, ct);
            await geste.InsererAsync("rcs.Mention", "Id", Present(colonnes, new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["IdAction"] = idAction, ["Texte"] = string.IsNullOrWhiteSpace(texte) ? null : texte, ["EstDiffusable"] = diffusee ?? kbis, ["Ordre"] = ++rang, ["DateMention"] = jour,
                ["TypeMention"] = mention, ["NumeroMention"] = chrono, ["EstDiffusableHistorique"] = historiques is not null && historiques.TryGetValue(code, out var choisi) ? choisi : historique, ["EstArticle60AEnvoyer"] = true,
            }), ct);
        }
    }
}
