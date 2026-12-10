using System.Diagnostics;
using System.IO;
using System.Text;

namespace RigV3Desktop.Pont;

/// <summary>Les noms des sources TWAIN de ce poste (<paramref name="Noms"/>), ou pourquoi ils ne se lisent pas (<paramref name="Echec"/>).</summary>
public sealed record LectureSourcesTwain(string[] Noms, string? Echec);

/// <summary>
/// Les NOMS que les pilotes TWAIN de ce poste donnent a leurs sources (« DR-S150 JU410922:172.20.6.218 »), lus comme la numerisation
/// de RIG v2 les lit (PROC_NUM\ETP_SCANNER_\OPE_SCANNER.cs, _gestionTwain.ScannerListe) : c'est sous ce nom exact que RIG v2 declare un
/// scanner dans SCANNER, puis le reconnait (« SCANR_NOM.Trim() == nom »). Le nom porte le numero de serie de l'appareil, que seul son
/// pilote connait : l'ecran ne peut pas le deviner (demande du 10/12/2026, « Déclarer à RIG » d'un scanner).
///
/// Un pilote TWAIN ne se charge que dans un processus 32 bits (note du Brain « Greffes : tous les scanners sont en reseau ») : la
/// liste est lue par le PowerShell 32 bits de Windows (SysWOW64), qui appelle le gestionnaire de sources TWAIN -- TWAINDSM.dll s'il est
/// installe (TWAIN 2, present sur rigappdevmoteur le 10/12/2026), sinon twain_32.dll de Windows -- : ouvrir le gestionnaire
/// (MSG_OPENDSM), parcourir les identites des sources (DAT_IDENTITY, MSG_GETFIRST puis MSG_GETNEXT), le refermer. Rien n'est numerise
/// et aucune source n'est ouverte. Chaque nom revient en base 64 (UTF-8) sur sa ligne : la console 32 bits n'a pas a garder les accents.
/// </summary>
public static class SourcesTwain
{
    /// <summary>Le temps laisse a la lecture (chaque pilote se charge une fois).</summary>
    public static readonly TimeSpan Delai = TimeSpan.FromSeconds(30);

    /// <summary>Le PowerShell 32 bits de Windows.</summary>
    public static string PowerShell32
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), @"WindowsPowerShell\v1.0\powershell.exe");

    public const string PrefixeSource = "SOURCE:", PrefixeEchec = "ECHEC:";

    /// <summary>Le script : TW_IDENTITY de la specification TWAIN (alignement 2, chaines de 34 octets), joue en 32 bits.</summary>
    public static string Script() => """
        $ErrorActionPreference = 'Stop'
        function Dire([string] $prefixe, [string] $texte) { [Console]::Out.WriteLine($prefixe + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($texte))) }
        try {
          if ([IntPtr]::Size -ne 4) { throw 'Ce PowerShell n''est pas en 32 bits.' }
          Add-Type -AssemblyName System.Windows.Forms
          Add-Type -TypeDefinition @'
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.Runtime.InteropServices;
        public static class RigSourcesTwain {
          [StructLayout(LayoutKind.Sequential, Pack = 2, CharSet = CharSet.Ansi)]
          public struct Version { public ushort Majeur, Mineur, Langue, Pays; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 34)] public string Info; }
          [StructLayout(LayoutKind.Sequential, Pack = 2, CharSet = CharSet.Ansi)]
          public class Identite {
            public uint Id; public Version Version; public ushort ProtocoleMajeur, ProtocoleMineur; public uint Groupes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 34)] public string Fabricant;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 34)] public string Famille;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 34)] public string Produit;
          }
          [DllImport("TWAINDSM.dll", EntryPoint = "DSM_Entry")] static extern ushort Dsm2Parent([In, Out] Identite o, IntPtr d, uint dg, ushort dat, ushort msg, ref IntPtr h);
          [DllImport("TWAINDSM.dll", EntryPoint = "DSM_Entry")] static extern ushort Dsm2Source([In, Out] Identite o, IntPtr d, uint dg, ushort dat, ushort msg, [In, Out] Identite s);
          [DllImport("twain_32.dll", EntryPoint = "DSM_Entry")] static extern ushort Dsm1Parent([In, Out] Identite o, IntPtr d, uint dg, ushort dat, ushort msg, ref IntPtr h);
          [DllImport("twain_32.dll", EntryPoint = "DSM_Entry")] static extern ushort Dsm1Source([In, Out] Identite o, IntPtr d, uint dg, ushort dat, ushort msg, [In, Out] Identite s);
          const uint DG_CONTROL = 1; const ushort DAT_IDENTITY = 3, DAT_PARENT = 4;
          const ushort MSG_GETFIRST = 4, MSG_GETNEXT = 5, MSG_OPENDSM = 0x301, MSG_CLOSEDSM = 0x302;
          public static List<string> Lire(IntPtr fenetre) {
            bool v2 = File.Exists(Path.Combine(Environment.SystemDirectory, "TWAINDSM.dll"));
            Identite app = new Identite();
            app.Version.Majeur = 1; app.Version.Info = "RigV3"; app.ProtocoleMajeur = 1; app.ProtocoleMineur = 9; app.Groupes = 3;
            app.Fabricant = "Amitel"; app.Famille = "RIG"; app.Produit = "RigV3 Parametres";
            IntPtr h = fenetre;
            ushort rc = v2 ? Dsm2Parent(app, IntPtr.Zero, DG_CONTROL, DAT_PARENT, MSG_OPENDSM, ref h) : Dsm1Parent(app, IntPtr.Zero, DG_CONTROL, DAT_PARENT, MSG_OPENDSM, ref h);
            if (rc != 0) throw new InvalidOperationException("le gestionnaire TWAIN (" + (v2 ? "TWAINDSM.dll" : "twain_32.dll") + ") refuse de s'ouvrir (code " + rc + ").");
            List<string> noms = new List<string>();
            try {
              ushort msg = MSG_GETFIRST;
              while (true) {
                Identite s = new Identite();
                rc = v2 ? Dsm2Source(app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, msg, s) : Dsm1Source(app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, msg, s);
                if (rc != 0) break; // TWRC_ENDOFLIST (7) : la fin ; TWRC_FAILURE sur MSG_GETFIRST : aucune source
                if (!string.IsNullOrEmpty(s.Produit)) noms.Add(s.Produit);
                msg = MSG_GETNEXT;
              }
            } finally {
              if (v2) Dsm2Parent(app, IntPtr.Zero, DG_CONTROL, DAT_PARENT, MSG_CLOSEDSM, ref h); else Dsm1Parent(app, IntPtr.Zero, DG_CONTROL, DAT_PARENT, MSG_CLOSEDSM, ref h);
            }
            return noms;
          }
        }
        '@
          $fenetre = New-Object System.Windows.Forms.Form
          try { foreach ($nom in [RigSourcesTwain]::Lire($fenetre.Handle)) { Dire 'SOURCE:' $nom } } finally { $fenetre.Dispose() }
          exit 0
        } catch {
          Dire 'ECHEC:' $_.Exception.Message
          exit 1
        }
        """;

    /// <summary>Ce que la sortie du script dit : les noms, ou l'echec (le sien, sinon le code de sortie).</summary>
    public static LectureSourcesTwain Analyser(string sortie, int code)
    {
        string Lire(string ligne, string prefixe)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(ligne[prefixe.Length..].Trim())); }
            catch (FormatException) { return ""; }
        }
        var lignes = (sortie ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var noms = lignes.Where(l => l.StartsWith(PrefixeSource, StringComparison.Ordinal)).Select(l => Lire(l, PrefixeSource).Trim())
                         .Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var echec = lignes.Where(l => l.StartsWith(PrefixeEchec, StringComparison.Ordinal)).Select(l => Lire(l, PrefixeEchec)).FirstOrDefault();
        return echec is not null ? new([], $"les pilotes TWAIN de ce poste ne se lisent pas : {echec}")
            : code != 0 ? new([], $"les pilotes TWAIN de ce poste ne se lisent pas (code {code}).")
            : new(noms, null);
    }

    /// <summary>Le nom de la source qui mene a <paramref name="adresse"/> (l'adresse lue dans le nom, comme pour un scanner du greffe).</summary>
    public static string? NomPour(string adresse, IEnumerable<string> noms)
        => noms.FirstOrDefault(n => ScannersDuPoste.AdresseDe(n) == adresse);

    /// <summary>Lit les noms par le PowerShell 32 bits, fenetre cachee, au plus <see cref="Delai"/>.</summary>
    public static async Task<LectureSourcesTwain> LireAsync(CancellationToken ct)
    {
        if (!File.Exists(PowerShell32)) return new([], $"le PowerShell 32 bits de Windows est absent ({PowerShell32}).");
        var info = new ProcessStartInfo(PowerShell32,
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(Script())))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var processus = Process.Start(info);
        if (processus is null) return new([], "Windows n'a pas lancé le PowerShell 32 bits.");
        var sortie = processus.StandardOutput.ReadToEndAsync(ct);
        _ = processus.StandardError.ReadToEndAsync(ct);
        using var borne = CancellationTokenSource.CreateLinkedTokenSource(ct);
        borne.CancelAfter(Delai);
        try { await processus.WaitForExitAsync(borne.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            try { processus.Kill(); } catch (InvalidOperationException) { }
            return new([], $"les pilotes TWAIN de ce poste n'ont pas répondu en {Delai.TotalSeconds:0} secondes.");
        }
        return Analyser(await sortie, processus.ExitCode);
    }
}
