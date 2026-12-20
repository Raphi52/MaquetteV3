using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

// INPI_FORMA et INPI_FORMA_MAJ uniquement. Ne pas charger la DLL V2, qui initialise les connexions réelles.
// Compiler les blocs originaux de contrôle, de sélection et de découpage avec un fichier et un greffe en mémoire.
// Les effets SQL sont comparés séparément aux lignes de RIG_DEV, jamais simulés ici.
internal static class ReceptionFormalites
{
    internal static Func<byte[], bool, bool, string, string[]> Compiler(string sources)
    {
        var edi = Path.Combine(sources, @"Edi\DLL\EdiMetier\EdiFluxGenerique");
        var fichier = File.ReadAllText(Path.Combine(edi, @"InpiFormalite\EdiInpiFormalite.cs"));
        var inpi = File.ReadAllText(Path.Combine(edi, "Inpi.cs"));
        var modele = File.ReadAllText(Path.Combine(sources, @"Outils\DLL\RigServiceWeb\InpiForma.cs"));
        var liasse = File.ReadAllText(Path.Combine(edi, "LiasseCfeEdiV2.cs"));
        static string Entre(string source, string debut, string fin)
        {
            int a = source.IndexOf(debut, StringComparison.Ordinal);
            int b = a < 0 ? -1 : source.IndexOf(fin, a + debut.Length, StringComparison.Ordinal);
            if (a < 0 || b < 0) throw new InvalidDataException("Bloc V2 introuvable : " + debut);
            return string.Join("\n", source[a..b].Split('\n').Where(l => !l.TrimStart().StartsWith('#')));
        }
        var arrivee = Entre(liasse, "private static Demande _CreerDemandeArrivee(Affaire aff, LiasseCfe2016", "private static DematLiasseCfe _CreerDematLiasseCfe");
        var programme = $$"""
            using System;
            using System.Collections.Generic;
            using System.ComponentModel;
            using System.Linq;
            using System.IO;
            using System.IO.Compression;
            using System.Xml.Linq;
            using System.Xml.Serialization;
            using ZipEntry = System.IO.Compression.ZipArchiveEntry;
            public class InpiForma {
                {{Entre(modele, "public enum eTypePersonne", "#endregion")}}
                {{Entre(modele, "public static eTypePersonne GetTypePersonne(", "/// <summary>")}}
                public enum eAcquitmentStatus { SUCCESS, ERROR_OTHER, ERROR_PJ }
                public enum eErrorStatut { NONE, ERROR_KO_TECHNIQUE }
                public class FormaliteInpi { public int id; public Formality formality; }
                public class Formality {
                    public string typePersonne, typeFormalite, numNat, liasseNumber, companyName, referenceMandataire;
                    public References references;
                }
                public class References { public string siren, nicSiege, nafSiege, nicEtablissementPrincipal, nafEtablissementPrincipal; }
                public class Attachment { public int id; public string nomDocument, documentExtension, typeDocument; }
            }
            public class EdiEntrant { public bool maj; }
            public enum FichierEntrantEtat { ReceptionSucces=1, TraitementSucces=2 }
            public class FichierEntrant {
                public static bool deja;
                public (int Valeur, int Id) FICENT_ETAT=(2,0);
                public (string Valeur, int Id) FICENT_NOM_FICHIER=("test",0);
                public static List<FichierEntrant> GetFichiersEntrants(string nom) =>
                    deja ? new List<FichierEntrant>{new FichierEntrant()} : new List<FichierEntrant>();
            }
            public enum FichierType { PDF }
            public class ListeParametre : List<string> {
                public void SetParametre(string cle,string valeur) => Add(cle+"="+valeur);
            }
            public class DBString(string s) { public string Left(int n) => s.Substring(0,Math.Min(n,s.Length)); }
            public class Flux {
                public bool erreur;
                public List<string> pieces=new();
                public void SetErreurIntegration(params object[] o) => erreur=true;
            }
            public static class Inpi {
                static bool _IsDca(EdiEntrant e) => false;
                static bool _IsDas(EdiEntrant e) => false;
                static bool IsMaj(EdiEntrant e) => e.maj;
                {{Entre(inpi,"public static string GetFilenameFicent(", "/// <summary>")}}
                static bool ExistLiasseAvecNumeroNational(string n,string g,out string erreur) { erreur=""; return false; }
                static bool CreatePiecejointe(object c, ZipArchive z, ZipEntry e, Flux f,string nom,string type,FichierType t,out string mess) {
                    f.pieces.Add(nom); mess=""; return true;
                }
                static string Verifier(InpiForma.FormaliteInpi formaliteInpiNF, EdiEntrant ediEntrant,
                    List<InpiForma.Attachment> attachments, out string messError) {
                    var codeGreffe="3801"; messError="";
                    InpiForma.eAcquitmentStatus status;
                    InpiForma.eErrorStatut statutError;
                    {{Entre(fichier, "if (formaliteInpiNF.formality.references == null)", "#region Données RBE")}}
                    {{Entre(fichier, "bool isDocSyntheseExists =", "foreach (InpiForma.Attachment attachment in attachments)")}}
                    return "ok";
                }
                public static string[] Jouer(byte[] octets,bool maj,bool deja,string processus) {
                    var ediEntrant=new EdiEntrant {maj=maj};
                    FichierEntrant.deja=deja;
                    using var fichierZip=new ZipArchive(new MemoryStream(octets));
                    T Lire<T>(string nom) {
                        using var s=fichierZip.GetEntry(nom).Open();
                        return (T)new XmlSerializer(typeof(T)).Deserialize(s);
                    }
                    var formaliteInpi=Lire<InpiForma.FormaliteInpi>("formalite_inpi.xml");
                    var formality=Lire<InpiForma.Formality>("formality.xml");
                    var attachments=Lire<List<InpiForma.Attachment>>("pieces_jointes.xml");
                    if (!CheckCreateFicent("3801",ediEntrant,formaliteInpi.id)) return new[]{"doublon"};
                    if (Verifier(new InpiForma.FormaliteInpi{formality=formality},ediEntrant,attachments,out string erreur)!="ok") return new[]{erreur};
                    var ficEntrant=new FichierEntrant();
                    var fluent=new Flux();
                    object cnxEdi=null;
                    string messErrorPj;
                    {{Entre(fichier,"ListeParametre p = new ListeParametre();", "#region Réponse acquittement")}}
                    {{Entre(fichier[fichier.IndexOf("XmlSerializer xmlAttachments",StringComparison.Ordinal)..],
                        "foreach (InpiForma.Attachment attachment in attachments)", "fluent.FLUENT_REFERENCE.Valeur = p.ToString();")}}
                    if(fluent.erreur) return new[]{"incomplet"};
                    using var xml=fichierZip.GetEntry("liasse_norme_fonctionnelle.xml").Open();
                    var x=XElement.Load(xml);
                    var LaLiasseCfe=new {
                        Designation=x.Descendants("M01.1").First().Value,NumLiaison=x.Descendants("C02").First().Value,
                        NumLiaisonAnterieur=x.Descendants("C11").FirstOrDefault()?.Value??"", CodeProcessus=processus
                    };
                    string DmndAnterieur="";
                    bool CrefoManuel=false;
                    {{Entre(arrivee,"string nomTmp", "dmnd = aff.AddDemande")}}
                    {{Entre(arrivee,"string etatDemande", "dmnd.Cloturer(")}}
                    return new[]{GetFilenameFicent("3801",ediEntrant,formaliteInpi.id),string.Join(";",p),
                        string.Join("|",fluent.pieces),dmndNom,etatDemande,x.Element("Destinataire").Value};
                }
            }
            """;
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.")).Select(p => MetadataReference.CreateFromFile(p));
        using var sortie = new MemoryStream();
        var resultat = CSharpCompilation.Create("InpiFormaV2", [CSharpSyntaxTree.ParseText(programme)], refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).Emit(sortie);
        if (!resultat.Success) throw new InvalidDataException(string.Join("\n", resultat.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return Assembly.Load(sortie.ToArray()).GetType("Inpi")!.GetMethod("Jouer")!.CreateDelegate<Func<byte[], bool, bool, string, string[]>>();
    }
}
