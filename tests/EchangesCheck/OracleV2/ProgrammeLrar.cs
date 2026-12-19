// LE TEMOIN V2 DES RETOURS LA POSTE de tests\EchangesCheck (Lrar.cs) : joue le code de RIG v2 (CmdPlieuseRetourLaPosteEdiEntrant,
// compile tel quel depuis ses sources) sur les bases jetables que le banc lui donne, comme l'automate EDI de la V2 :
// IntegrerRig() sur tous les greffes actifs de l'EDI POSTE_STATUTS. Rien n'est envoye : cet echange ne fait que lire COMMUN_RIG
// et ecrire la base du greffe, la base EDI et (remboursement La Poste) la COMMUN_RIG jetable du banc.
//
//   OracleLrar.exe --commun <connexion> --edi <connexion> --greffe 3801=<connexion> [--greffe ...] --actifs 3801,6901
//
// Sortie : « integres=<n> » ; code 0, ou 1 avec l'exception.
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using RIG.EDI;
using RIG.TOOLS;

internal static class ProgrammeLrar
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
                    case "--commun":
                        RigGreffe.Inscrire(RigGreffe.CodeGreffeCommon, valeur);
                        RigGreffe.Inscrire(RigGreffe.CodeGreffePlieuse, valeur);
                        RigGreffe.NomBaseCommuneRig = new SqlConnectionStringBuilder(valeur).InitialCatalog;
                        break;
                    case "--edi": RigGreffe.Inscrire(RIG.Common.CodeGreffeEdi, valeur); break;
                    case "--greffe":
                        var egal = valeur.IndexOf('=');
                        RigGreffe.Inscrire(valeur.Substring(0, egal), valeur.Substring(egal + 1));
                        break;
                    case "--actifs": actifs.AddRange(valeur.Split(',').Select(g => g.Trim())); break;
                    default: throw new ArgumentException("Argument inconnu : " + args[i]);
                }
            }
            EdiEntrant.Actifs = actifs;
            var entrant = new EdiPlieuse.CmdPlieuseRetourLaPosteEdiEntrant("POSTE_STATUTS");
            var integres = entrant.IntegrerRig();
            Console.WriteLine("integres=" + integres);
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine("ECHEC " + e);
            return 1;
        }
    }
}
