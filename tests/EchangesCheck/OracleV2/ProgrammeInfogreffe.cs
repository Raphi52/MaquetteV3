// Le temoin V2 des commandes d'Infogreffe (voir OracleInfogreffe.proj).
//   demande <fichier.xml> <dossier> : la boucle de CmdWebEdiEntrant.TraiterFichierNew (Edi\DLL\EdiMetier\EdiCmdWeb\CmdWebEdiEntrant.cs:104-128) : un
//     flux par document, ecrit dans <dossier>\<n>.xml ; index.txt : sa famille, le texte de sa reference, son numero de gestion chez RIG.
//   reponse <version> <emetteur> <destinataire> <greffe> <date> <suivi> <reference> <verdict> <motif> <fichier.xml> : CmdWebXmlReponse (constructeur,
//     AddDocument, SaveXml ; commit 12294d4f7) : les memes champs, dans la meme classe, par le meme SerializeObjetToMemoryStream(_xml, true, true, true).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EdiClassXSD.COWE_DEMANDE_COMMANDE;
using R = EdiClassXSD.COWE_REPONSE_COMMANDE;

// Nommes par d'autres methodes d'ExteliaTools.cs que NumGestionFromInfogreffeToRig, jamais appelees ici.
namespace RIG.METIER
{
    public class DossierRCS { public DossierRCS DSSRC_NUM_GESTION; public DossierRCS DSSRC_TYPE_RCS; public string Valeur; public bool IsPM; }
    public class NonInscrit { public DossierRCS NINSC_NUM_NON_INSCRIT; }
}

namespace OracleInfogreffe
{
    internal static class Programme
    {
        private static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = new CultureInfo("fr-FR", false);
            if (args[0] == "reponse")
            {
                var le = DateTime.Parse(args[5], CultureInfo.InvariantCulture);
                var xml = new R.type_fichierReponseCommande
                {
                    version = args[1], emetteur = args[2], destinataire = args[3], dateHeureGenerationXml = le.ToString("s"), commentaire = "", codeGreffeEdiEmetteur = "G" + args[4],
                    document = new[]
                    {
                        new R.type_document
                        {
                            etatCommande = new R.type_etatCommande { codeEtatTraitement = args[8], dateEtat = le.Date, libelleComplementaireEtatTraitement = args[9] },
                            identifiantSuiviCommande = args[6], referenceCommande = args[7], commentaire = "",
                        },
                    },
                };
                using (var ms = AmiSystem.AmiSerialisation.SerializeObjetToMemoryStream(xml, true, true, true)) File.WriteAllBytes(args[10], ms.ToArray());
                return 0;
            }
            var docXml = type_fichierDemandeCommande.Load(File.ReadAllText(args[1], Encoding.UTF8));
            var index = new List<string>();
            foreach (var commandeDuGreffe in docXml.documentParGreffe)
                foreach (var commande in commandeDuGreffe.documentParIdentifiantCommande)
                {
                    var fluxUnitaire = new documentParIdentifiantCommande(commande);
                    foreach (var documentCommande in commande.document)
                    {
                        fluxUnitaire.document[0] = documentCommande;
                        File.WriteAllText(Path.Combine(args[2], index.Count + ".xml"), fluxUnitaire.GetXml(), new UTF8Encoding(false));
                        var numero = documentCommande.identifiantDocument.Item is type_identifiantProduitSimple p ? p.numeroGestion
                            : documentCommande.identifiantDocument.Item is type_identifiantActe a ? a.numeroGestion
                            : documentCommande.identifiantDocument.Item is type_identifiantBilan b ? b.numeroGestion
                            : documentCommande.identifiantDocument.Item is type_identifiantDocumentJudiciaire j ? j.numeroAffaire : "";
                        index.Add((int)documentCommande.TypeProduit + "\t" + commande.identifiantCommande.referenceCommande + "/" + documentCommande + "\t" + RIG.EDI.Extelia.ExteliaTools.NumGestionFromInfogreffeToRig(numero ?? ""));
                    }
                }
            File.WriteAllLines(Path.Combine(args[2], "index.txt"), index, new UTF8Encoding(false));
            return 0;
        }
    }
}
