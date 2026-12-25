using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using RIG;
using RIG.EDI;
using RIG.EDI.Notification;
using RIG.METIER;
using RIG.METIER.JUDICIAIRE;

// Le temoin V2 des notifications judiciaires (lot 31 du plan-9ec7f16d) : « OracleNotif <connexion> <greffe> <dossier des schemas> <liste> <sortie> ». Chaque ligne de
// la liste est un cas : JUD|notification|flux|greffe destinataire|pieces, ou REP|notification|greffe emetteur|refusee (0 ou 1)|pieces (« KB:nom.pdf;NOT:nom.pdf »).
// Le XML que RIG v2 aurait envoye est ecrit dans <sortie> (« JUD_12.xml »), ou son refus (« JUD_12.err »).
internal static class ProgrammeNotif
{
    private static int Main(string[] args)
    {
        Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
        Donnees.Connexion = args[0];
        Common.CodeGreffeRig = args[1];
        var (faits, refuses) = (0, 0);
        foreach (var cas in File.ReadAllLines(args[3]).Select(l => l.Split('|')))
        {
            var fichier = Path.Combine(args[4], cas[0] + "_" + cas[1]);
            try
            {
                var flux = new FluxSortant();
                var pieces = cas.Last().Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(':'));
                string erreur;
                bool valide;
                if (cas[0] == "JUD")
                {
                    var xml = new NotificationXmlSES("V2013.01", Path.Combine(args[2], "nigd_notification.xsd"), args[1], "10100001");
                    foreach (var p in pieces) xml.AddPieceJointeNotification(p[0], p[1], "PDF");
                    xml.AddNotificationJUD(args[1], cas[3], int.Parse(cas[2]), new NotificationJudXML(int.Parse(cas[1])));
                    valide = xml.SaveXml(flux, out erreur);
                }
                else
                {
                    var xml = new NotificationXmlSESReponse("V2013.01", Path.Combine(args[2], "nigd_reponse.xsd"), args[1], "10100001");
                    foreach (var p in pieces) xml.AddPieceJointeNotifCT(p[0], p[1], "PDF");
                    if (!xml.AddNotifCT(args[1], cas[2], new DematNotif(int.Parse(cas[1])), cas[3] == "1", out erreur)) throw new Exception(erreur);
                    valide = xml.SaveXml(flux, out erreur);
                }
                if (!valide) throw new Exception("schéma : " + erreur);
                File.WriteAllBytes(fichier + ".xml", flux.Contenu);
                faits++;
            }
            catch (Exception e) { File.WriteAllText(fichier + ".err", e.Message); refuses++; }
        }
        Console.WriteLine("faits=" + faits + " refuses=" + refuses);
        return 0;
    }
}
