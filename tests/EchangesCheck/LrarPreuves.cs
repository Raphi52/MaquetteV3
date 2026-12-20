using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;
using System.Text;

internal static partial class BancLrar
{
    private const string Preuve = "POSTE_PREUVE_DEPOT";

    // Le fichier V2 contient aussi le dézippeur du centre et les services GAGI et VidiGED.
    // Compiler les méthodes de réception originales, sans ces services. Un déplacement
    // de signature échoue explicitement, aucune décision n'est réécrite dans le témoin.
    private static void ExtraireReception(string sourcesV2, string sortie)
    {
        var source = File.ReadAllText(Path.Combine(sourcesV2, @"Edi\DLL\EdiMetier\EdiPlieuse\CmdPlieuseRetourLaPostePreuveDepotEtAREntrant.cs"));
        string Entre(string debut, string fin)
        {
            int a = source.IndexOf(debut, StringComparison.Ordinal);
            int b = a < 0 ? -1 : source.IndexOf(fin, a + debut.Length, StringComparison.Ordinal);
            if (a < 0 || b < 0) throw new InvalidDataException("Source de réception V2 non reconnue : " + debut);
            return source[a..b];
        }
        Directory.CreateDirectory(sortie);
        File.WriteAllText(Path.Combine(sortie, "ReceptionV2.g.cs"), """
            using System;
            using System.IO;
            using System.Linq;
            using System.Collections.Generic;
            using RIG.METIER;
            using RIG.EDI;
            using RIG.SQL;
            using RIG.TOOLS;
            using RigPlieuse;
            namespace EdiPlieuse {
            partial class ReceptionV2 {
            """ +
            Entre("private const string ACCUSE_RECEPTION", "// Root") +
            Entre("public int IntegrerRig()", "private bool _IntegrerEnveloppeAvisReceptionRCS(") +
            Entre("private void _SetErreurFlux(FluxEntrant", "private void _SetErreurFlux(FluxSortant") +
            Entre("private bool _IntegrerEnveloppeAvisReception(", "private bool _InsertionVidiged(") +
            Entre("private static void _SetFluxSucces(", "private bool _IntegrerEnveloppePreuveDepot(") +
            "\n} }");
    }

    private static async Task PreuvesAsync(Monde v2, Monde v3, string exe, string[] arguments, Action<bool, string> exiger)
    {
        await using var commune = new SqlConnection(v3.Edi);
        await using var greffe = new SqlConnection(v3.BaseG1);
        await using var centre = await RetoursLrar.OuvrirPlieuseAsync(v3.Commun, default);
        await commune.OpenAsync();
        await greffe.OpenAsync();
        var pdf = Pdf();
        var id = await AjouterAsync(commune, 1001, "PreuveDepot", pdf);
        var bilan = await RetoursLrar.PasserAsync(centre, commune, greffe, G1, DateTime.Today.AddDays(1), () => DateTime.Now, default);
        exiger(await Scalaire(v3.Edi, "SELECT Etat FROM edi.FluxEntrant WHERE Id=@id", ("@id", id)) is 2
            && await Scalaire(v3.BaseG1, "SELECT COUNT(*) FROM edi.PieceLrar WHERE IdFlux=@id AND IdEnveloppe=1001 AND Contenu=@pdf", ("@id", id), ("@pdf", pdf)) is 1,
            "LRAR : la passe planifiée intègre POSTE_PREUVE_DEPOT du pli EDT0000001001 et conserve le PDF " + string.Join(" / ", bilan.Erreurs));
    }

    private static byte[] Pdf()
    {
        using var pdf = new PdfSharp.Pdf.PdfDocument();
        pdf.AddPage();
        using var sortie = new MemoryStream();
        pdf.Save(sortie, false);
        return sortie.ToArray();
    }

    private static async Task<int> AjouterAsync(SqlConnection cn, int env, string type, byte[]? pdf)
    {
        var reference = $"IdEnveloppe={env};Greffe={G1};Json={env}.json;TypeFichier={type}";
        var lettre = $"{{\"compInfo1\":\"E{env:D10}\"}}";
        var json = type == "PreuveDepot" ? $"{{\"letter\":{lettre}}}" : $"{{\"ackReceipt\":[{{\"letter\":{lettre}}}]}}";
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        var id = await FluxEntrants.InscrireFluxAsync(cn, tx, Preuve, G1, "TXT", 1, Encoding.UTF8.GetBytes(json), env, reference, null, DateTime.Now, default);
        if (pdf != null) await FluxEntrants.AjouterPieceAsync(cn, tx, id, $"{env}.pdf", "PDF", null, pdf, DateTime.Now, default);
        await tx.CommitAsync();
        return id;
    }
}
