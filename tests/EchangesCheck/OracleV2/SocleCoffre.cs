using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using RIG.EDI.EdiAJMJ;

// La plomberie de RIG v2 dont AjmjDocumentGreffe.cs a besoin : reglages, dossiers de travail, zip, et la base EDI, qui range ici le fichier recu dans un dossier.
// OracleCoffre.exe <adresse> <coffre> <NonLus|Verif> <du> <au> <dossier> [documents deja connus, separes par des virgules]
internal static class Programme {
	internal static string Adresse, Coffre, Dossier;
	internal static HashSet<string> Connus = new HashSet<string>();

	private static int Main(string[] a) {
		(Adresse, Coffre, Dossier) = (a[0], a[1], a[5]);
		if (a.Length > 6) Connus = new HashSet<string>(a[6].Split(','));
		var (du, au) = (DateTime.Parse(a[3]), DateTime.Parse(a[4]));
		var edi = new RIG.EDI.EdiEntrant();
		try {
			// Le corps des deux EDI : AjmjWSInfogNonLuEdiEntrant.TraiterFichier et AjmjWSInfogVerifEdiEntrant.TraiterFichier.
			if (a[2] == "NonLus") Console.WriteLine(AjmjDocumentGreffe.FichierATraiter(edi, "3801", eTypeRechercheDocument.DocumentsNonLus, du, au, null));
			else foreach (var affaire in AjmjDocumentGreffe.FichierATraiterNonPresentDansRIG("3801", du, au))
				Console.WriteLine(affaire + " " + AjmjDocumentGreffe.FichierATraiter(edi, "3801", eTypeRechercheDocument.TousLesDocuments, du, au, affaire));
			return 0;
		} catch (Exception e) { Console.WriteLine(e.GetType().Name + " " + e.Message); return 2; }
	}
}

namespace RIG {
	public enum eLogLevel { eLog2Info, eLog3Erreur }

	public static class Common {
		public class Resolveur { public void addPath(string chemin) { } }
		public static readonly Resolveur RigResolver = new Resolveur();
		public static string CodeGreffeEdi = "3801";
		public static void LogWrite(eLogLevel niveau, string classe, string methode, string message) { }
		public static string GetTmpPath() => Directory.CreateDirectory(Path.Combine(Programme.Dossier, "tmp", Guid.NewGuid().ToString("N"))).FullName;
		public static string GetTmpFileInPath(string extension, string dossier, string nom) => Path.Combine(dossier, nom + extension);
	}

	public static class RigGreffe { public const string CodeGreffeDevEdiGreffe = "dev"; }

	public class Champ<T> { public T Valeur; public override string ToString() => Valeur?.ToString(); }
}

namespace RIG.SQL {
	public class RigParametre {
		public Champ<string> PARAM_VALEUR_STRING = new Champ<string>();
		public static RigParametre GetRigParametre(string nom, string b, string greffe, string d)
			=> new RigParametre { PARAM_VALEUR_STRING = { Valeur = nom == "URL_ACCES_COFFRE_WS" ? Programme.Adresse : nom == "GREFFE_NOM_COFFRE_WS" ? Programme.Coffre : throw new ArgumentException(nom) } };
	}
}

namespace RIG.TOOLS { internal static class Vide { } }

namespace RIG.METIER.JUDICIAIRE {
	public class DematCfecAjmj { public static DematCfecAjmj GetDematCfecAjmjByIdDoc(string id, string greffe) => Programme.Connus.Contains(id) ? new DematCfecAjmj() : null; }
}

namespace RIG.EDI {
	public enum FichierEntrantEtat { TraitementSucces = 2 }

	public class FichierEntrant {
		public Champ<int> FICENT_ETAT = new Champ<int>();
		public Champ<DateTime> FICENT_DATE_TRAITEMENT = new Champ<DateTime>();
		public void Sauve() { }
		public static List<FichierEntrant> GetFichiersEntrants(string nom, string code) => new List<FichierEntrant>();
	}

	public class EdiEntrant {
		public Champ<string> EDIENT_CODE_EDI = new Champ<string> { Valeur = "AJMJ_WSINFOG" };
		private static int rang;
		public static EdiEntrant GetEdiEntrantGenerique(string code) => new EdiEntrant { EDIENT_CODE_EDI = { Valeur = code } };
		public bool RecevoirFichier(string fichier, string origine, string cible) {
			if (EDIENT_CODE_EDI.Valeur == "AJMJ") File.Copy(fichier, Path.Combine(Programme.Dossier, ++rang + "-" + Path.GetFileName(fichier)));
			return true;
		}
	}
}

namespace RIG.EDI.EdiAJMJ {
	public static class ConstanteAJMJ { public const string CODE_EDI_AJMJ = "AJMJ", NOM_FICHIER_XML_REPONSE_WS = "infoWebService.xml"; }
}

namespace AmiArchives {
	public class AmiArchive : IDisposable {
		private readonly string zip;
		public AmiArchive(string zip, string dossier) { this.zip = zip; }
		public void InsertFile(string fichier) { using (var a = ZipFile.Open(zip, ZipArchiveMode.Update)) a.CreateEntryFromFile(fichier, Path.GetFileName(fichier)); }
		public void MakeArchive() { }
		public void Dispose() { }
	}
}
