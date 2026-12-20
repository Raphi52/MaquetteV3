using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Impression légale » (PROC_IMPLEG) : « Imprimer la sélection » fait ce que RIG v2 ecrit a la validation de l'impression legale --
/// la decision « Révisé à rendre » passe « Rendu avant signature », et l'expertise liee recoit son numero -- dans la base du greffe.
/// Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurImpressionLegale.cs. Plan « RIG v3 100 % fonctionnel », lot 10, 27/11/2026.
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_IMPLEG\PROC_IMPLEG\Etapes - Operations\OPE_IMPLEG.cs (proc_impleg.md, Detail
/// OPE) -- _ValidationSauver (:405-447), pour chaque decision cochee :
///   - si son type de decision a un type de mesure lie (R_TYPEDECISI_TYPE_MESURE_LIE : une expertise) : la mesure de la decision
///     recoit la date d'ouverture = la date de la decision et, sans numero, le numero JMEXP de l'annee de la decision
///     (Numerotation.Generer(« JMEXP », annee), :421-424 ; en V3 num.Attribuer) ;
///   - si elle est « Révisé à rendre » (3) : DocumentREDA.UpdateEtats(RenduAvantSignature) (Outils\DLL\RigReda\Public\DocumentREDA.cs:
///     428-470) -- etat de redaction 4, diffusion 2 (copie ou expedition), stabilite 2 (modifiable avant signature), puis
///     Instance.UpdateCentralisation (INSTN_TOP_EXPERIAN = 0, INSTN_DATE_MAJ_INFOG = maintenant).
/// CONTROLES : un geste connu ; « Veuillez sélectionner au moins une décision pour continuer » (DoVerifier, :299-301, au mot pres) ;
/// chaque decision est dans la liste (etat 3 ou 4, sur l'appel de son prononce).
///   - LES DEMANDES (_DoGenererLesDemandesEditions, :369-396 ; lot 8 du plan-72560f4a, 19/12/2026) : la demande du processus, validee et
///     nommee de l'audience (DMND_NOM = MetierTitre, :396 : AudienceCabinet.MetierTitreBase, AudienceCabinet.cs:22-50 -- « Audience du mar.
///     10/02/2026 à 14h00 - Prononcé jugements PC », demande D2623800018 de RIG_DEV), puis une demande IMPLEG validee par instance cochee
///     (Demande.CreateDemande, :372-381 : son affaire, son nom courant, son role, le sequenceur 2J de l'instance ; D2623800019 et 20).
///   - LES MINUTES (ImpressionREDA.TraiterImpression(ImpressionLegaleEnMasse), :367 ; lot 4 du plan-e9308773, 19/12/2026) : une demande
///     d'edition JGTM par decision, sur la demande du processus, imprimee ou non selon REDA_MINUTE_IMPLEG, gardee comme RIG v2 la garde
///     (Editions\MinutesAudience.cs, DemandeMinuteAsync) ; « Visualiser » la fait assembler par le Word du poste (MaquettesV3).
/// Traces : famille « affaire », « a modifie », l'etat de redaction et le numero d'expertise avant et apres.
///
/// NON REPRIS (nomme) : les autres editions de l'impression legale (lettres de notification, grosses, copies, expeditions des destinataires,
/// DocumentREDA.cs:1913-) ; aucune imprimante n'est appelee (REDA_IMPRIMANTE_IMPLEG est seulement ecrit sur la minute, l'imprimante choisie a l'ecran ne
/// l'est pas) ; la regeneration des depens (case « dépens », :315-328) ; la creation d'une mesure absente (AddMesure, :411-415 -- « code à
/// laisser temporairement ») : sans mesure, pas d'expertise a numeroter ; l'ecran recapitulatif des expertises (ETP_RECAP) : le message les donne.
/// </summary>
internal sealed class EcrivainImpressionLegale : IEcrivainEcran
{
    public string Procedure => "PROC_IMPLEG";
    public string Ecran => "Impression légale";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Decider];

    /// <summary>Le geste du descripteur, au mot pres (le bouton EDITION de FORM_IMPLEG).</summary>
    internal const string Imprimer = "Imprimer la sélection";

    /// <summary>Le code processus des demandes (MetierCodeProcessus ; DMND_CODE_PROSS des demandes IMPLEG de RIG_DEV).</summary>
    internal const string CodeProcessus = "IMPLEG";

    /// <summary>Une decision a l'impression legale (etat 3 ou 4, sur l'appel de son prononce), avec la mesure de son type de mesure lie.</summary>
    internal sealed record Decision(int Id, int IdInstance, string Role, string Etat, DateTime? Date, string TypeMesure, int? IdMesure, string NumeroMesure,
                                    int IdAudience);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Imprimer) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Veuillez sélectionner au moins une décision pour continuer");

        var decisions = new List<Decision>();
        foreach (var id in ids)
        {
            var d = int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? await DecisionAsync(geste, n, ct) : null;
            // La decision en rouge a l'ecran (IssueGeste.Ligne) : la selection part en un seul geste, le refus doit dire laquelle.
            var introuvable = $"Décision introuvable parmi celles à imprimer de l'audience ({id}).";
            if (d is null) return IssueGeste.Refuser(introuvable, [IssueGeste.Ligne(id, introuvable)]);
            decisions.Add(d);
        }

        var traces = new List<TraceGeste>();
        var expertises = new List<string>();
        foreach (var d in decisions)
        {
            var (numero, expertise, refusExpertise) = await RendreAvantSignatureAsync(geste, d, ct);
            if (refusExpertise is not null) return refusExpertise;
            if (expertise is not null) expertises.Add(expertise);
            traces.Add(new TraceGeste("affaire", $"l'impression légale de la décision du rôle {d.Role}", d.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { EtatRedaction = LecteurImpressionLegale.LibelleEtat(d.Etat, ""), Expertise = d.NumeroMesure },
                new { EtatRedaction = LecteurImpressionLegale.LibelleEtat("4", ""), Expertise = numero }));
        }
        // UNE AUDIENCE PAR DEMANDE DU PROCESSUS (lot 16 du plan-5c192605, 20/12/2026). RIG v2 ne traite qu'UNE audience par processus
        // (MetierAudience, recue en « IdAudience » ou choisie dans la recherche d'audience, OPE_IMPLEG.cs:40,65-76) : ses decisions cochees
        // vont a UNE demande du processus, nommee de l'audience (:396). La V3 montre les decisions de toutes les audiences du jour choisi
        // (LecteurImpressionLegale) : une selection qui en couvre plusieurs fait ce que feraient autant de processus RIG v2, une demande du
        // processus par audience, avec SES demandes d'instance et SES minutes, sans melange.
        var demandes = new List<string>();
        var idsProcessus = new List<int>();
        int minutes = 0, imprimees = 0;
        foreach (var audience in decisions.GroupBy(d => d.IdAudience))
        {
            // Les demandes (en tete du fichier) : celle du processus d'abord (RIG v2 la cree a l'ouverture : son numero precede ceux des instances).
            var (idProcessus, numeroProcessus, refusProcessus) = await EditionsV2.DemandeProcessusValideeAsync(geste, CodeProcessus,
                await TitreAudienceAsync(geste, audience.First().Id, ct), ct);
            if (refusProcessus is not null) return IssueGeste.Refuser(refusProcessus);
            idsProcessus.Add(idProcessus);
            demandes.Add(numeroProcessus!);
            foreach (var idInstance in audience.Select(d => d.IdInstance).Distinct())
            {
                int? idAffaire = null;
                string nom = "", role = "";
                await using (var r = await geste.LireAsync("SELECT INSTN_ID_AFFRE, INSTN_NOM_COURANT, INSTN_NUM_ROLE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct,
                                 new SqlParameter("@i", idInstance)))
                    if (await r.ReadAsync(ct))
                        (idAffaire, nom, role) = (r["INSTN_ID_AFFRE"] is DBNull ? null : Convert.ToInt32(r["INSTN_ID_AFFRE"], CultureInfo.InvariantCulture),
                                                  FormeLigne.Texte(r, "INSTN_NOM_COURANT"), FormeLigne.Texte(r, "INSTN_NUM_ROLE"));
                var (_, numero, refus) = await EditionsV2.DemandeValideeAsync(geste, CodeProcessus, new EditionsV2.ObjetDemande(idAffaire, nom, role, role,
                    VerrouDemandeV2.SequenceurInstance, idInstance.ToString(CultureInfo.InvariantCulture)), ct);
                if (refus is not null) return IssueGeste.Refuser(refus);
                demandes.Add(numero!);
            }

            // Les minutes (ImpressionREDA.TraiterImpression(ImpressionLegaleEnMasse), :367) : une demande d'edition JGTM par decision, sur la demande
            // du processus de SON audience, comme RIG v2 la cree et la garde (MinutesAudience.DemandeMinuteAsync).
            foreach (var d in audience)
            {
                var minute = await Editions.MinutesAudience.DemandeMinuteAsync(geste.Base, geste.Transaction, d.Id, ct);
                if (!minute.Garder) continue;
                await EditionsV2.DemandeEditionAsync(geste, idProcessus, EditionsV2.SansParametre(minute.Libelle, "REDA_EDITION"), minute.Libelle,
                    "DECISION_JUD", EditionsV2.Texte(d.Id), null, minute.Imprimante, ct, minute.Colonnes);
                minutes++;
                if (minute.Imprimer) imprimees++;
            }
        }

        var nombre = decisions.Count;
        var message = (nombre > 1 ? $"{nombre} décisions passées" : "Décision passée") + " « Impression légale effectuée »"
            + (expertises.Count == 0 ? "" : $" ; {string.Join(", ", expertises)}")
            + (idsProcessus.Count > 1 ? $" ; {idsProcessus.Count} audiences, une demande du processus chacune" : "")
            + $" ; demandes {string.Join(", ", demandes)} validées"
            + (minutes == 0 ? " ; aucune minute à imprimer (réglage REDA_MINUTE_IMPLEG du greffe)"
               : $" ; {minutes} minute{(minutes > 1 ? "s" : "")} au tableau des éditions, {imprimees} à imprimer")
            + ". Aucune imprimante n'est appelée : « Visualiser » fait assembler la minute par le Word du poste.";
        // Le tableau des editions apres la validation (OPE_IMPLEG.cs:367-404 : ParametreEdition.ListeDemandesEdition), celles de la demande du
        // processus : chaque minute y porte « Visualiser » (MaquettesV3).
        return new IssueGeste.Fait(message, [.. traces], [.. decisions.Select(d => d.Id.ToString(CultureInfo.InvariantCulture))])
        {
            Editions = await EditionsV2.DuGesteAsync(geste, idsProcessus, ct),
        };
    }

    /// <summary>La decision <paramref name="id"/> si elle est a l'impression legale (etat 3 « Révisé à rendre » ou 4 « Rendu avant signature »,
    /// sur l'appel de son prononce) ; null sinon. Aussi lue par « Publicités en attente » (EcrivainPublicitesEnAttente, case « impression légale »).</summary>
    internal static async Task<Decision?> DecisionAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT d.DCJDC_ID_DCJDC, d.DCJDC_ID_INSTN, ap.APPAF_ID_ADNC, i.INSTN_NUM_ROLE, d.DCJDC_ETAT_REDACTION, ISNULL(d.DCJDC_DATE, d.DCJDC_DATE_PREVUE) AS DateDecision,
                   td.R_TYPEDECISI_TYPE_MESURE_LIE, m.MSINS_ID_MSINS, m.MSINS_NUM_MESURE
            FROM v2.DECISION_JUDICIAIRE AS d
            JOIN v2.APPEL_AFFAIRE AS ap ON ap.APPAF_ID_APPAF = d.DCJDC_ID_APPAF_PRONONCER
            JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
            JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
            OUTER APPLY (SELECT TOP (1) x.MSINS_ID_MSINS, x.MSINS_NUM_MESURE FROM v2.MESURE AS x WHERE x.MSINS_ID_DCJDC = d.DCJDC_ID_DCJDC ORDER BY x.MSINS_ID_MSINS) AS m
            WHERE d.DCJDC_ID_DCJDC = @id AND (d.DCJDC_ETAT_REDACTION = '3' OR d.DCJDC_ETAT_REDACTION = '4')
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Decision(id, Convert.ToInt32(r["DCJDC_ID_INSTN"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "INSTN_NUM_ROLE"),
            FormeLigne.Texte(r, "DCJDC_ETAT_REDACTION"), FormeLigne.DateDe(r, "DateDecision"), FormeLigne.Texte(r, "R_TYPEDECISI_TYPE_MESURE_LIE"),
            r["MSINS_ID_MSINS"] is DBNull ? null : Convert.ToInt32(r["MSINS_ID_MSINS"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "MSINS_NUM_MESURE"),
            Convert.ToInt32(r["APPAF_ID_ADNC"], CultureInfo.InvariantCulture));
    }

    /// <summary>_ValidationSauver (OPE_IMPLEG.cs:405-447), aussi _ValidationSauverImpleg de « Publicités en attente »
    /// (OPE_LIST_EVE_PRO_EN_ATTENTE.cs:1507-1545) : l'expertise liee recoit sa date d'ouverture et, sans numero, le numero JMEXP de l'annee de la
    /// decision ; une decision « Révisé à rendre » passe « Rendu avant signature » (UpdateEtats) et son instance est centralisee. Rend le numero
    /// d'expertise, ce que le message en dit (un numero attribue), ou le refus de la numerotation.</summary>
    internal static async Task<(string Numero, string? Expertise, IssueGeste? Refus)> RendreAvantSignatureAsync(GesteEnCours geste, Decision d, CancellationToken ct)
    {
        var numero = d.NumeroMesure;
        string? expertise = null;
        if (d.TypeMesure.Length > 0 && d.IdMesure is { } mesure)
        {
            if (numero.Length == 0)
            {
                var annee = (d.Date ?? geste.Maintenant).Year;
                var n = await geste.AttribuerNumeroAsync(new DemandeNumero("JMEXP", annee), ct);
                if (n.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(n.Numero))
                    return (numero, null, IssueGeste.Refuser($"Numéro d'expertise JMEXP {annee} du rôle {d.Role} : {n.Message ?? "aucun numéro donné"} (code {n.Code})."));
                numero = n.Numero;
                expertise = $"{d.Role} : expertise {numero}";
            }
            await geste.EcrireAsync("UPDATE v2.MESURE SET MSINS_DATE_OUVERTURE = @date, MSINS_NUM_MESURE = @num WHERE MSINS_ID_MSINS = @m", ct,
                new SqlParameter("@date", (object?)d.Date ?? DBNull.Value), new SqlParameter("@num", numero), new SqlParameter("@m", mesure));
        }
        if (d.Etat == "3")
        {
            await geste.EcrireAsync("UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ETAT_REDACTION = '4', DCJDC_ETAT_DIFFUSION = '2', DCJDC_ETAT_STABILITE = '2' WHERE DCJDC_ID_DCJDC = @id",
                ct, new SqlParameter("@id", d.Id));
            await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_TOP_EXPERIAN = 0, INSTN_DATE_MAJ_INFOG = @m WHERE INSTN_ID_INSTN = @i", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@i", d.IdInstance));
        }
        return (numero, expertise, null);
    }

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>AudienceCabinet.MetierTitreBase (AudienceCabinet.cs:22-50) de l'audience du prononce de la decision : « Audience du mar.
    /// 10/02/2026 à 14h00 - » et sa section, sinon sa chambre ; « Cabinet du mar. 10/02/2026 - à 14h00 » et son juge (civilite abregee et
    /// nom, Juge.NomCompletSansPrenom). Null sans audience.</summary>
    private static async Task<string?> TitreAudienceAsync(GesteEnCours geste, int idDecision, CancellationToken ct)
    {
        var civilite = (await EditionsV2.ColonnesAsync(geste, "v2.CIVILITE", ct)).Contains("R_CIVILITE_ABREGE_EDIT")
            ? "(SELECT TOP (1) cv.R_CIVILITE_ABREGE_EDIT FROM v2.CIVILITE AS cv WHERE cv.R_CIVILITE_VALEUR = jc.JUG_CIVILITE)" : "CAST(NULL AS varchar(10))";
        await using var r = await geste.LireAsync($"""
            SELECT a.AUDNC_AUDIENCE, a.AUDNC_DATE, a.AUDNC_HEURE, se.R_SECTION_LIBELLE_ECRAN AS Section, ch.R_CHAMBRE_LIBELLE_ECRAN AS Chambre,
                   jc.JUG_NOM, {civilite} AS Civilite
            FROM v2.DECISION_JUDICIAIRE AS d
            JOIN v2.APPEL_AFFAIRE AS ap ON ap.APPAF_ID_APPAF = d.DCJDC_ID_APPAF_PRONONCER
            JOIN v2.AUDIENCE_CABINET AS a ON a.AUDNC_ID_ADNC = ap.APPAF_ID_ADNC
            {AudiencesV2.Jointures}
            WHERE d.DCJDC_ID_DCJDC = @d
            """, ct, new SqlParameter("@d", idDecision));
        if (!await r.ReadAsync(ct) || FormeLigne.DateDe(r, "AUDNC_DATE") is not { } date) return null;
        var heure = FormeLigne.Texte(r, "AUDNC_HEURE").Replace(':', 'h');
        var jour = date.ToString("ddd dd/MM/yyyy", Francais);
        if (r["AUDNC_AUDIENCE"] is not DBNull && Convert.ToBoolean(r["AUDNC_AUDIENCE"], CultureInfo.InvariantCulture))
            return $"Audience du {jour}" + (heure.Trim().Length > 0 ? $" à {heure}" : "")
                   + (FormeLigne.Texte(r, "Section") is { Length: > 0 } section ? $" - {section}" : FormeLigne.Texte(r, "Chambre") is { Length: > 0 } chambre ? $" - {chambre}" : "");
        var juge = $"{FormeLigne.Texte(r, "Civilite")} {FormeLigne.Texte(r, "JUG_NOM")}".Trim();
        return $"Cabinet du {jour}" + (heure.Trim().Length > 0 ? $" - à {heure}" : "") + (juge.Length > 0 ? $" {juge}" : "");
    }
}
