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
/// NON REPRIS, NOMMES : la case « Générer les dépens » (decochee par defaut : elle refait le jugement par le moteur Word de RIG v2) ; la validation greffe
/// n'est pas dans cet ecran, elle se fait dans « Rédaction en masse » (EcrivainRedactionEnMasse) ; une deuxieme minute demandee dans la meme ouverture de RIG v2
/// rejoint la meme demande, la V3 en cree une par geste.
/// </summary>
internal static class MinuteRedaction
{
    /// <summary>L'etat « projet révisé à rendre » (DecisionJudiciaire.eEtatRedaction.ReviseARendre).</summary>
    internal const string ReviseARendre = "3";

    private const string CodeProcessus = "REDA";

    internal const string PieceSansIndex = "Le document d'annexe numérisé n'a pas été trouvé en GED. Veuillez vérifier les documents numérisés en GEDJUD et leur "
                                           + "lien avec la décision judiciaire ou veuillez contacter AMITEL.";

    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Agir];

    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var texte] || !int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser("Choisissez une décision de la liste.");
        var repGeneral = (await EditionsV2.ColonnesAsync(geste, "v2.INSTANCE", ct)).Contains("INSTN_NUM_REP_GENERAL") ? "i.INSTN_NUM_REP_GENERAL" : "NULL";
        int instance;
        int? affaire;
        string role, nom, minute, general, etat;
        await using (var r = await geste.LireAsync($"""
            SELECT d.DCJDC_ID_INSTN, i.INSTN_ID_AFFRE, i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, d.DCJDC_NUM_REPERTOIRE, {repGeneral} AS General, d.DCJDC_ETAT_REDACTION
            FROM v2.DECISION_JUDICIAIRE AS d WITH (UPDLOCK)
            JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
            JOIN v2.CODE_AFFAIRE AS ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE
            WHERE d.DCJDC_ID_DCJDC = @id AND ca.R_CODEAFFAIR_TYPE_NUM_ROLE IN {LectureRedaction.Series}
            """, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Cette décision n'est plus dans la base du greffe : relisez la liste.");
            instance = Convert.ToInt32(r["DCJDC_ID_INSTN"], CultureInfo.InvariantCulture);
            affaire = r["INSTN_ID_AFFRE"] is DBNull ? null : Convert.ToInt32(r["INSTN_ID_AFFRE"], CultureInfo.InvariantCulture);
            (role, nom) = (FormeLigne.Texte(r, "INSTN_NUM_ROLE").Trim(), FormeLigne.Texte(r, "INSTN_NOM_COURANT").Trim());
            (minute, general, etat) = (FormeLigne.Texte(r, "DCJDC_NUM_REPERTOIRE").Trim(), FormeLigne.Texte(r, "General").Trim(), FormeLigne.Texte(r, "DCJDC_ETAT_REDACTION").Trim());
        }
        if (etat != ReviseARendre)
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
        if (document is null) return IssueGeste.Refuser($"La décision du rôle {role} n'a pas de jugement rédigé : sa minute ne s'imprime pas.");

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

        var numeros = string.Join(' ', new[] { role, minute, general }.Where(n => n.Length > 0).Distinct());
        var (idDemande, numero, refus) = await EditionsV2.DemandeValideeAsync(geste, CodeProcessus, new EditionsV2.ObjetDemande(affaire, nom, role, numeros,
            VerrouDemandeV2.SequenceurInstance, instance.ToString(CultureInfo.InvariantCulture)), ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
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
