// LE TEMOIN V2 DE LA BANQUE DE FRANCE, HORS AVIS RCS (lot 14 du plan-9ec7f16d) : joue le code de RIG v2 sur les bases jetables que le banc lui donne.
//   OracleBdf.exe --edi <connexion> --greffe 3801=<connexion> [--greffe ...] --actifs 3801,6901 --idf FB29 --tmp <dossier> --faire jud|mof|correctifs
// Rien n'est envoye : les fichiers restent dans FICHIER_SORTANT. Sortie : « extraits=<n> fichiers=<n> » ; code 0, ou 1 avec l'exception.
using System;
using System.Collections.Generic;
using System.Linq;
using RIG.EDI;
using RIG.TOOLS;

internal static class ProgrammeBdf
{
    private static int Main(string[] args)
    {
        try
        {
            var faire = "";
            for (var i = 0; i + 1 < args.Length; i += 2)
            {
                var valeur = args[i + 1];
                switch (args[i])
                {
                    case "--edi": RigGreffe.Inscrire(Common.CodeGreffeEdi, valeur + ";MultipleActiveResultSets=True"); break;
                    case "--greffe":
                        var egal = valeur.IndexOf('=');
                        RigGreffe.Inscrire(valeur.Substring(0, egal), valeur.Substring(egal + 1) + ";MultipleActiveResultSets=True");
                        break;
                    case "--actifs": EdiSortant.Actifs = valeur.Split(',').Select(g => g.Trim()).ToList(); break;
                    case "--idf": EdiSortant.CftIdf = valeur; break;
                    case "--tmp": Common.Tmp = valeur; break;
                    case "--faire": faire = valeur; break;
                    default: throw new ArgumentException("Argument inconnu : " + args[i]);
                }
            }
            int extraits, fichiers;
            switch (faire)
            {
                case "jud":
                    var jud = new RIG.EDI.EdiBanqueFrance.EdiBanqueFranceAvisJUDEdiSortant("BDF_JUD");
                    extraits = jud.ExtraireRig();
                    fichiers = jud.ConstruireFichier();
                    break;
                case "mof":
                    var mof = new RIG.EDI.EdiMofRofPcEdiSortant.EdiMofRofPcEdiSortant("MOF_ROF_PC");
                    extraits = mof.ExtraireRig();
                    // Deux lignes du meme dossier ne passent pas ensemble (Superviseur) : l'automate de la V2 repasse, jusqu'a epuisement.
                    fichiers = 0;
                    while (mof.FluxAConcatener().Count > 0 && fichiers < 100) { mof.ConstruireFichier(); fichiers++; }
                    break;
                case "correctifs":
                    extraits = new RIG.EDI.EdiInterdictionGerer.EdiCorrSirenBdfRcs("CORR_SIREN_BDF_RCS").ExtraireRig();
                    var evn = new RIG.EDI.EdiCorrEvnEdiBdfRcs.EdiCorrEvnEdiBdfRcs("CORR_EVN_BDF_RCS");
                    extraits += evn.ExtraireRig();
                    fichiers = evn.ConstruireFichier();
                    break;
                default: throw new ArgumentException("--faire jud, mof ou correctifs");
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
