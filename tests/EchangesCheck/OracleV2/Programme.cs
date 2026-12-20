// LE TEMOIN V2 de tests\EchangesCheck : joue le code de RIG v2 (EdiBanqueFranceAvisRCSEdiSortant, compile tel quel depuis ses
// sources) sur les bases jetables que le banc lui donne, comme l'automate EDI de la V2 le soir : EdiSortantExtraireRig (tous
// les greffes actifs) puis EdiSortantConstruireFichier. Rien n'est envoye : la V2 elle-meme n'envoie qu'a l'etape suivante
// (EdiSortantEnvoyerFichier, CFT), que ce temoin ne joue pas.
//
//   OracleV2.exe --edi <connexion> --greffe 3801=<connexion> [--greffe ...] --actifs 3801,6901 --idf FB29 --tmp <dossier>
//
// Sortie : « extraits=<n> fichiers=<n> » ; code 0, ou 1 avec l'exception.
using System;
using System.Collections.Generic;
using System.Linq;
using RIG.EDI;
using RIG.EDI.EdiBanqueFrance;
using RIG.TOOLS;

internal static class Programme
{
    private static int Main(string[] args)
    {
        try
        {
            var actifs = new List<string>();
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
                    case "--idf": EdiSortant.CftIdf = valeur; break;
                    case "--tmp": Common.Tmp = valeur; break;
                    default: throw new ArgumentException("Argument inconnu : " + args[i]);
                }
            }
            EdiSortant.Actifs = actifs;
            var edi = new EdiBanqueFranceAvisRCSEdiSortant("BDF_RCS");
            var extraits = edi.ExtraireRig();
            var fichiers = edi.ConstruireFichier();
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
