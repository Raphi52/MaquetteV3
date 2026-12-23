// LE TEMOIN V2 DES RETOURS BODACC ET DE LA POLYNESIE (lot 14 du plan-9ec7f16d) : joue le code de RIG v2 sur les bases jetables que le banc lui donne.
//   OracleRetours.exe --edi <connexion> --greffe 3801=<connexion> [--greffe ...] --actifs 3801,9871 --tmp <dossier> [--param BOPF_RETOUR:SchemaValidateur=<xsd> ...]
//                     --faire dila | retours-polynesie | envois-polynesie
// Retours : chaque fichier « recu » de FICHIER_ENTRANT est traite, puis chaque greffe integre. Envois : extraction puis construction, comme l'automate. Rien n'est envoye.
// Sortie : « extraits=<n> fichiers=<n> », les demandes et lignes d'edition decidees (SocleRetours.cs) ; code 0, ou 1 avec l'exception.
using System;
using System.Collections.Generic;
using System.Linq;
using RIG.EDI;
using RIG.EDI.EdiBodacc;
using RIG.TOOLS;

internal static class ProgrammeRetours
{
    private static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            var faire = "";
            for (var i = 0; i + 1 < args.Length; i += 2)
            {
                var valeur = args[i + 1];
                var egal = valeur.IndexOf('=');
                switch (args[i])
                {
                    case "--edi": RigGreffe.Inscrire(Common.CodeGreffeEdi, valeur + ";MultipleActiveResultSets=True"); break;
                    case "--greffe": RigGreffe.Inscrire(valeur.Substring(0, egal), valeur.Substring(egal + 1) + ";MultipleActiveResultSets=True"); break;
                    case "--actifs": EdiSortant.Actifs = valeur.Split(',').Select(g => g.Trim()).ToList(); break;
                    case "--tmp": Common.Tmp = valeur; break;
                    case "--param": EdiSortant.Parametres[valeur.Substring(0, egal)] = valeur.Substring(egal + 1); break;
                    case "--faire": faire = valeur; break;
                    default: throw new ArgumentException("Argument inconnu : " + args[i]);
                }
            }
            int extraits = 0, fichiers = 0;
            switch (faire)
            {
                case "dila":
                    var dila = new BodaccEdiEntrant("BODACC_RETOUR");
                    foreach (var f in FichierEntrant.Recus("BODACC_RETOUR")) if (dila.TraiterFichier(f)) fichiers++;
                    extraits = dila.IntegrerRig();
                    break;
                case "retours-polynesie":
                    var bopf = new BodaccPFRetourEdiEntrant("BOPF_RETOUR");
                    foreach (var f in FichierEntrant.Recus("BOPF_RETOUR")) if (bopf.TraiterFichier(f)) fichiers++;
                    extraits = bopf.IntegrerRig();
                    break;
                case "envois-polynesie":
                    var immat = new BodaccPFImmatEdiSortant("BOPF_IMMAT");
                    var modif = new BodaccPFModifRadEdiSortant("BOPF_MODIF_RAD");
                    var procedure = new BodaccPFProcedureEdiSortant("BOPF_PROCEDURE");
                    extraits = immat.ExtraireRig() + modif.ExtraireRig();
                    Console.WriteLine("procedures=" + procedure.ExtraireRig());
                    fichiers = immat.ConstruireFichier() + modif.ConstruireFichier();
                    break;
                default: throw new ArgumentException("--faire dila, retours-polynesie ou envois-polynesie");
            }
            Console.WriteLine("extraits=" + extraits + " fichiers=" + fichiers);
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine("ECHEC du temoin V2 : " + e);
            return 1;
        }
    }
}
