// Le programme et le socle d'OracleBris.proj : ce que le code de RIG v2 lit d'une notification BRIS et repond.
//   OracleBris <dossier des cas> <dossier des schemas>
// Chaque cas est un fichier « <n>.<sorte> » : enveloppe (le XML ENFOR), reponse (identifiant, code, motif, un par ligne, puis le reste), ou un type de formalite (la notification).
// Rendu : « <n>.v2 » (les octets d'une enveloppe ou d'une reponse) ou « <n>.txt » (erreur, sous-type, libelle du sous-type, sous-titre, EUID, denomination, puis les lignes de la synthese), separes par U+0001.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Schema;
using AmiAspose.METIER;
using AmiSystem;
using EdiClassXSD.BrisV3.Notif;
using RIG;
using RIG.EDI;
using RIG.EDI.EdiBris;

internal static class ProgrammeBris
{
    internal static string Schemas;

    private static int Main(string[] args)
    {
        try
        {
            // Le service EDI de RIG v2 tourne sur un poste francais.
            Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Schemas = args[1];
            foreach (var fichier in Directory.GetFiles(args[0]).Where(f => !f.EndsWith(".txt") && !f.EndsWith(".v2")))
            {
                var ou = Path.Combine(args[0], Path.GetFileNameWithoutExtension(fichier));
                var sorte = Path.GetExtension(fichier).Substring(1);
                if (sorte == "enveloppe")
                {
                    var recu = new BrisEnfor(new EdiEntrant(), new MemoryStream(File.ReadAllBytes(fichier)), out var _);
                    var flux = new FluxEntrant();
                    recu.SaveXml(null, flux, out var refus);
                    File.WriteAllBytes(ou + ".v2", flux.Octets);
                    Ecrire(ou, refus, recu.TypeFormalite.GetDescription(), recu.TypePieceJointe.ToString());
                }
                else if (sorte == "reponse")
                {
                    var t = File.ReadAllText(fichier).Split(new[] { '\n' }, 3);
                    var reponse = new BrisRefor(new EdiSortant(), "", "");
                    reponse.AddFormalite(t[0], t[1], t[2]);
                    var flux = new FluxSortant();
                    reponse.SaveXml(flux, null, out var refus);
                    File.WriteAllBytes(ou + ".v2", flux.Octets);
                    Ecrire(ou, refus);
                }
                else Ecrire(ou, Notification(sorte, File.ReadAllBytes(fichier)));
            }
            return 0;
        }
        catch (Exception e) { Console.WriteLine("ECHEC du temoin V2 : " + e); return 1; }
    }

    private static void Ecrire(string ou, params string[] valeurs) => File.WriteAllText(ou + ".txt", string.Join("\u0001", valeurs));

    private static string[] Notification(string type, byte[] octets)
    {
        var flux = new FluxEntrant();
        string refus;
        // EdiBrisEdiEntrant.IntegrerRig lit les trois premieres versions ainsi : la premiere societe, puis les suivantes.
        if (type == "BRANCH_DISCLOSURE") { var c = BRBranchDisclosure.GetBranchDisclosure(flux, new MemoryStream(octets), out refus)?.BranchDisclosure.DisclosureCompany; return new[] { refus, "", "", "", c?.CompanyEUID.Value, c?.CompanyName.Value }; }
        if (type == "CHANGE_COMPANY_EUID") { var c = BRChangeCompanyEuid.GetChangeCompanyEuid(flux, new MemoryStream(octets), out refus)?.Notification.ChangeCompanyEUIDNotificationTemplate; return new[] { refus, "", "", "", c?.FormerCompanyEUID, "" }; }
        if (type == "CROSS_BORDER_MERGER") { var c = BRCrossBorderMerger.GetCrossBorderMerger(flux, new MemoryStream(octets), out refus)?.CrossBorderMerger.MergingCompany; return new[] { refus, "", "", "", c?[c.Length - 1].CompanyEUID.Value, c?[c.Length - 1].CompanyName.Value }; }
        var formalite = Enum.GetValues(typeof(eBrisTypeFormalite)).Cast<eBrisTypeFormalite>().First(f => f.GetDescription() == type);
        Common.Derniere = null;
        var n = BRGenericNotification.GetBRGenericNotification("BRIS", formalite, new MemoryStream(octets), out refus);
        if (n is null) return new[] { refus.Length > 0 ? refus : "exception : " + Common.Derniere?.Message };
        Bris.Lignes = null;
        n.GenererDocumentSynthese(out refus);
        var tete = new[] { refus, n.LibelleTypeNotifSiege, n.LibelleNotifSiege, Bris.Parametres?.Soustitre?.Trim(), "", "" };
        return tete.Concat((Bris.Lignes ?? new List<Tuple<string, string, string>>()).SelectMany(l => new[] { l.Item1, l.Item2, l.Item3 })).ToArray();
    }
}

namespace AmiAspose.METIER
{
    public class SyntheseBrisParametres
    {
        public enum eOrientation { Portrait, Paysage }
        public string Titre { get; set; }
        public string Soustitre { get; set; }
        public string SaveAs { get; set; }
        public eOrientation Orientation { get; set; }
        public int ParagraphSpaceBefore { get; set; }
        public int ParagraphSpaceAfter { get; set; }
    }

    public static class Bris
    {
        public static List<Tuple<string, string, string>> Lignes;
        public static SyntheseBrisParametres Parametres;
        public static void GenererDocumentSynthese(SyntheseBrisParametres parametres, List<Tuple<string, string, string>> data) { Parametres = parametres; Lignes = data; }
    }
}

namespace RIG
{
    public static class Common
    {
        public static Exception Derniere;
        public static void LogWrite(Exception e) => Derniere = e;
        public static void LogWrite(TOOLS.eLogLevel niveau, string classe, string methode, string texte, params object[] valeurs) { }
        public static string GetTmpPath() => Path.GetTempPath();
        public static void DeleteTmpFile(string nom) { }
    }
}

namespace RIG.TOOLS
{
    public enum eLogLevel { eLog3Erreur }
    public static class RigSystem { public static string GetXsdOrXsl(string nom) => nom; }
}

namespace RIG.SQL
{
    public class SqlRigConnection { }
    public class Champ<T> { public T Valeur; }
}

namespace RIG.XML
{
    public static class RigXml
    {
        public static bool VerifierSchema(Stream flux, string schema, out string erreur)
        {
            var dites = "";
            flux.Seek(0, SeekOrigin.Begin);
            var reglages = new XmlReaderSettings { ValidationType = ValidationType.Schema };
            reglages.Schemas.Add(null, schema);
            reglages.ValidationEventHandler += (_, e) => { if (e.Severity == XmlSeverityType.Error) dites = "schema"; };
            var lecteur = XmlReader.Create(flux, reglages);
            while (lecteur.Read()) { }
            flux.Seek(0, SeekOrigin.Begin);
            erreur = dites;
            return dites.Length == 0;
        }
    }
}

namespace RIG.EDI
{
    using RIG.SQL;

    public enum FichierType { NONE, XML, PDF, TXT, ZIP, JPG }

    public class EdiEntrant
    {
        public readonly Champ<string> EDIENT_EXTELIA_TYPE_FICHIER = new Champ<string> { Valeur = "ENFOR" };
        public static EdiEntrant GetEdiEntrant(string code) => new EdiEntrant();

        // EDI_ENTRANT_PARAMETRE du code BRIS.
        public string GetParametre(string nom)
        {
            var quoi = nom.Substring("SchemaValidateur".Length);
            return Path.Combine(ProgrammeBris.Schemas, "Bris", quoi == "BranchDisclosure" ? "BR-BranchDisclosureReceptionNotificationRequest.xsd" : quoi == "ChangeCompanyEuid" ? "BR-ChangeCompanyEUIDNotificationTemplate.xsd"
                : quoi == "CrossBorderMerger" ? "BR-CrossBorderMergerReceptionNotificationRequest.xsd" : @"V3\BR-" + quoi + (quoi.StartsWith("Company") ? "ProceedingDataTemplate.xsd" : "NotificationTemplate.xsd"));
        }
    }

    public class EdiSortant
    {
        public readonly Champ<string> EDISOR_EXTELIA_TYPE_FICHIER = new Champ<string> { Valeur = "REFOR" }, EDISOR_EXTELIA_PLATEFORME = new Champ<string> { Valeur = "BRIS" };
    }

    public class FluxEntrant
    {
        public byte[] Octets;
        public readonly Champ<string> FLUENT_CODE_EDI = new Champ<string> { Valeur = "BRIS" };
        public void FLUENT_FLUXSetFile(MemoryStream ms, SqlRigConnection cnx) => Octets = ms.ToArray();
    }

    public class FluxSortant
    {
        public byte[] Octets;
        public readonly Champ<int> FLUSOR_ID_FICSOR = new Champ<int>();
        public void FLUSOR_FLUXSetFile(MemoryStream ms, SqlRigConnection cnx) => Octets = ms.ToArray();
    }

    public class FichierSortant { public void FICSOR_FICHIERSetFile(MemoryStream ms, SqlRigConnection cnx) { } }

    public static class CodesGreffes { public static string GetCodeEmetteurExtelia(string greffe) => "00053801"; }
}

namespace RIG.EDI.Extelia
{
    public class ExteliaXmlDocument : XmlDocument { }
    public static class ExteliaPlateformeTypes { public static string GetCodeDestinataire(string plateforme) => "10220001"; }
    public static class ExteliaFichierTypes
    {
        public static string GetXmlSchemaValidateur(string type) => Path.Combine(ProgrammeBris.Schemas, "Bris", type == "ENFOR" ? "bris_enfor.xsd" : "bris_refor.xsd");
        public static string GetVersion(string type) => "V2020.01";
    }
}
