using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Contrôle des scans » (PROC_CONTROLE_VIDIGED, écran fait main web/src/ecrans/EcranControleVidiged.tsx) : « Traiter » → « Reprendre de
/// zéro » de RIG v2, pour la part qui écrit dans les tables reprises (commun.CONTROLE_VIDIGED, commun.CONTROLE_VIDIGED_EN_COURS), dans la
/// transaction et le journal des gestes du socle (GesteFaitMain, route RoutesControleVidiged.Gestes). La lecture :
/// LectureControleVidiged.cs. Lot 5 du plan « Copie de dev de RIG v3 enrichie » (29/11/2026).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_CONTROLE_VIDIGED\PROC) :
///   - OPE_CRITERES.cs, Toolbar_ButtonClick (:194-217) : « Traiter » demande « Poursuivre le traitement en cours [Yes], Reprendre de zéro
///     [No], Annuler [Cancel] » ; [No] appelle OPE_RESULTATS.Relancer ;
///   - OPE_RESULTATS.cs, Relancer (:361-373) puis CleanControleVidiged (:375-388) : pour chaque greffe coché et chaque base cochée,
///     ControleVidigedBD.DeleteBaseData -- « DELETE FROM CONTROLE_VIDIGED WHERE CTRVD_GREFFE = g AND CTRVD_TYPE = b AND CTRVD_INFO IS
///     NULL » si « Obsolète uniquement », « … IS NOT NULL » sinon (ControleVidigedBD.cs:310-318) -- et ControleVidigedEnCoursBD.DeleteBaseData
///     -- « DELETE FROM CONTROLE_VIDIGED_EN_COURS WHERE CTRVE_GREFFE = g AND CTRVE_TYPE = b », b suivi de « Obsolete » pour un traitement
///     des obsolètes (ControleVidigedEnCoursBD.cs:41-49) ; enfin Poursuivre (:114).
///   - Sans greffe ni base cochés, RIG v2 ne traite rien (CriteresData.IsValide :38-44) : la V3 refuse.
/// NON REPRIS (nommés, le geste le dit) : POURSUIVRE, le contrôle lui-même -- il lit les bases VidiGED du greffe (DOCUMENT, FORMAT_DOCUMENT,
/// INDEX… : ControleVidigedBD.GetGuidNonObsoleteFromVidiged :130-151, ControleVidigedTraitement.cs) par une connexion VidiGED
/// (RigVidiged.GetVidigedConnexionReadOnly), bases externes absentes de la V3 et de la copie de dev ; c'est lui qui écrit les lignes de
/// CONTROLE_VIDIGED (TraiterUnitaire) et le dernier traitement de CONTROLE_VIDIGED_EN_COURS (SaveDernierTraite :157-172). Et le filtre
/// des dossiers VidiGED déclarés (_isDossierATraiter :318-326, table des bases VidiGED RigVidigedbase, non reprise) : la V3 efface pour
/// chaque greffe et chaque base cochés.
/// TRACE : famille « reglage », « a supprime » (les contrôles effacés, comptés).
/// </summary>
public static class EcritureControleVidiged
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Contrôle des scans";

    /// <summary>Le geste écrit : un geste nommé (Agir) ; tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Agir];

    /// <summary>Ce que le geste ne fait pas, dit à l'agent avec son compte rendu.</summary>
    public const string Poursuivre =
        "Le contrôle lui-même (« Poursuivre ») lit les bases VidiGED du greffe, absentes de la V3 : il n'est pas lancé.";

    /// <summary>« Reprendre de zéro » sur les greffes et les bases cochés.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != RoutesControleVidiged.ReprendreDeZero)
            return IssueGeste.Refuser($"Le contrôle des scans ne connaît pas le geste « {geste.Demande.Nom} » (seul « {RoutesControleVidiged.ReprendreDeZero} » écrit).");
        var v = geste.Demande.Valeurs;
        var greffes = LectureControleVidiged.Liste(v.GetValueOrDefault(ChampsControleVidiged.Greffes)?.Split(','));
        var bases = LectureControleVidiged.Liste(v.GetValueOrDefault(ChampsControleVidiged.Bases)?.Split(','));
        if (greffes.Length == 0 || bases.Length == 0)
            return IssueGeste.Refuser("Cochez au moins un greffe et une base VidiGED : sans eux, RIG v2 ne traite rien.");
        if (bases.FirstOrDefault(b => !LectureControleVidiged.Bases.Contains(b)) is { } inconnue)
            return IssueGeste.Refuser($"« {inconnue} » n'est pas une base que RIG v2 contrôle ({string.Join(", ", LectureControleVidiged.Bases)}).");
        var obsoletes = false;
        if (v.TryGetValue(ChampsControleVidiged.ObsoleteUniquement, out var texte) && !bool.TryParse(texte.Trim(), out obsoletes))
            return IssueGeste.Refuser($"« {ChampsControleVidiged.ObsoleteUniquement} » : True ou False, pas « {texte} ».");

        int controles = 0, enCours = 0;
        foreach (var g in greffes)
        foreach (var b in bases)
        {
            controles += await geste.EcrireAsync(
                $"DELETE FROM commun.CONTROLE_VIDIGED WHERE CTRVD_GREFFE = @g AND CTRVD_TYPE = @b AND CTRVD_INFO IS {(obsoletes ? "" : "NOT ")}NULL", ct,
                new SqlParameter("@g", SqlDbType.NVarChar, 16) { Value = g }, new SqlParameter("@b", SqlDbType.NVarChar, 100) { Value = b });
            enCours += await geste.EcrireAsync("DELETE FROM commun.CONTROLE_VIDIGED_EN_COURS WHERE CTRVE_GREFFE = @g AND CTRVE_TYPE = @t", ct,
                new SqlParameter("@g", SqlDbType.NVarChar, 16) { Value = g },
                new SqlParameter("@t", SqlDbType.NVarChar, 100) { Value = b + (obsoletes ? "Obsolete" : "") });
        }
        var portee = $"{string.Join(", ", greffes)} / {string.Join(", ", bases)}{(obsoletes ? " (obsolètes)" : "")}";
        return IssueGeste.Ecrit($"Reprise de zéro : {controles} contrôle(s) et {enCours} traitement(s) en cours effacés ({portee}). {Poursuivre}", [],
            new TraceGeste("reglage", $"le contrôle VidiGED {portee}", null, "a supprime",
                new Dictionary<string, int> { ["controles"] = controles, ["enCours"] = enCours }, null));
    }
}
