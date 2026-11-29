using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Gestion des banques » (PROC_GESTBANQ, écran fait main web/src/ecrans/EcranBanques.tsx) : le geste « Valider » du détail d'une
/// banque, qui la CRÉE (bouton « Ajouter ») ou la MODIFIE. Joué par la route POST RoutesBanques.Enregistrer (ModuleBanques.cs) dans
/// la transaction et le journal des gestes du socle (EcrivainsEcrans.JouerAsync, sa version pour un écran fait main) : mêmes gardes
/// d'écriture (v2.* seulement). Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12, 28/11/2026 ; la lecture :
/// LectureBanques.cs.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_GESTBANQ) :
///   - OPE_BANQDETAIL.Valider (:165-172) : Processus.Verifier, dont OPE_BANQIDENTITE.DoVerifier (:49-76) SAUVE la banque
///     (Banque.Sauve) : création si elle n'a pas d'id, le code déjà porté par une autre banque refusé (« Le code saisi est déjà
///     utilisé par une autre banque \n Veuillez en saisir un nouveau », :57 et :67), puis la demande close « Création banque :
///     &lt;code&gt; » ou « Modification banque : &lt;code&gt; » au code du processus (:61-64, :71-74 ; DemandeClotureeV2) ;
///   - les champs obligatoires (MetierObligatoire) : le code et la désignation (OPE_BANQIDENTITE.Designer.cs:70, :79), le compte
///     sauf si le greffe n'utilise pas la comptabilité intégrée (OPE_PARAMCOMPTABLE.cs:41-48 : GRPAR_COMPTA_TRESO_USED à 0 ; NULL
///     vaut le DEFAULT 1 de RIG_DEV, GREFFE_PARAMETRE.sql:38) ;
///   - l'adresse (OPE_BANQADRESSE.cs:40-48) : ligne, suite, code postal, ville ;
///   - les lettres chèques (OPE_BANQCHEQUE.cs:37-66) : une des trois émissions cochée rend le modèle obligatoire et le compteur
///     part de 1 s'il est vide ; aucune cochée, ni modèle ni compteur ne se saisissent (ils restent ce qu'ils sont).
/// Le journal (BANQU_JOURNAL) n'est relié à aucun champ du détail de RIG v2 : il n'est pas écrit.
/// NON REPRIS (nommés, compte rendu du lot 12) : la proposition de la ville par le code postal (procédure RigChargerCodePostal,
/// OPE_BANQADRESSE.cs:60-91, une question posée à l'agent) ; la liste des comptes proposés (ULT_COMBO_COMPTA_COMPTE, racines 4 à 7) :
/// le compte saisi est écrit tel quel (8 caractères au plus, la colonne). La suppression (OPE_BANQDETAIL.Supprimer) est un autre geste.
/// TRACE : famille « reglage » (référentiel du greffe, comme EcrivainCabinets.cs), « a cree » ou « a modifie ».
/// </summary>
public static class EcritureBanques
{
    // fix-ok: fichier neuf du lot 12 ; ses editions suivantes : GRPAR_COMPTA_TRESO_USED se lit dans soc.ParametreGreffe, pas dans
    // v2.GREFFE_PARAMETRE absente de la base V3 (SOC-003_reglages.sql:32 ; LecteurRelevesClients.cs:18-19).
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Gestion des banques";

    /// <summary>Le code du processus de RIG v2 (Processus.MetierCodeProcessus de PROC_GESTBANQ), celui de la demande écrite.</summary>
    public const string CodeProcessus = "GESTBANQ";

    /// <summary>Le message de RIG v2 sur un code déjà porté (OPE_BANQIDENTITE.cs:57, :67).</summary>
    public const string CodeDejaUtilise = "Le code saisi est déjà utilisé par une autre banque \n Veuillez en saisir un nouveau";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Enregistrer];

    // Les colonnes écrites par champ (Banque de RIG v2, BANQUE.sql), et leur longueur.
    private static readonly (string Champ, string Colonne, int Longueur)[] Textes =
    [
        (RoutesBanques.ChampCode, "BANQU_CODE", 10), (RoutesBanques.ChampNom, "BANQU_NOM", 100),
        (RoutesBanques.ChampLigneAdresse, "BANQU_LIGNE_ADRESSE", 255), (RoutesBanques.ChampSuiteAdresse, "BANQU_SUITE_ADRESSE", 255),
        (RoutesBanques.ChampCodePostal, "BANQU_CODE_POSTAL", 32), (RoutesBanques.ChampLocalite, "BANQU_LOCALITE_POSTALE", 255),
        (RoutesBanques.ChampCompte, "BANQU_COMPTE", 8), (RoutesBanques.ChampModeleLettreCheque, "BANQU_LC_MODELE", 60),
    ];

    private static readonly (string Champ, string Colonne)[] Cases =
    [
        (RoutesBanques.ChampPourTropPercu, "BANQU_POUR_LC"), (RoutesBanques.ChampPourNotification, "BANQU_POUR_LC_NOTIF"),
        (RoutesBanques.ChampPourFournisseur, "BANQU_POUR_LC_FOUR"),
    ];

    /// <summary>Crée (Ids vide) ou modifie (Ids = [id]) la banque des Valeurs du geste.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        int? id = null;
        if (geste.Demande.Ids is [var texteId])
        {
            if (!int.TryParse(texteId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lu))
                return IssueGeste.Refuser($"Banque illisible : « {texteId} ».");
            id = lu;
        }
        else if (geste.Demande.Ids.Length > 1) return IssueGeste.Refuser("Une seule banque se valide à la fois.");

        // La banque telle qu'elle est (modification), ou vide (création : Banque.CreateBanque).
        var avant = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (id is { } idBanque)
        {
            await using var r = await geste.LireAsync($"""
                SELECT {string.Join(", ", Textes.Select(t => t.Colonne).Concat(Cases.Select(c => c.Colonne)))}, BANQU_LC_COMPTEUR
                FROM v2.BANQUE WITH (UPDLOCK) WHERE BANQU_ID_BANQU = @id
                """, ct, new SqlParameter("@id", idBanque));
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser($"La banque n° {idBanque} n'existe pas dans la base de ce greffe.");
            for (var i = 0; i < r.FieldCount; i++) avant[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        }

        // Les valeurs après la saisie : un champ que l'écran n'envoie pas garde sa valeur.
        var apres = new Dictionary<string, object?>(avant, StringComparer.Ordinal);
        foreach (var (champ, colonne, longueur) in Textes)
            if (DemandeClotureeV2.Saisi(geste, champ) is { } v)
            {
                if (v.Length > longueur) return IssueGeste.Refuser($"« {champ} » : {longueur} caractères au plus.");
                apres[colonne] = v.Length == 0 ? null : v;
            }
        foreach (var (champ, colonne) in Cases)
            if (DemandeClotureeV2.Saisi(geste, champ) is { } v)
                apres[colonne] = v is "1" or "true" or "True" or "oui";
        if (DemandeClotureeV2.Saisi(geste, RoutesBanques.ChampCompteurLettreCheque) is { } compteur)
        {
            if (compteur.Length > 0 && !long.TryParse(compteur, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                return IssueGeste.Refuser($"« {RoutesBanques.ChampCompteurLettreCheque} » n'est pas un nombre : {compteur}.");
            apres["BANQU_LC_COMPTEUR"] = compteur.Length == 0 ? null : long.Parse(compteur, CultureInfo.InvariantCulture);
        }
        string Texte(string colonne) => apres.GetValueOrDefault(colonne) as string ?? "";

        // Les champs obligatoires (MetierObligatoire), puis le compte selon le paramètre du greffe.
        if (Texte("BANQU_CODE").Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(RoutesBanques.ChampCode));
        if (Texte("BANQU_NOM").Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(RoutesBanques.ChampNom));
        if (Texte("BANQU_COMPTE").Length == 0 && await DemandeClotureeV2.TresorerieAsync(geste, ct))
            return IssueGeste.Refuser(CreationV2.Obligatoire(RoutesBanques.ChampCompte));
        // OPE_BANQCHEQUE.CheckBoxControl (:52-66) : une émission cochée, le modèle est obligatoire et le compteur part de 1.
        if (Cases.Any(c => apres.GetValueOrDefault(c.Colonne) is true))
        {
            if (Texte("BANQU_LC_MODELE").Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(RoutesBanques.ChampModeleLettreCheque));
            if (apres.GetValueOrDefault("BANQU_LC_COMPTEUR") is null) apres["BANQU_LC_COMPTEUR"] = 1L;
        }

        // Banque.GetBanqueByCode : le code porté par une AUTRE banque est refusé, en création comme en modification.
        await using (var r = await geste.LireAsync("SELECT TOP (1) BANQU_ID_BANQU FROM v2.BANQUE WHERE BANQU_CODE = @code AND (@id IS NULL OR BANQU_ID_BANQU <> @id)",
                         ct, new SqlParameter("@code", Texte("BANQU_CODE")), new SqlParameter("@id", (object?)id ?? DBNull.Value)))
            if (await r.ReadAsync(ct)) return IssueGeste.Refuser(CodeDejaUtilise);

        var colonnes = Textes.Select(t => t.Colonne).Concat(Cases.Select(c => c.Colonne)).Append("BANQU_LC_COMPTEUR").ToArray();
        var ecrites = colonnes.ToDictionary(c => c, c => apres.GetValueOrDefault(c) ?? (Cases.Any(x => x.Colonne == c) ? false : null));
        string verbe;
        if (id is null)
        {
            id = await geste.InsererAsync("v2.BANQUE", "BANQU_ID_BANQU", ecrites, ct);
            verbe = "a cree";
        }
        else
        {
            // OPE_BANQIDENTITE.DoVerifier (:68-74) sauve la banque et clôt sa demande « Modification banque » SANS tester qu'un champ a
            // changé : une fiche revalidée telle quelle est enregistrée (seules les colonnes changées sont réécrites, aucune ici).
            // fix-ok: mesuré le 29/11/2026 au banc du parcours (Sondes/Banques.cs, revalidation sans changement) : la V3 refusait
            // « Aucune modification : rien n'est enregistré. », un refus que RIG v2 n'a pas.
            var changees = colonnes.Where(c => !Equals(Normal(avant.GetValueOrDefault(c)), Normal(ecrites[c]))).ToArray();
            if (changees.Length > 0)
            {
                var parametres = changees.Select(c => new SqlParameter("@" + c, ecrites[c] ?? DBNull.Value)).Append(new SqlParameter("@id", id.Value)).ToArray();
                await geste.EcrireAsync($"UPDATE v2.BANQUE SET {string.Join(", ", changees.Select(c => $"{c} = @{c}"))} WHERE BANQU_ID_BANQU = @id", ct, parametres);
            }
            verbe = "a modifie";
        }

        var code = Texte("BANQU_CODE");
        var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus,
            (verbe == "a cree" ? "Création banque : " : "Modification banque : ") + code, null, ct);
        if (demande is null) return IssueGeste.Refuser(refus!);

        var idTexte = id.Value.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Banque {code} {(verbe == "a cree" ? "créée" : "modifiée")} (demande n°{demande.Numero}).", [idTexte],
            new TraceGeste("reglage", $"la banque {code}", idTexte, verbe, verbe == "a cree" ? null : avant, ecrites));
    }

    /// <summary>Une valeur comparable avant / après (un texte de la base peut porter des blancs de fin, un entier lu en int).</summary>
    private static object? Normal(object? v) => v switch
    {
        string s => s.Trim() is { Length: > 0 } t ? t : null,
        int i => (long)i,
        _ => v,
    };
}
