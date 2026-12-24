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
            var suivi = "";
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
                    case "--suivi": suivi = valeur; break;
                    case "--actifs": actifs.AddRange(valeur.Split(',').Select(g => g.Trim())); break;
                    default: throw new ArgumentException("Argument inconnu : " + args[i]);
                }
            }
            EdiEntrant.Actifs = actifs;
            if (suivi != "")
            {
                // Le suivi du centre : la requete de l'EDI (EDISOR_SQL_DATARIG_EXTRAIRE), donnee par le banc, puis ExtraireRigRig par enveloppe.
                var n = 0;
                foreach (var g in actifs)
                    using (var cn = new SqlConnection(RigGreffe.Connexion(RigGreffe.CodeGreffePlieuse)))
                    using (var cmd = new SqlCommand(suivi, cn))
                    {
                        cn.Open();
                        cmd.Parameters.AddWithValue("@g", g);
                        var ids = new List<int>();
                        using (var r = cmd.ExecuteReader()) while (r.Read()) ids.Add(r.GetInt32(0));
                        foreach (var id in ids) if (new EdiPlieuse.SuiviV2().Extraire(g, id)) n++;
                    }
                Console.WriteLine("suivies=" + n);
                return 0;
            }
            var entrant = new EdiPlieuse.CmdPlieuseRetourLaPosteEdiEntrant("POSTE_STATUTS");
            var integres = entrant.IntegrerRig();
            var pieces = new EdiPlieuse.ReceptionV2().IntegrerRig();
            Console.WriteLine("pieces=" + pieces);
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

// Adaptateurs du témoin : la pièce est relue de la base EDI jetable,
// l'index VidiGED est capturé dans la base du greffe, sans accès à un service.
namespace EdiPlieuse
{
    using RIG.SQL;
    using RIG.METIER;
    using RigPlieuse;
    using System.IO;

    partial class ReceptionV2 : EdiEntrant
    {
        public ReceptionV2() : base("POSTE_PREUVE_DEPOT") { }
        // Le banc suit la voie de la GED judiciaire ; l'aiguillage vers la divergence ou l'action RCS se compare aux lignes de production (LrarReel.cs).
        private bool _IsDivergence(ImpEnveloppe e) => false;
        private bool IsActionRCS(ImpEnveloppe e) => false;
        private bool _IntegrerEnveloppeAvisReceptionRCSDivergence(FluxEntrant f, ImpEnveloppe e) => throw new NotSupportedException();
        private bool _IntegrerEnveloppeAvisReceptionRCS(FluxEntrant f, ImpEnveloppe e) => throw new NotSupportedException();
        private void _IntegrerFluxSortantGAGI(FluxEntrant f, ImpEnveloppe e, string g) => throw new NotSupportedException();
        private string _SetDonneesGED(VidigedIndex index, ImpEnveloppe e) => null;
        private bool _InsertionVidiged(FluxEntrant f, string nom, string chemin, VidigedIndex index, string greffe, string role)
        {
            using (var cn = new SqlConnection(RigGreffe.Connexion(greffe)))
            using (var cmd = new SqlCommand("INSERT dbo.ArchiveAr (Flux,Enveloppe,Numero,Nom,DatePiece,Pdf) VALUES (@f,@e,@n,@nom,@d,@pdf)", cn))
            {
                cn.Open();
                cmd.Parameters.AddWithValue("@f", f.FLUENT_ID_FLUENT_FLUX_ENTRANT.Valeur);
                cmd.Parameters.AddWithValue("@e", f.FLUENT_RIG_ID.Valeur);
                cmd.Parameters.AddWithValue("@n", index.VGIDX_NUM_LRAR.Valeur);
                cmd.Parameters.AddWithValue("@nom", nom);
                cmd.Parameters.AddWithValue("@d", index.Date);
                cmd.Parameters.AddWithValue("@pdf", File.ReadAllBytes(chemin));
                cmd.ExecuteNonQuery();
                return true;
            }
        }
    }

    sealed class SqlLock : IDisposable
    {
        public static SqlLock GetSqlLock(string n, int a, int b) => new SqlLock();
        public bool isLockedByMe => true;
        public void Dispose() { }
    }

    sealed class VidigedIndex
    {
        public enum TYPE_GED { DISQUE }
        public DBString VGIDX_NUM_LRAR = new DBString(), VGIDX_NATURE_DOC = new DBString(), VGIDX_TYPE_DEPOSANT = new DBString(),
            VGIDX_ETAT = new DBString(), VGIDX_ORIGINE = new DBString(), VGIDX_PATH_GED_DISQUE = new DBString(), VGIDX_TYPE_GED = new DBString();
        public DBInt VGIDX_NB_PAGES = new DBInt();
        public DateTime Date;
        public static VidigedIndex GetVidigedIndexBy(string champ, DBString chemin, string g) => null;
        public static VidigedIndex CreateVidigedIndex(string lib, string ext, DBDateTime date, params string[] autres)
            => new VidigedIndex { Date = date.Valeur };
        public void Sauve(SqlRigConnection c) => throw new NotSupportedException();
    }
}

namespace AmiSystem
{
    static class AmiSystem { public static bool PathOrFileExists(string chemin) => System.IO.File.Exists(chemin); }
    static class AmiFile { public static void DeleteFile(string chemin) => System.IO.File.Delete(chemin); }
}
