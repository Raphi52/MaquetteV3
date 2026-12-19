// LE TEMOIN V2 DE LA TRANSMISSION DES DEPOTS A L'INPI (lot 7 du plan-e9308773) : joue le code de RIG v2 (INPISupDoubleOrigDepotEdiSortant,
// compile tel quel depuis ses sources) sur les bases jetables que le banc lui donne, dans l'ordre de la planification de la V3 (EnvoiDepotsInpi) :
// chaque greffe actif extrait ses actes a envoyer (ExtraireRig(greffe), INPISupDoubleOrigDepotEdiSortant.cs:29), puis construit ses zips
// (ConstruireFichier(), :283). Rien n'est envoye : la V2 n'envoie qu'a l'etape suivante (CFT), que ce temoin ne joue pas.
//
//   OracleInpi.exe --edi <connexion> --greffe 3801=<connexion> --actifs 3801 --tmp <dossier> --pdf <dossier des PDF de VidiGED> --xsd <racine>
//                  [--reglage EDISOR_CODE_NUMTRA=<valeur> ...] [--param SchemaValidateurBordereau=<nom>] [--edi-greffe 3801=<identifiant>|<cle>]
//
// Sortie : « extraits=<n> fichiers=<n> » ; code 0, ou 1 avec l'exception.
using System;
using System.Collections.Generic;
using System.Linq;
using RIG.EDI;
using RIG.EDI.EdiINPISupDoubleOrig;
using RIG.TOOLS;

internal static class ProgrammeInpi
{
    private static int Main(string[] args)
    {
        try
        {
            var actifs = new List<string>();
            for (var i = 0; i + 1 < args.Length; i += 2)
            {
                var valeur = args[i + 1];
                var egal = valeur.IndexOf('=');
                switch (args[i])
                {
                    case "--edi": RigGreffe.Inscrire(RIG.Common.CodeGreffeEdi, valeur); break;
                    case "--greffe": RigGreffe.Inscrire(valeur.Substring(0, egal), valeur.Substring(egal + 1)); break;
                    case "--actifs": actifs.AddRange(valeur.Split(',').Select(g => g.Trim())); break;
                    case "--tmp": RIG.Common.Tmp = valeur; break;
                    case "--pdf": RIGVIDIGED.DossierPdf = valeur; break;
                    case "--xsd": RigSystem.PathXsd = valeur; break;
                    case "--reglage": EdiSortant.Reglages[valeur.Substring(0, egal)] = valeur.Substring(egal + 1); break;
                    case "--param": EdiSortant.Parametres[valeur.Substring(0, egal)] = valeur.Substring(egal + 1); break;
                    case "--edi-greffe":
                        var codes = valeur.Substring(egal + 1).Split('|');
                        var g = new EdiSortantGreffe();
                        g.EDSOGR_CODE_GREFFE.Valeur = valeur.Substring(0, egal);
                        g.EDSOGR_IDENTIFIANT.Valeur = codes[0];
                        g.EDSOGR_CLE_CRYPTAGE.Valeur = codes[1];
                        EdiSortant.Greffes.Add(g);
                        break;
                    default: throw new ArgumentException("Argument inconnu : " + args[i]);
                }
            }
            EdiSortant.Actifs = actifs;
            var depots = new INPISupDoubleOrigDepotEdiSortant("INPI_SUPDOUBLE_DEPOT");
            var extraits = actifs.Sum(g => depots.ExtraireRig(g));
            var fichiers = depots.ConstruireFichier();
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
