// Appel : OracleKbisEcarts <dossier>. Pour chaque paire <n>.avant.xml, <n>.apres.xml du dossier, ecrit <n>.v2.txt : le KBIS_XML_DIFF de RIG v2, ou « !! » et l'exception ou il s'arrete.
using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml.Serialization;
using RIG.METIER.KBisXml;

namespace RIG.TOOLS { public enum eLogLevel { eLog1Trace, eLog2Info, eLog3Erreur, eLog9Crash } }

namespace RIG
{
    public static class Common { public static void LogWrite(TOOLS.eLogLevel n, string a, string b, string c, params object[] d) { } public static void LogWrite(Exception e) { } }
}

namespace EdiClassXSD.EdiFluxGenerique
{
    public class type_declarationBeneficiaireEffectif { }
    public class type_beneficiaireEffectif { public type_identificationBeneficiaire identificationBeneficiaire; }
    public class type_identificationBeneficiaire { public string nomDeNaissance, nomUsage, pseudonyme; }
}

namespace RIG.METIER.KBisXml { public interface IDematBe { } }

internal static class Programme
{
    private static void Main(string[] args)
    {
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        var lecteur = new XmlSerializer(typeof(DossierType));
        // GetKbisXmlInfogreffe : le prefixe d'Infogreffe rend au texte garde en base l'espace de noms de ses classes.
        DossierType Lire(string fichier)
        {
            var xml = File.ReadAllText(fichier).Replace("xmlns=", "xmlns:infogreffe=").Replace("<", "<infogreffe:").Replace("<infogreffe:?", "<?").Replace("<infogreffe:/", "</infogreffe:");
            using (var s = new MemoryStream(Encoding.UTF8.GetBytes(xml))) return (DossierType)lecteur.Deserialize(s);
        }
        foreach (var avant in Directory.GetFiles(args[0], "*.avant.xml"))
        {
            string rendu;
            try { rendu = RIG.METIER.KbisXmlTemoin.Diff(Lire(avant.Replace(".avant.", ".apres.")), Lire(avant)); }
            catch (Exception e) { rendu = "!!" + e.GetType().Name + " " + e.StackTrace.Split('\n')[0].Trim(); }
            File.WriteAllText(avant.Replace(".avant.xml", ".v2.txt"), rendu);
        }
    }
}
