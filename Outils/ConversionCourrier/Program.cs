using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using AmiAspose;
using Aspose.Words;
using Aspose.Words.Drawing;
using Aspose.Words.Loading;

// ServiceWordRPC/FileTraitementThread.cs:163-171. Conversion locale de la fusion
// V3 uniquement. Aucune file de messages, aucun serveur, aucune ouverture de Word.
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            const string dossier = @"C:\RIG\Bin Dot Net Gac";
            // L'exécutable est livré sans les bibliothèques du poste. La résolution
            // des deux références fortes se fait dans leur répertoire d'installation.
            AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
            {
                var nom = new AssemblyName(request.Name);
                if (nom.Name != "Aspose.Words" && nom.Name != "AmiAspose") return null;
                var chemin = Path.Combine(dossier, nom.Name + ".dll");
                return AssemblyName.GetAssemblyName(chemin).FullName == nom.FullName ? Assembly.LoadFrom(chemin) : null;
            };
            if (args.Length != 1 || (args[0] != "doc" && args[0] != "pdf")) return 2;
            Convertir(args[0] == "pdf");
            return 0;
        }
        catch (Exception e)
        {
            var cause = e.GetBaseException();
            Console.Error.WriteLine(cause is FileNotFoundException f && f.FileName != null
                ? "Bibliothèque manquante : " + Path.GetFileName(f.FileName).Split(',')[0] : cause.GetType().Name);
            return 1;
        }
    }

    private sealed class RessourcesInternes : IResourceLoadingCallback
    {
        public ResourceLoadingAction ResourceLoading(ResourceLoadingArgs args)
            => ResourceLoadingAction.Skip;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Convertir(bool pdf)
    {
        using (var fusion = new MemoryStream())
        {
            Console.OpenStandardInput().CopyTo(fusion);
            fusion.Position = 0;
            var options = new LoadOptions
            {
                LoadFormat = pdf ? LoadFormat.Doc : LoadFormat.Docx,
                ResourceLoadingCallback = new RessourcesInternes()
            };
            // Le composant du poste initialise la licence avant la première lecture.
            var convertisseur = new AmiAsposeWord();
            var document = new Document(fusion, options);
            if (!pdf) FinaliserFusion(document);
            convertisseur.DocWord = document;
            var sortie = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + (pdf ? ".pdf" : ".doc"));
            try
            {
                // fix-ok: l'export Word de 4427122 décalait 58 positions sur 1 795.
                // ServiceWordRPC, FileTraitementThread.cs:150-155 rouvre le DOC puis
                // appelle SavePDF. Avec ce moteur, 1 724 positions sur 1 724 coïncident.
                if (!(pdf ? convertisseur.SavePDF(sortie) : convertisseur.SaveDoc(sortie))) throw new InvalidDataException();
                using (var doc = File.OpenRead(sortie)) doc.CopyTo(Console.OpenStandardOutput());
            }
            finally { File.Delete(sortie); }
        }
    }

    private static void FinaliserFusion(Document document)
    {
        // 3801_JLRAR, @font-face : panose-1:5 0 0 0 0 0 0 0 0 0, mso-font-charset:2.
        // Word 16 perd la famille symbole à l'import HTML sans la police locale.
        // Le DOC Word 2010 encode ses octets dans la zone privée U+F000.
        const string police = "Code 128 amitel";
        var codes = document.GetChildNodes(NodeType.Run, true).Cast<Run>()
            .Where(r => r.Font.Name == police).ToArray();
        if (codes.Length != 0)
        {
            document.FontInfos[police].Panose = new byte[] { 5, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
            foreach (var run in codes)
                run.Text = new string(run.Text.Select(c => c <= 255 ? (char)(0xf000 + c) : c).ToArray());
        }
        // Depuis le 23/12/2026 la V3 dessine le code (CodeBarre128.DansHtml) : l'imprimé se reconnaît au texte de remplacement de l'image.
        if (codes.Length != 0 || document.GetChildNodes(NodeType.Shape, true).Cast<Shape>().Any(s => s.AlternativeText == police))
        {
            // 4435276 : six fins de cellule vides restaient en 12 points au lieu
            // du corps du modèle (9,96 points dans le PDF Word du DOC témoin).
            foreach (Paragraph p in document.GetChildNodes(NodeType.Paragraph, true))
                if (p.ParentNode.NodeType == NodeType.Cell && !p.HasChildNodes)
                    p.ParagraphBreakFont.Size = document.Styles.DefaultFont.Size;
        }

        // FileTraitementThread.SauveDocX:333 et AmiOffice2010/Word.cs:970.
        // Les deux remplacements ^p -> ^l -> ^p agissent aussi sur la marque
        // finale à chaque passe. Les cadres d'en-tête sont absents de Range.ShapeRange.
        foreach (Shape cadre in document.GetChildNodes(NodeType.Shape, true))
        {
            if (cadre.ShapeType != ShapeType.TextBox || cadre.LastParagraph == null) continue;
            foreach (var original in cadre.GetChildNodes(NodeType.Run, true).Cast<Run>().ToArray())
            {
                var run = original;
                var lignes = run.Text.Split('\v');
                if (lignes.Length < 2) continue;
                var p = run.ParentParagraph;
                run.Text = lignes[0];
                foreach (var ligne in lignes.Skip(1))
                {
                    var suite = (Paragraph)p.Clone(false);
                    p.ParagraphBreakFont.Size = run.Font.Size;
                    p.ParagraphBreakFont.Name = run.Font.Name;
                    var texte = (Run)run.Clone(true);
                    texte.Text = ligne;
                    suite.AppendChild(texte);
                    while (run.NextSibling != null) suite.AppendChild(run.NextSibling);
                    p.ParentNode.InsertAfter(suite, p);
                    p = suite;
                    run = texte;
                }
            }
            cadre.AppendChild(cadre.LastParagraph.Clone(false));
            cadre.AppendChild(cadre.LastParagraph.Clone(false));
        }
    }
}
