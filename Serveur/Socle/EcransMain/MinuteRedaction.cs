using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Rédaction d'une décision » (PROC_REDA) : le geste IMPRIMER LA MINUTE SEULE (lot 8 du plan-9ec7f16d, 23/12/2026). La minute de la redaction etait
/// l'ecart le plus lourd des minutes REDA : 5 092 des 8 149 depuis 2025. Le document lui-meme est celui de <see cref="MinutesAudience"/>, assemble par le
/// Word du poste a « Visualiser » puis range en GED (ProductionV3.RangerMinuteAsync).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_REDA\ETP_REDA) :
///   - le bouton « Imprimer la Minute seule » de l'etat 3, « projet révisé à rendre » (OPE_REDA_3_PROJET_REVISE_A_RENDRE.cs:22-24, :84-92) : la decision
///     garde son etat ; le numero de minute existe deja (la validation greffe l'attribue) ;
///   - une decision dont le document est sorti de la GED par un agent est bloquee (DocumentREDA.TestDecisionBloquee, DocumentREDA.cs:1511-1545) ;
///   - LancerTableauEdition (OPE_REDA_SOUS_ETAT.cs:253-281) : avec REDA_PRINT_PIECES_NUM, une piece numerisee sans index arrete tout, sinon le nombre de
///     pages des annexes se range dans le document ; puis TraiterImpression(MinuteSeule) (ImpressionREDA.cs) ;
///   - la demande du processus REDA, sur l'instance (ETP_REDA.GetDemande), validee, ses numeros completes (_ValidationDemandeEdition).
/// L'IMPRESSION LEGALE (lot 20 du plan-30d57fd7, 31/12/2026) : le bouton « Impression légale » des etats 3 et 4 (OPE_REDA_3:63, OPE_REDA_4:65 ; ImpressionLegale et
/// FermetureTableauEdition, OPE_REDA_SOUS_ETAT.cs:226-420), memes controles et meme demande : la minute, puis les lettres, grosses, copies et expeditions de chaque
/// destinataire (<see cref="EditionsLegalesV2"/>) ; une decision « révisé à rendre » passe « rendu avant signature », l'expertise liee recoit son numero, ajoute a ceux de la
/// demande. Les editions d'un destinataire qui a un coffre partent au coffre-fort : c'etait le seul geste createur de depots qui manquait a la V3.
/// REMETTRE LA DECISION (lot 20, meme jour) : « Copie » et « Expédition » des etats 4 et 5 (OPE_REDA_4:90-117, OPE_REDA_5:408-436), « Première Grosse » et « Grosse
/// supplémentaire » de l'etat 5 (OPE_REDA_5:268-300). RIG v2 ouvre un tableau ou l'agent choisit les destinataires ; ici il les coche avant (<see cref="DestinatairesAsync"/>).
/// La grosse s'annote sur la decision (« Première Grosse délivrée à … », type U) et refait une copie. C'est de la que viennent les depots de la Redaction : 551 editions au
/// coffre depuis 2025 dans RIG_DEV (503 expeditions, 48 grosses), contre 4 impressions legales.
/// NON REPRIS, NOMMES : la case « Générer les dépens » (decochee par defaut : elle refait le jugement par le moteur Word de RIG v2) ; la validation greffe
/// n'est pas dans cet ecran, elle se fait dans « Rédaction en masse » (EcrivainRedactionEnMasse) ; une deuxieme minute demandee dans la meme ouverture de RIG v2
/// rejoint la meme demande, la V3 en cree une par geste.
/// </summary>
internal static class MinuteRedaction
{
    /// <summary>L'etat « projet révisé à rendre » (DecisionJudiciaire.eEtatRedaction.ReviseARendre).</summary>
    internal const string ReviseARendre = "3";

    /// <summary>L'etat « jugement rendu avant signature » (DecisionJudiciaire.eEtatRedaction.RenduAvantSignature).</summary>
    internal const string RenduAvantSignature = "4";

    /// <summary>L'etat « jugement rendu et signé » (DecisionJudiciaire.eEtatRedaction.RenduEtSigne).</summary>
    internal const string RenduEtSigne = "5";

    private const string CodeProcessus = "REDA";

    private enum Sorte { Minute, Legale, Remise }

    /// <summary>Les documents a remettre : leur code, leur nom, leur lettre d'edition et le debut de l'annotation d'une grosse.</summary>
    private static readonly Dictionary<string, (string Nom, char Lettre, string? Annotation)> Documents = new(StringComparer.Ordinal)
    {
        [RemiseDecision.Expedition] = ("Expédition", 'E', null), [RemiseDecision.Copie] = ("Copie", 'C', null),
        [RemiseDecision.PremiereGrosse] = ("Première grosse", 'G', "Première Grosse"), [RemiseDecision.GrosseSupplementaire] = ("Grosse supplémentaire", 'G', "Grosse supplémentaire"),
    };

    internal const string PieceSansIndex = "Le document d'annexe numérisé n'a pas été trouvé en GED. Veuillez vérifier les documents numérisés en GEDJUD et leur "
                                           + "lien avec la décision judiciaire ou veuillez contacter AMITEL.";

    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Agir];

    public static Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => JouerAsync(geste, Sorte.Minute, ct);

    /// <summary>« Impression légale » : la minute et les editions de tous les destinataires.</summary>
    public static Task<IssueGeste> ImprimerLegaleAsync(GesteEnCours geste, CancellationToken ct) => JouerAsync(geste, Sorte.Legale, ct);

    /// <summary>Un document de la decision (<see cref="RemiseDecision"/>) aux destinataires coches, au coffre-fort de ceux qui en ont un.</summary>
    public static Task<IssueGeste> RemettreAsync(GesteEnCours geste, CancellationToken ct) => JouerAsync(geste, Sorte.Remise, ct);

    /// <summary>Tous les destinataires de l'instance de la decision, ceux que le tableau des editions de RIG v2 propose, et s'ils ont un coffre-fort.</summary>
    public static async Task<DestinataireDecisionLu[]> DestinatairesAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        int instance;
        await using (var r = await geste.LireAsync("SELECT DCJDC_ID_INSTN FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @id AND DCJDC_ID_INSTN IS NOT NULL", ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return [];
            instance = Convert.ToInt32(r[0], CultureInfo.InvariantCulture);
        }
        var tous = await EditionsEvenementV2.ListeAsync(geste, new EditionsEvenementV2.Instance(instance, "", null, null, null, null), new EditionsEvenementV2.Acteurs(Parties: true), ct);
        return [.. tous.Where(a => a.Valeur.Length > 0 && a.Libelle.Length > 0).DistinctBy(EditionsLegalesV2.CleChoix)
            .Select(a => new DestinataireDecisionLu(EditionsLegalesV2.CleChoix(a), a.Libelle, a.Code.Replace("INST_", "", StringComparison.Ordinal), a.NomCoffre.Length > 0))];
    }

    private static async Task<IssueGeste> JouerAsync(GesteEnCours geste, Sorte sorte, CancellationToken ct)
    {
        var legale = sorte == Sorte.Legale;
        (string Nom, char Lettre, string? Annotation) remis = default;
        string[] cles = [];
        if (sorte == Sorte.Remise)
        {
            if (!Documents.TryGetValue(geste.Valeur(RemiseDecision.Section, RemiseDecision.Document) ?? "", out remis)) return IssueGeste.Refuser("Choisissez le document à remettre.");
            cles = (geste.Valeur(RemiseDecision.Section, RemiseDecision.Destinataires) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (cles.Length == 0) return IssueGeste.Refuser("Cochez au moins un destinataire.");
        }
        if (geste.Demande.Ids is not [var texte] || !int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser("Choisissez une décision de la liste.");
        var repGeneral = (await EditionsV2.ColonnesAsync(geste, "pcol.Instance", ct)).Contains("NumeroRepertoire") ? "i.NumeroRepertoire" : "NULL";
        int instance;
        int? affaire;
        string role, nom, minute, general, etat;
        await using (var r = await geste.LireAsync($"""
            SELECT d.DCJDC_ID_INSTN, i.IdAffaire AS INSTN_ID_AFFRE, i.NumeroRole AS INSTN_NUM_ROLE, i.NomCourant AS INSTN_NOM_COURANT, d.DCJDC_NUM_REPERTOIRE, {repGeneral} AS General, d.DCJDC_ETAT_REDACTION
            FROM v2.DECISION_JUDICIAIRE AS d WITH (UPDLOCK)
            JOIN pcol.Instance AS i ON i.Id = d.DCJDC_ID_INSTN
            JOIN pcol.TypeAffaire AS ca ON ca.Code = i.TypeAffaire
            WHERE d.DCJDC_ID_DCJDC = @id AND ca.SerieRole IN {LectureRedaction.Series}
            """, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Cette décision n'est plus dans la base du greffe : relisez la liste.");
            instance = Convert.ToInt32(r["DCJDC_ID_INSTN"], CultureInfo.InvariantCulture);
            affaire = r["INSTN_ID_AFFRE"] is DBNull ? null : Convert.ToInt32(r["INSTN_ID_AFFRE"], CultureInfo.InvariantCulture);
            (role, nom) = (FormeLigne.Texte(r, "INSTN_NUM_ROLE").Trim(), FormeLigne.Texte(r, "INSTN_NOM_COURANT").Trim());
            (minute, general, etat) = (FormeLigne.Texte(r, "DCJDC_NUM_REPERTOIRE").Trim(), FormeLigne.Texte(r, "General").Trim(), FormeLigne.Texte(r, "DCJDC_ETAT_REDACTION").Trim());
        }
        if (legale && etat != ReviseARendre && etat != RenduAvantSignature)
            return IssueGeste.Refuser($"L'impression légale se fait pour une décision « révisé à rendre » ou « rendu avant signature » : celle du rôle {role} n'y est pas.");
        if (sorte == Sorte.Remise && etat != RenduEtSigne && (etat != RenduAvantSignature || remis.Annotation is not null))
            return IssueGeste.Refuser($"{remis.Nom} : la décision du rôle {role} n'est pas encore {(remis.Annotation is null ? "rendue" : "signée")}.");
        var qui = sorte == Sorte.Remise ? (await DestinatairesAsync(geste, id, ct)).Where(x => cles.Contains(x.Cle)).ToArray() : [];
        if (qui.Length < cles.Distinct().Count()) return IssueGeste.Refuser("Un destinataire coché n'est plus dans l'affaire : relisez la décision.");
        if (sorte == Sorte.Minute && etat != ReviseARendre)
            return IssueGeste.Refuser($"La minute seule s'imprime pour une décision « révisé à rendre » : celle du rôle {role} n'y est pas.");

        int? document = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) dd.DCMDS_ID_DCMDS, g.GDRG_LOGIN_NT_EXTRACTION
            FROM v2.DOCUMENT_DOSSIER AS dd JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = dd.DCMDS_NUM_DOCUMENT_1
            WHERE dd.DCMDS_CODE_ENTITE = @e AND dd.DCMDS_VALEUR_ID_METIER = @id ORDER BY dd.DCMDS_ID_DCMDS DESC
            """, ct, new SqlParameter("@e", MinutesAudience.CodeEntite), new SqlParameter("@id", id)))
            if (await r.ReadAsync(ct))
            {
                if (FormeLigne.Texte(r, "GDRG_LOGIN_NT_EXTRACTION").Trim() is { Length: > 0 } agent)
                    return IssueGeste.Refuser($"La décision est bloquée par un utilisateur : son document est ouvert par {agent}.");
                document = r.GetInt32(0);
            }
        if (document is null) return IssueGeste.Refuser($"La décision du rôle {role} n'a pas de jugement rédigé : {(sorte == Sorte.Minute ? "sa minute" : "elle")} ne s'imprime pas.");

        if (await CreationPcV2.ParametreAsync(geste, "REDA_PRINT_PIECES_NUM", ct) == "1")
        {
            int pieces = 0, pages = 0;
            await using (var r = await geste.LireAsync("""
                SELECT x.Trouve, x.Pages FROM v2.VIDIGED_DJ AS l
                OUTER APPLY (SELECT TOP (1) 1 AS Trouve, i.VGIDX_NB_PAGES AS Pages FROM v2.VIDIGED_INDEX AS i WHERE i.VGIDX_GUID_DOCUMENT = l.VGDDJ_GUID_DOCUMENT) AS x
                WHERE l.VGDDJ_ID_DCJDC = @id AND l.VGDDJ_ID_INSTN = @i
                """, ct, new SqlParameter("@id", id), new SqlParameter("@i", instance)))
                while (await r.ReadAsync(ct))
                {
                    if (r["Trouve"] is DBNull) return IssueGeste.Refuser(PieceSansIndex);
                    pieces++;
                    if (r["Pages"] is not DBNull) pages += Convert.ToInt32(r["Pages"], CultureInfo.InvariantCulture);
                }
            if (pieces > 0)
                await geste.EcrireAsync("UPDATE v2.DOCUMENT_DOSSIER SET DCMDS_PIECES_JOINTES = @p WHERE DCMDS_ID_DCMDS = @d", ct, new SqlParameter("@p", pages), new SqlParameter("@d", document.Value));
        }

        string expertise = "", dite = "";
        if (legale)
        {
            var (numeroExpertise, attribue, refusExpertise) = await EcrivainImpressionLegale.RendreAvantSignatureAsync(geste, (await EcrivainImpressionLegale.DecisionAsync(geste, id, ct, prononcee: false))!, ct);
            if (refusExpertise is not null) return refusExpertise;
            (expertise, dite) = (numeroExpertise, attribue is null ? "" : $" ; {attribue}");
        }

        var numeros = string.Join(' ', new[] { role, expertise, minute, general }.Where(n => n.Length > 0).Distinct());
        var (idDemande, numero, refus) = await EditionsV2.DemandeValideeAsync(geste, CodeProcessus, new EditionsV2.ObjetDemande(affaire, nom, role, numeros,
            DemandesRcs.Instance, instance.ToString(CultureInfo.InvariantCulture)), ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        if (legale)
        {
            var bilan = await EditionsLegalesV2.PoserAsync(geste, idDemande, numero!, id, avecEvenements: false, ct);
            return new IssueGeste.Fait($"Impression légale de la décision du rôle {role} : {bilan.Phrase}{dite} ; demande {numero} validée. Aucune imprimante n'est appelée : "
                                       + "« Visualiser » fait assembler chacune par le Word du poste.",
                [new TraceGeste("affaire", $"l'impression légale de la décision n° {id} de l'instance {role}", EditionsV2.Texte(id), "a modifie", new { EtatRedaction = etat },
                    new { EtatRedaction = RenduAvantSignature, Expertise = expertise, Demande = numero, bilan.Posees, bilan.AuCoffre })],
                [EditionsV2.Texte(id)])
            {
                Editions = await EditionsV2.DuGesteAsync(geste, [idDemande], ct),
            };
        }
        if (sorte == Sorte.Remise)
        {
            foreach (var x in remis.Annotation is null ? [] : qui)
                await geste.InsererAsync("v2.ANNOTATION", "ANNOT_ID_ANNOT", new Dictionary<string, object?>
                {
                    ["ANNOT_ID_DCJDC"] = id, ["ANNOT_DATE"] = geste.Maintenant, ["ANNOT_TEXTE"] = $"{remis.Annotation} délivrée à {x.Nom}", ["ANNOT_TYPE_ANNOTATION"] = "U",
                    ["ANNOT_AJOUT_MANUEL_MINUTE"] = false,
                }, ct);
            var bilan = await EditionsLegalesV2.PoserAsync(geste, idDemande, numero!, id, avecEvenements: false, ct,
                new EditionsLegalesV2.Choix(remis.Lettre, cles, geste.Valeur(RemiseDecision.Section, RemiseDecision.Lettre) == "1"));
            if (bilan.Posees == 0) return IssueGeste.Refuser($"{remis.Nom} : une décision valant vente n'en a pas.");
            return new IssueGeste.Fait($"{remis.Nom} de la décision du rôle {role} pour {string.Join(", ", qui.Select(x => x.Nom))} : {bilan.Phrase} ; demande {numero} validée.",
                [new TraceGeste("affaire", $"{remis.Nom.ToLowerInvariant()} de la décision n° {id} de l'instance {role}", EditionsV2.Texte(id), "a cree", null,
                    new { Demande = numero, Destinataires = cles, bilan.Posees, bilan.AuCoffre })],
                [EditionsV2.Texte(id)])
            {
                Editions = await EditionsV2.DuGesteAsync(geste, [idDemande], ct),
            };
        }
        var m = await MinutesAudience.DemandeMinuteAsync(geste.Base, geste.Transaction, id, ct, seule: true);
        var edition = await EditionsV2.DemandeEditionAsync(geste, idDemande, EditionsV2.SansParametre(m.Libelle, "REDA_EDITION"), m.Libelle, "DECISION_JUD",
            EditionsV2.Texte(id), null, null, ct, m.Colonnes);
        return new IssueGeste.Fait($"Minute {(minute.Length > 0 ? minute + " " : "")}du rôle {role} au tableau des éditions, {(m.Imprimer ? "à imprimer" : "sans impression (juge à signature dématérialisée)")}"
                                   + $" ; demande {numero} validée. « Visualiser » la fait assembler par le Word du poste.",
            [new TraceGeste("affaire", $"la minute de la décision n° {id} de l'instance {role}", EditionsV2.Texte(id), "a cree", null, new { Edition = edition, Demande = numero, m.Imprimer })],
            [EditionsV2.Texte(id)])
        {
            Editions = await EditionsV2.DuGesteAsync(geste, [idDemande], ct),
        };
    }
}
