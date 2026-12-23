using System.Globalization;
using System.Net;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Recommandes;

/// <summary>
/// TRA-009 : SAISIR UNE LETTRE RECOMMANDEE ET L'EDITER SUR L'IMPRIME DE LA POSTE (lot 8 du plan-78e3a1ea, 20/12/2026). Mode d'emploi :
/// docs/reconstruction/transverse-recommandes.md. Les regles de PROC_JLR avaient ete reprises par l'ecran PROC_JLR de la V3 (lot 13 du plan
/// « RIG v3 100 % fonctionnel »), retire le 03/12/2026 avec son code (4beff5fb) : elles reviennent ici, dans le socle, sans l'ecran.
///
/// SOURCE (ancien RIG) : RIG\DLL\Processus\PROC_JLR (proc_jlr.md, Detail OPE, qui fait foi : un editeur de lettres recommandees, pas un livre
/// de repertoire). Deux etapes, la lettre AVEC accuse de reception (OPE_LRAR, parametre « JLRAR ») et la lettre SIMPLE (OPE_LR, « JLR ») ; jusqu'a
/// 20 destinataires (MetierCardinaliteMaximum = 20), chacun avec sa designation, son adresse (3 lignes) et son nombre d'exemplaires.
/// CONTROLES (DoVerifier, PROC_JLR.cs:50-63, OPE_LR.cs:68-79), avant toute ecriture, au mot pres :
///   - un destinataire sans designation NI adresse ne compte pas ; sans aucun recommande : « Vous devez saisir au moins un recommandé » ;
///   - designation vide : « Saisie désignation » ; adresse vide : « Saisie adresse » (les deux si les deux manquent a moitie) ;
///   - l'adresse tient en 3 lignes (OPE_LR.Designer.cs:85) ; le nombre vide ou inferieur a 1 repasse a 1 (OPE_LR.cs:26-30) ;
///   - la lettre simple quand la plage de LR n'est pas commandee (NMMTR_CHRONO_DEBUT = 1 du type LRN, PROC_JLR.cs:31-44 ; num.Compteur.Debut
///     dans la base V3) : « Impossible vous n'avez pas commandé de plage de LR » ;
///   - le parametre JLR / JLRAR absent : RIG v2 n'edite rien sans le dire (proc_jlr.md:293-297) ; la V3 refuse et le dit.
/// ECRIT, dans la transaction du geste : la demande du processus JLR validee (EditionsV2.DemandeProcessusValideeAsync), puis, par exemplaire,
/// le numero du recommande (NUM-017 : series LRARN ou LRN, annee 2000, cle de La Poste, et sa ligne LRAR_INFOS de type LRAR ou LR --
/// EditionsRcsV2.NumeroLrarAsync, comme _insertLrar de DemandeEdition.cs:1163-1199) et la demande d'edition du parametre
/// (CreateDemandeEditionByParametreGeneration, OPE_LR.cs:56-62 : designation, bloc adresse, libelle source « designation n-i », source DEMANDE)
/// avec son numero (DMNED_NUM_LRAR) ; enfin L'IMPRIME, produit en PDF par le moteur commun des documents (MoteurEditions.ProduireUneAsync,
/// lot 1) : la maquette Word du parametre (3801_JLRAR / 3801_JLR de RIG_DEV) et le flux EDIT_LRAR compose ici (<see cref="Flux"/>). Un imprime
/// qui ne se produit pas n'ecrit rien : ni demande, ni numero.
/// ECARTS NOMMES (a valider) : les references 2 a 5 de l'imprime sont vides (le flux EDIT_LRAR de RIG v2 les tire de l'affaire d'un evenement de
/// procedure, FluxLrar.cs ; une lettre de PROC_JLR n'en a pas) ; le code-barre est ecrit en caracteres Code 128 comme RIG v2, sans la police
/// du poste la page le montre en lettres.
/// </summary>
// fix-ok: ecrit en plusieurs pas, pas un correctif a l'aveugle (lot 8, 20/12/2026) -- le flux sans etape « Destinataire » inventee (la fusion prend
// le destinataire dans les valeurs simples), l'ecriture d'une lettre extraite pour le renvoi NPAI (CourriersRevenus) ; la contre-epreuve du
// 20/12 a reinjecte puis retire la serie LRARN pour la lettre simple (banc rouge TRA-009 CA05).
internal static class LettresRecommandees
{
    /// <summary>Le nom d'ecran du journal des gestes : le processus de RIG v2.</summary>
    internal const string Ecran = "PROC_JLR";

    /// <summary>Le code du processus de la demande (PROC_JLR.Designer.cs:52).</summary>
    internal const string CodeProcessus = "JLR";

    /// <summary>Les parametres d'edition (OPE_LRAR.cs:45, OPE_LR.cs:56).</summary>
    internal const string ParametreAvecAccuse = "JLRAR", ParametreSimple = "JLR";

    /// <summary>La section et les champs d'un destinataire, pour les refus champ par champ (« Destinataire 2 › Désignation »).</summary>
    internal const string ChampDesignation = "Désignation", ChampAdresse = "Adresse", ChampType = "Type de lettre";

    /// <summary>Les messages de RIG v2, au mot pres (en tete).</summary>
    internal const string AuMoinsUn = "Vous devez saisir au moins un recommandé", SaisieDesignation = "Saisie désignation",
                          SaisieAdresse = "Saisie adresse", SansPlage = "Impossible vous n'avez pas commandé de plage de LR";

    /// <summary>La section du destinataire n (1, 2...).</summary>
    internal static string Section(int rang) => $"Destinataire {rang.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>La plage de LR n'est pas commandee : le compteur LRN le plus recent commence a 1 (NMMTR_CHRONO_DEBUT = 1, PROC_JLR.cs:35-39 ;
    /// la requete de RIG v2 ne filtre ni greffe ni annee, son defaut est nomme par la fiche -- la V3 prend le compteur le plus recent).</summary>
    internal static async Task<bool> PlageNonCommandeeAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) Debut FROM num.Compteur WHERE Type = 'LRN' ORDER BY Annee DESC, Jour DESC", cn, tx);
        return await cmd.ExecuteScalarAsync(ct) is int debut && debut == 1;
    }

    private sealed record Destinataire(int Rang, string Designation, string[] Lignes, int Exemplaires);

    /// <summary>
    /// SAISIT les lettres de <paramref name="saisie"/> dans la transaction de <paramref name="geste"/> et produit leurs imprimes (en tete). Refus :
    /// rien d'ecrit.
    /// </summary>
    internal static async Task<IssueGeste> SaisirAsync(GesteEnCours geste, string codeGreffe, SaisieRecommande saisie, CancellationToken ct)
    {
        var type = saisie.Type?.Trim().ToUpperInvariant();
        var avecAccuse = type == RoutesRecommandes.AvecAccuse;
        if (!avecAccuse && type != RoutesRecommandes.Simple)
            return IssueGeste.Refuser(IssueGeste.Champ("Lettre", ChampType,
                $"« {ChampType} » : {RoutesRecommandes.AvecAccuse} (avec accusé de réception) ou {RoutesRecommandes.Simple} (lettre simple)."));
        var saisis = saisie.Destinataires ?? [];
        if (saisis.Length > RoutesRecommandes.DestinatairesAuPlus)
            return IssueGeste.Refuser($"Au plus {RoutesRecommandes.DestinatairesAuPlus} destinataires par saisie ({saisis.Length} saisis), comme RIG v2.");

        var erreurs = new List<ChampEnErreur>();
        var destinataires = new List<Destinataire>();
        for (var i = 0; i < saisis.Length; i++)
        {
            var designation = saisis[i].Designation?.Trim() ?? "";
            var lignes = (saisis[i].Adresse ?? "").Replace("\r", "", StringComparison.Ordinal).Split('\n')
                                                   .Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            // Un destinataire laisse vide ne compte pas (OPE_LR.cs:49-50 et :69).
            if (designation.Length == 0 && lignes.Length == 0) continue;
            var section = Section(i + 1);
            if (designation.Length == 0) erreurs.Add(IssueGeste.Champ(section, ChampDesignation, SaisieDesignation));
            if (lignes.Length == 0) erreurs.Add(IssueGeste.Champ(section, ChampAdresse, SaisieAdresse));
            else if (lignes.Length > 3)
                erreurs.Add(IssueGeste.Champ(section, ChampAdresse, $"L'adresse tient en 3 lignes au plus ({lignes.Length} saisies)."));
            destinataires.Add(new Destinataire(i + 1, designation, lignes, saisis[i].Exemplaires is { } n && n >= 1 ? n : 1));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (destinataires.Sum(d => d.Exemplaires) == 0) return IssueGeste.Refuser(AuMoinsUn);
        if (!avecAccuse && await PlageNonCommandeeAsync(geste.Base, geste.Transaction, ct)) return IssueGeste.Refuser(SansPlage);

        // Le parametre JLR / JLRAR absent est refuse par la premiere lettre (EcrireLettreAsync) : la transaction annule alors la demande.
        var (idDemande, numeroDemande, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, CodeProcessus, destinataires[0].Designation, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        var traces = new List<TraceGeste>();
        var editions = new List<EditionGeste>();
        var ids = new List<string>();
        var numeros = new List<string>();
        foreach (var d in destinataires)
            for (var i = 0; i < d.Exemplaires; i++)
            {
                var (lettre, refusLettre) = await EcrireLettreAsync(geste, codeGreffe, avecAccuse, idDemande, numeroDemande!, d.Designation, d.Lignes,
                    $"{d.Designation} {d.Rang.ToString(CultureInfo.InvariantCulture)}-{(i + 1).ToString(CultureInfo.InvariantCulture)}", ct);
                if (lettre is null) return IssueGeste.Refuser(refusLettre!);
                traces.AddRange(lettre.Traces);
                editions.Add(lettre.Edition);
                ids.Add(EditionsV2.Texte(lettre.IdEdition));
                numeros.Add(lettre.Numero);
            }
        var sorte = avecAccuse ? "Lettre recommandée avec AR" : "Lettre recommandée";
        var message = numeros.Count == 1
            ? $"{sorte} n° {BordereauLrar.Identifiant(numeros[0])} enregistrée, imprimé produit (demande {numeroDemande})."
            : $"{numeros.Count} {(avecAccuse ? "lettres recommandées avec AR" : "lettres recommandées")} enregistrées, imprimés produits (demande {numeroDemande}) : "
              + string.Join(", ", numeros.Select(BordereauLrar.Identifiant)) + ".";
        return new IssueGeste.Fait(message, [.. traces], [.. ids]) { Editions = [.. editions] };
    }

    /// <summary>Une lettre ecrite et son imprime produit : l'edition, son numero, ses traces (creation, production), l'edition a montrer.</summary>
    internal sealed record LettreEcrite(int IdEdition, string Numero, TraceGeste[] Traces, EditionGeste Edition);

    /// <summary>
    /// ECRIT UNE LETTRE RECOMMANDEE de la demande <paramref name="idDemande"/> pour <paramref name="designation"/> a l'adresse
    /// <paramref name="lignes"/>, dans la transaction de <paramref name="geste"/> : son numero (NUM-017) et sa ligne LRAR_INFOS, la demande
    /// d'edition du parametre JLRAR ou JLR (source DEMANDE, libelle source <paramref name="libelleSource"/>) avec son flux, puis son imprime
    /// produit par le moteur commun. La saisie (PROC_JLR) et le renvoi en LRAR d'un courrier revenu (CourriersRevenus) l'ecrivent ainsi. Refus :
    /// le motif ; l'appelant refuse alors le geste entier, et rien ne reste. <paramref name="references"/> : celles de l'agent (LettreDossier.cs) ; null : ses initiales.
    /// </summary>
    internal static async Task<(LettreEcrite? Lettre, string? Refus)> EcrireLettreAsync(GesteEnCours geste, string codeGreffe, bool avecAccuse, int idDemande,
        string numeroDemande, string designation, IReadOnlyList<string> lignes, string libelleSource, CancellationToken ct,
        IReadOnlyList<string>? references = null)
    {
        var code = avecAccuse ? ParametreAvecAccuse : ParametreSimple;
        if (await EditionsV2.ParametreAsync(geste, code, ct) is not { } parametre
            || await EditionsV2.RepriseParametreAsync(geste, code, ct) is not { } reprise)
            return (null, $"Le paramètre d'édition {code} n'existe pas dans ce greffe : RIG v2 ne génère alors aucune lettre.");
        if (await EditionsRcsV2.NumeroLrarAsync(geste, ct, avecAccuse) is not { } numero)
            return (null, $"La numérotation des lettres recommandées ({(avecAccuse ? "LRARN" : "LRN")}) n'a pas donné de numéro : aucune lettre n'est enregistrée.");
        // Le bloc adresse de RIG v2 : une ligne par ligne d'adresse, separees par « | » (le bordereau l'imprime tel quel).
        var bloc = string.Join("|", lignes.Select(l => l.Replace("|", " ", StringComparison.Ordinal)));
        var flux = Flux(numero, codeGreffe, numeroDemande, geste.Agent.NomAffiche, geste.Maintenant,
                        await DonneesEdition.ParametresEditionAsync(geste.Base, geste.Transaction, ct),
                        await DonneesEdition.GreffeAsync(geste.Base, geste.Transaction, codeGreffe, geste.Maintenant, designation, bloc, null, ct), references);
        var source = EditionsV2.Texte(idDemande);
        var autres = new Dictionary<string, object?>(reprise.Valeurs, StringComparer.OrdinalIgnoreCase)
        {
            ["DMNED_DESIGNATION_DESTINATAIRE"] = designation, ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = bloc, ["DMNED_LIBELLE_SOURCE"] = libelleSource,
            ["DMNED_CODE_ENTITE_SOURCE"] = "DEMANDE", ["DMNED_VALEUR_ID_SOURCE"] = source,
            // RIG_DEV : 3801_JLRAR en mode d'envoi 8, 3801_JLR en 0.
            ["DMNED_NUM_LRAR"] = numero, ["DMNED_MODE_ENVOI"] = avecAccuse ? 8 : 0,
            ["DMNED_NUM_DOCUMENT_FLUX"] = await EditionsV2.FluxAsync(geste, flux, ct),
        };
        var idEdition = await EditionsV2.DemandeEditionAsync(geste, idDemande, parametre, reprise.Libelle, "DEMANDE", source,
            autres.TryGetValue("DMNED_LOT", out var lot) ? lot as string : null, null, ct, autres);
        var production = await MoteurEditions.ProduireUneAsync(geste, codeGreffe, idEdition, ct);
        if (production.Edition is null || production.Trace is null)
            return (null, production.Motif ?? $"L'imprimé du recommandé {numero} n'est pas produit : aucune lettre n'est enregistrée.");
        var objet = $"le recommandé {numero} pour {designation}";
        var creation = new TraceGeste("demande", objet.Length > 120 ? objet[..120] : objet, EditionsV2.Texte(idEdition), "a cree", null,
            new { Demande = numeroDemande, Parametre = code, Numero = numero, Destinataire = designation, Adresse = bloc });
        return (new LettreEcrite(idEdition, numero, [creation, production.Trace],
                                 production.Edition with { Destinataire = $"{designation} — n° {BordereauLrar.Identifiant(numero)}" }), null);
    }

    /// <summary>
    /// Le flux EDIT_LRAR de l'imprime (celui que lisent les maquettes 3801_JLRAR et 3801_JLR de RIG_DEV, lues le 20/12/2026 : « LRAR-LRAR-num
    /// LRAR », « -code barre », « -reference 1 » a « 4 », et DesignationDestinataire / AdresseDestinataire / AdresseMin) : l'etape « LRAR » de
    /// FluxLrar.cs avec le numero et son code-barre, puis l'etape commune « Info general sur la demande ». Les valeurs passent par le decodage de
    /// la fusion (HttpUtility.UrlDecode, FusionMaquette) : le code-barre, qui porte n'importe quel caractere, y est encode.
    /// </summary>
    internal static string Flux(string numero, string codeGreffe, string numeroDemande, string nomAgent, DateTime maintenant,
                                IReadOnlyDictionary<string, string?> parametres, IReadOnlyDictionary<string, string> greffe, IReadOnlyList<string>? references = null)
    {
        string Reference(int rang, string defaut) => references is null ? defaut : references.ElementAtOrDefault(rang - 1) ?? "";
        var morceaux = nomAgent.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var initiales = morceaux.Length >= 2 ? $"{char.ToUpperInvariant(morceaux[0][0])}{char.ToUpperInvariant(morceaux[^1][0])}" : "";
        // Le code-barre de FluxLrar est echappe pour la fusion HTML (MoteurModelesHtml) ; la maquette Word attend les caracteres eux-memes.
        var codeBarre = WebUtility.HtmlDecode(FluxLrar.CodeBarre(numero));
        var document = DonneesEdition.Document("EDIT_LRAR");
        document.Add(DonneesEdition.Etape("LRAR", DonneesEdition.Operation("LRAR",
            ("code évènement", ""), ("num LRAR", numero), ("Mise à jour du code à barre", ""), ("code barre", WebUtility.UrlEncode(codeBarre)),
            ("reference 1", Reference(1, initiales)), ("reference 2", Reference(2, "")), ("reference 3", Reference(3, "")), ("reference 4", ""), ("reference 5", ""))));
        // Le destinataire n'est pas dans le flux : la fusion le prend dans les valeurs simples (DesignationDestinataire, AdresseDestinataire),
        // que le moteur tire de l'edition (DMNED_DESIGNATION_DESTINATAIRE, DMNED_BLOC_ADRESSE_DESTINATAIRE ; DonneesEdition.GreffeAsync).
        document.Add(ExtracteursEdition.InfoGeneral(parametres, greffe, codeGreffe, numeroDemande, nomAgent, maintenant));
        return DonneesEdition.Texte(document);
    }

    /// <summary>
    /// Les lettres recommandees du jour <paramref name="jour"/> : les editions qui portent un numero de recommande (LRAR_INFOS LRAR ou LR) creees
    /// ce jour-la, toutes origines (PROC_JLR, evenements de procedure, depots...), avec la demande qui les a creees, leur phase, leur imprime et
    /// leur retour (PARAM_LRAR_INFOS). Les plus recentes en tete ; <paramref name="plafond"/> lignes au plus.
    /// </summary>
    internal static async Task<RecommandesDuGreffe> DuJourAsync(SqlConnection cn, DateTime jour, int plafond, CancellationToken ct)
    {
        var lettres = new List<LettreRecommandee>();
        var parametres = await DemandeLueAsync(cn, ct);
        await using (var cmd = new SqlCommand($"""
            SELECT TOP (@plafond) de.DMNED_ID_DMNED, de.DMNED_NUM_LRAR, l.LRARI_TYPE, ISNULL(de.DMNED_DESIGNATION_DESTINATAIRE, ''),
                   ISNULL(CONVERT(varchar(800), de.DMNED_BLOC_ADRESSE_DESTINATAIRE), ''), {parametres.Numero}, {parametres.Processus},
                   de.DMNED_DATE_CREATION, ISNULL(de.DMNED_PHASE_TRAITEMENT, ''),
                   CONVERT(bit, CASE WHEN de.DMNED_NUM_DOCUMENT_EDITION IS NULL THEN 0 ELSE 1 END), l.LRARI_TYPE_DATE, l.LRARI_DATE_RECEPTION,
                   (SELECT TOP (1) p.PRMLI_LIBELLE FROM v2.PARAM_LRAR_INFOS AS p WHERE p.PRMLI_CODE = l.LRARI_TYPE_DATE)
            FROM v2.DEMANDE_EDITION AS de
            INNER JOIN v2.LRAR_INFOS AS l ON l.LRARI_NUM_LRAR = de.DMNED_NUM_LRAR
            WHERE l.LRARI_TYPE IN ('LRAR', 'LR') AND de.DMNED_DATE_CREATION >= @du AND de.DMNED_DATE_CREATION < @au
            ORDER BY de.DMNED_DATE_CREATION DESC, de.DMNED_ID_DMNED DESC
            """, cn))
        {
            cmd.Parameters.AddWithValue("@plafond", plafond);
            cmd.Parameters.AddWithValue("@du", jour.Date);
            cmd.Parameters.AddWithValue("@au", jour.Date.AddDays(1));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            string S(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
            while (await r.ReadAsync(ct))
            {
                var retour = S(10);
                lettres.Add(new LettreRecommandee(r.GetInt32(0), S(1), S(2), S(3), S(4).Replace("|", ", ", StringComparison.Ordinal), S(5), S(6),
                    r.IsDBNull(7) ? null : r.GetDateTime(7), EditionsV2.Phase(S(8).ToUpperInvariant()), r.GetBoolean(9),
                    retour.Length == 0 ? null : S(12).Length > 0 ? S(12) : retour, r.IsDBNull(11) ? null : r.GetDateTime(11)));
            }
        }
        return new RecommandesDuGreffe(jour.Date, [.. lettres], !await PlageNonCommandeeAsync(cn, null, ct));
    }

    /// <summary>Le numero et le processus de la demande d'une edition (une base de banc peut ne pas avoir v2.DEMANDE ni ses colonnes).</summary>
    private static async Task<(string Numero, string Processus)> DemandeLueAsync(SqlConnection cn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'v2.DEMANDE') AND name IN ('DMND_NUM_DEMANDE', 'DMND_CODE_PROSS')", cn);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 2
            ? ("ISNULL((SELECT d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d WHERE d.DMND_ID_DMND = de.DMNED_ID_DMND), '')",
               "ISNULL((SELECT d.DMND_CODE_PROSS FROM v2.DEMANDE AS d WHERE d.DMND_ID_DMND = de.DMNED_ID_DMND), '')")
            : ("''", "''");
    }
}
