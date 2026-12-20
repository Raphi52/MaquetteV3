// LE TEMOIN V2 DES ANNONCES BODACC (lot 6 du plan-e9308773) : joue le code de RIG v2 (Bodacc{A,B,Pcl,C}EdiSortant, compile tel quel
// depuis ses sources) sur les bases jetables que le banc lui donne, dans l'ordre de la planification de la V3 (EnvoiAnnoncesBodacc) :
// chaque greffe actif extrait ses annonces des quatre familles (ExtraireRig(greffe), BodaccAEdiSortant.cs:26), puis chaque famille
// construit son fichier avec les flux de tous les greffes (ConstruireFichier(), :141). Rien n'est envoye : la V2 n'envoie qu'a l'etape
// suivante (CFT), que ce temoin ne joue pas.
//
//   OracleBodacc.exe --edi <connexion> --greffe 3801=<connexion> [--greffe ...] --actifs 3801,6901 --tmp <dossier>
//                    [--param BODACC_A:SchemaValidateur=<chemin> ...]
//
// Sortie : « extraits=<n> fichiers=<n> » ; code 0, ou 1 avec l'exception.
using System;
using System.Collections.Generic;
using System.Linq;
using RIG.EDI;
using RIG.EDI.EdiBodacc;
using RIG.TOOLS;

internal static class ProgrammeBodacc
{
    private static int Main(string[] args)
    {
        try
        {
            var actifs = new List<string>();
            var extractionSeule = false;
            for (var i = 0; i + 1 < args.Length; i += 2)
            {
                var valeur = args[i + 1];
                switch (args[i])
                {
                    case "--edi": RigGreffe.Inscrire(Common.CodeGreffeEdi, valeur); break;
                    case "--greffe":
                        var egal = valeur.IndexOf('=');
                        RigGreffe.Inscrire(valeur.Substring(0, egal), valeur.Substring(egal + 1));
                        break;
                    case "--actifs": actifs.AddRange(valeur.Split(',').Select(g => g.Trim())); break;
                    case "--tmp": Common.Tmp = valeur; break;
                    case "--extraction-seule": extractionSeule = bool.Parse(valeur); break;
                    case "--param":
                        var signe = valeur.IndexOf('=');
                        EdiSortant.Parametres[valeur.Substring(0, signe)] = valeur.Substring(signe + 1);
                        break;
                    default: throw new ArgumentException("Argument inconnu : " + args[i]);
                }
            }
            EdiSortant.Actifs = actifs;
            var a = new BodaccAEdiSortant("BODACC_A");
            var b = new BodaccBEdiSortant("BODACC_B");
            var pcl = new BodaccPclEdiSortant("BODACC_PCL");
            var c = new BodaccCEdiSortant("BODACC_C");
            var extraits = 0;
            foreach (var greffe in actifs)
                extraits += a.ExtraireRig(greffe) + b.ExtraireRig(greffe) + pcl.ExtraireRig(greffe) + c.ExtraireRig(greffe);
            // Mise à jour entre les deux tâches de l'automate, avant toute construction.
            var fichiers = extractionSeule ? 0 : a.ConstruireFichier() + b.ConstruireFichier() + pcl.ConstruireFichier() + c.ConstruireFichier();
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
