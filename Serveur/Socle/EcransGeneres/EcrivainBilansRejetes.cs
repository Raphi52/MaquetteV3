using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Bilans en rejet » (PROC_REJETS_BILANS) : « Envoyer vers XDCA » ouvre l'ecran « Correction d'un dépôt de comptes » (PROC_XDCA) sur le
/// depot du bilan coche. Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurBilansRejetes.cs (Id = l'acte depose, ACTDP_ID_ACDPS).
///
/// SOURCE (ancien RIG) : EnvoyerVersXdca, RIG\DLL\Processus\PROC_REJETS_BILANS\ETP_REJETS_BILANS\OPE_REJETS_BILANS.cs:237-262
/// (FDDA 17770) : la V2 cree une affaire et une demande XDCA (l. 241-256), puis ouvre l'ecran XDCA dessus (l. 257). La V3 ouvre
/// l'ecran ; c'est lui qui cree l'affaire et la demande a l'enregistrement (EcrivainCorrectionDepot.cs, lot 4 du plan-30d57fd7,
/// 28/12/2026) : une correction abandonnee ne laisse donc pas de demande ouverte.
///
/// CONTROLES, avant toute ecriture :
///   1. UN bilan : la grille de la V2 est a selection unique (ultDataGridViewRejetsBilans.cs:187, MultiSelect = false) et le geste
///      part sur la ligne selectionnee, rien sans selection (garde SelectedIdDossierRcs != -1, l. 238). La V2 n'a pas de message
///      (le geste ne fait rien) : la V3 refuse en le disant ;
///   2. le bilan est encore un bilan en rejet : un acte depose d'un exercice, a l'un des codes de rejet de la liste
///      (LecteurBilansRejetes.CodesRejet, proc_rejets_bilans.md:501) -- la V2 n'agit que sur les lignes de sa grille.
///
/// IMPOSSIBLE SANS SERVICE (dit au chef) : le renvoi a Infogreffe (_RenvoyerBilanToInfogreffe, l. 364-436 ; FDDA 17758) EXTRAIT le PDF
/// du bilan de Vidiged, en change les metadonnees pour que son empreinte MD5 change, le RE-ARCHIVE dans Vidiged (nouveau GUID) et
/// seulement alors marque l'acte (GUID et MD5 neufs, ACTDP_EDI_INFOGREFFE_Etat_GEIDE « 1 », ACTDP_INPI_ETAT « 1 », image a transferer,
/// date d'archivage, code et motif de rejet effaces) : sans le nouveau fichier archive, marquer l'acte renverrait a Infogreffe le meme
/// PDF, de la meme empreinte, qu'il a rejete. RIG v2 le fait dans le poste, sans file d'attente qu'un service reprendrait ; la V3
/// n'appelle pas Vidiged. Les autres gestes de la V2 n'ecrivent pas : le bordereau de numerisation est une edition creee puis effacee
/// aussitot affichee (l. 271-293) ; l'export est un fichier du poste.
/// « VGED » (le menu de la ligne, tsmiVged « VGED », OPE_REJETS_BILANS.Designer.cs:190 ; EnvoyerVersVged, l. 229-235) : la V2 ouvre le
/// processus VGED sur le DEPOT du bilan, d'un bilan qui a son dossier (garde SelectedIdDossierRcs > 0, l. 231) ; rien n'est ecrit. La V3
/// ouvre l'onglet « Dossier RCS » (PROC_VDOSSIER, la GED du dossier : LecteurDossierRcs.cs, ses « Documents ») sur la FICHE du dossier du
/// depot (« D-<id> »), lue sans recherche comme la V2 ouvre l'objet (ResultatGeste.Ouvrir, lot 19 du plan-0b5d53ce, 04/12/2026). Controles
/// 1 et 2 ci-dessus.
/// Traces : famille « dossier » ; « a ouvert », le depot a corriger (XDCA) ou le dossier (VGED).
/// </summary>
internal sealed class EcrivainBilansRejetes : IEcrivainEcran
{
    public string Procedure => "PROC_REJETS_BILANS";
    public string Ecran => "Bilans en rejet";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste du descripteur, au mot pres (son bouton Valider : proc_rejets_bilans.md:208).</summary>
    internal const string EnvoyerXdca = "Envoyer vers XDCA";

    /// <summary>Le geste du menu de la ligne (tsmiVged, OPE_REJETS_BILANS.Designer.cs:190), au mot pres.</summary>
    internal const string Vged = "VGED";

    internal const string AucunBilan = "Aucun bilan coché : rien n'est envoyé vers XDCA.";
    internal const string UnSeulBilan = "Un seul bilan à la fois : RIG v2 envoie vers XDCA le bilan sélectionné dans sa grille, à sélection unique.";
    internal const string AucunBilanVged = "Aucun bilan coché : aucune GED n'est ouverte.";
    internal const string UnSeulBilanVged = "Un seul bilan à la fois : RIG v2 ouvre la GED du bilan sélectionné dans sa grille, à sélection unique.";

    // Le bilan coche, s'il est encore un bilan en rejet (un acte depose d'un exercice, a un code de rejet : LecteurBilansRejetes) : son
    // depot et son dossier.
    private const string Bilan = $"""
        SELECT TOP (1) s.Id AS IdDossier, s.NumeroGestion, p.NumeroDepot AS DPTRC_NUM_DEPOT, p.Id AS IdDepot,
               CASE WHEN EXISTS (SELECT 1 FROM rcs.ActeDepose AS t WHERE t.IdDepot = p.Id AND ISNULL(t.EtatInpi, '') NOT IN ('', '0', '1')) THEN 1 ELSE 0 END AS Partie
        FROM rcs.ActeDepose AS ad
        JOIN rcs.Depot AS p ON p.Id = ad.IdDepot
        JOIN rcs.Exercice AS x ON x.Id = p.IdExercice
        JOIN rcs.Action AS a ON a.IdDepot = p.Id
        JOIN rcs.Dossier AS s ON s.Id = a.IdDossier
        WHERE ad.Id = @id AND ad.CodeRejetBilan IN ({LecteurBilansRejetes.CodesRejet})
        ORDER BY a.Id
        """;

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is not (EnvoyerXdca or Vged)) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        // 1. Un bilan, un seul.
        var vged = geste.Demande.Nom == Vged;
        if (ids.Length == 0) return IssueGeste.Refuser(vged ? AucunBilanVged : AucunBilan);
        if (ids.Length > 1) return IssueGeste.Refuser(vged ? UnSeulBilanVged : UnSeulBilan);
        // 2. Encore dans la liste : sinon la ligne cochee passe en rouge avec son motif (IssueGeste.Ligne, exigence 3 du plan-0b5d53ce).
        var refusLigne = IssueGeste.Ligne(ids[0], $"Le bilan {ids[0]} n'est plus en rejet dans la base du greffe : relisez la liste.");
        if (!int.TryParse(ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var idActe)) return IssueGeste.Refuser(refusLigne);
        int idDepot, idDossier;
        string numeroGestion, depot, groupe;
        await using (var r = await geste.LireAsync(Bilan, ct, new SqlParameter("@id", idActe)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(refusLigne);
            idDepot = Convert.ToInt32(r["IdDepot"], CultureInfo.InvariantCulture);
            idDossier = Convert.ToInt32(r["IdDossier"], CultureInfo.InvariantCulture);
            numeroGestion = FormeLigne.Texte(r, "NumeroGestion");
            depot = FormeLigne.Texte(r, "DPTRC_NUM_DEPOT");
            groupe = Convert.ToInt32(r["Partie"], CultureInfo.InvariantCulture) == 1 ? LecteurCorrectionDepot.DejaPartie : LecteurCorrectionDepot.AucunEnvoi;
        }
        // VGED (EnvoyerVersVged, l. 229-235) : la GED du depot, rien d'ecrit.
        var nomDossier = FormeLigne.NumeroGestion(numeroGestion);
        if (vged)
            return IssueGeste.OuvrirEcran($"GED du dépôt {depot} ouverte dans l'onglet « Dossier RCS », sur le dossier {nomDossier} : le bilan y est rangé.",
                [idActe.ToString(CultureInfo.InvariantCulture)],
                new OuvertureEcran(EcrivainActesWebNonTransmis.EcranGed, LecteurDossierRcs.GroupeDossier,
                    $"D-{idDossier.ToString(CultureInfo.InvariantCulture)}", $"Dossier {nomDossier}"),
                new TraceGeste("dossier", $"la GED du bilan du dépôt {depot} (dossier {nomDossier})",
                    idDossier.ToString(CultureInfo.InvariantCulture), "a ouvert", null,
                    new Dictionary<string, string> { ["Écran ouvert"] = "Dossier RCS", ["Dossier"] = nomDossier }));
        return IssueGeste.OuvrirEcran($"Dépôt {depot} ouvert dans « Correction d'un dépôt de comptes » : la demande XDCA est créée à l'enregistrement.",
            [idActe.ToString(CultureInfo.InvariantCulture)],
            new OuvertureEcran("PROC_XDCA", groupe, idDepot.ToString(CultureInfo.InvariantCulture), $"Dépôt {depot}"),
            new TraceGeste("dossier", $"le bilan du dépôt {depot} (dossier {nomDossier})", idDossier.ToString(CultureInfo.InvariantCulture), "a ouvert", null,
                new Dictionary<string, string> { ["Écran ouvert"] = "Correction d'un dépôt de comptes", ["Dépôt"] = depot }));
    }
}
