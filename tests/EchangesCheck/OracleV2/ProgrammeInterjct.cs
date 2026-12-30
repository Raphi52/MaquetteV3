using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using RIG.EDI;
using RIG.EDI.EdiINTERJCT;
using RIG.TOOLS;

// ============================================================
// LE TEMOIN V2 DE L'INTERCONNEXION DES JURIDICTIONS (lot 18 du plan-30d57fd7).
//
//   OracleInterjct.exe <serveur> <base> <compte> <ordres.txt>      mot de passe : variable RIGV3_TEMOIN_MDP
//
// Une ligne d'ordre : « AFFAIRE 123 » (ExtraireRig du dossier 123), « AFFAIRE * » (tout ce que RIG v2 aurait extrait le soir),
// « FICHIER AFFAIRE » (ConstruireFichier des flux en attente). Le resultat est dans la base d'essai (FLUX_SORTANT, FICHIER_SORTANT,
// TOP_EXPERIAN) ; la sortie dit « rang|OK » ou « rang|KO|motif ».
//
// RIG v2 lit l'adresse de ses bases au registre du poste, avec de vrais serveurs par defaut. Ici aucune cle n'est lue : chaque greffe
// recoit l'adresse donnee, et le programme s'arrete si une seule n'est pas 127.0.0.1 (incident SQL-PROD du 26/12).
// ============================================================
internal static class Programme
{
    private const BindingFlags Tout = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string Bin = Environment.GetEnvironmentVariable("RIGV2_BIN") ?? @"C:\Rig\Bin Dot Net Gac";

    private static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, a) =>
        {
            var f = Path.Combine(Bin, new AssemblyName(a.Name).Name + ".dll");
            return File.Exists(f) ? Assembly.LoadFrom(f) : null;
        };
        Console.OutputEncoding = new UTF8Encoding(false);
        try { return Jouer(args); }
        catch (Exception e) { Console.WriteLine("ARRET|" + e); return 2; }
    }

    private static void Poser(Type t, object o, string champ, object valeur)
        => (t.GetField(champ, Tout) ?? throw new InvalidOperationException("RIG v2 n'a plus le champ " + t.Name + "." + champ)).SetValue(o, valeur);

    private static int Jouer(string[] args)
    {
        string serveur = args[0], nomBase = args[1], compte = args[2], mdp = Environment.GetEnvironmentVariable("RIGV3_TEMOIN_MDP");
        if (!serveur.StartsWith("127.0.0.1,", StringComparison.Ordinal)) throw new InvalidOperationException("Serveur refuse : " + serveur);

        // Une racine de registre qui n'existe pas : le constructeur de RigGreffe ne trouve que ses defauts, aussitot remplaces.
        RIG.Common.InstallFactory = false;
        RIG.Common.Init(RigLog.eTypeFonctionnement.RIG);
        Poser(typeof(RIG.Common), null, "_rootKey", @"HKEY_LOCAL_MACHINE\SOFTWARE\RigV3Temoin\");
        Poser(typeof(RIG.Common), null, "_rigKey", @"SOFTWARE\RigV3Temoin\");
        var t = typeof(RigGreffe);
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(t.TypeHandle);
        Poser(t, null, "_SMTP", "127.0.0.1");
        Poser(t, null, "_SMTP_LOAD", true);
        Poser(t, null, "_PORT", 1);
        Poser(t, null, "_SqlProvider", "sqloledb");
        Poser(t, null, "_ChargeAllGreffeOk", true);

        var cache = (Dictionary<string, RigGreffe>)t.GetField("_cache", Tout).GetValue(null);
        cache.Clear();
        foreach (var code in new[] { RigGreffe.CodeGreffeCommon, RigGreffe.CodeGreffeEdiGreffe, RigGreffe.CodeGreffeDevEdiGreffe, "3801" })
        {
            var g = (RigGreffe)FormatterServices.GetUninitializedObject(t);
            GC.SuppressFinalize(g);
            foreach (var (champ, valeur) in new (string, object)[]
            {
                ("_CodeGreffe", code), ("_CodeGreffeReel", code), ("_SqlServeur", serveur), ("_SqlDataBase", nomBase), ("_SqlLogin", compte), ("_SqlPassword", mdp), ("_SqlDataSource", ""),
                ("_CodeGreffeBaseCommon", RigGreffe.CodeGreffeCommon), ("_CodeGreffeBaseEdi", RigGreffe.CodeGreffeEdiGreffe), ("_FROM", "essai@localhost"), ("_IsExisteBD", (bool?)true),
                ("_logPath", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "journal") + @"\"), ("_RepCommun", ""), ("_antiSpam", new Dictionary<string, DateTime>()), ("_IsRegistreEnBD", true)
            }) Poser(t, g, champ, valeur);
            if (t.GetField("_lockCnx", Tout) is { } verrou) verrou.SetValue(g, new object());
            cache[code] = g;
            if (code == RigGreffe.CodeGreffeCommon) Poser(t, null, "_common", g);
        }
        // Le garde-fou : les chaines que RIG v2 emploiera vraiment, et le serveur qui repond.
        foreach (var g in cache.Values)
        {
            // « server= » : le seul mot que RIG v2 ecrit ici ; OleDb ne le lit pas comme une adresse, SqlClient si.
            var c = new SqlConnectionStringBuilder(g.getSqlConnectionStringSqlClient());
            if (c.DataSource != serveur || c.InitialCatalog != nomBase || g.getSqlConnectionStringOleDB() != "Provider=sqloledb;" + g.getSqlConnectionStringSqlClient())
                throw new InvalidOperationException("Adresse refusee pour " + g.CodeGreffe + " : " + c.DataSource + " / " + c.InitialCatalog);
        }
        RIG.Common.CodeGreffeRig = "3801";
        RIG.Common.CodeGreffeEdi = RigGreffe.CodeGreffeEdiGreffe;

        var rang = 0;
        foreach (var ligne in File.ReadAllLines(args[3]))
        {
            var mots = ligne.Split(' ');
            string etat;
            try
            {
                var fichier = mots[0] == "FICHIER";
                var edi = Extracteur(mots[fichier ? 1 : 0]);
                if (fichier) etat = ((IEdiSortantConstructionFichierMonoGreffe)edi).ConstruireFichier("3801") ? "OK" : "KO|pas de fichier";
                else if (mots[1] == "*") etat = "OK|" + edi.ExtraireRig("3801");
                else etat = edi.ExtraireRig("3801", int.Parse(mots[1])) ? "OK" : "KO|refus de RIG v2";
            }
            catch (Exception e) { etat = "KO|" + (e.GetType().Name + " " + e.Message + " " + e.StackTrace).Replace("\r", " ").Replace("\n", " "); }
            Console.WriteLine(rang++ + "|" + etat);
        }
        return 0;
    }

    private static EdiINTERJCT Extracteur(string nom)
    {
        switch (nom)
        {
            case "AFFAIRE": return new EdiINTERJCTInstanceEdiSortant("INTERJCT_AFFAIRE");
            case "AUDIENCE": return new EdiINTERJCTAudienceEdiSortant("INTERJCT_AUDIENCE");
            case "AUDIENC_SUP": return new EdiINTERJCTAudienceSupEdiSortant("INTERJCT_AUDIENC_SUP");
            case "AFFAIRE_PC": return new EdiINTERJCTProcedureEdiSortant("INTERJCT_AFFAIRE_PC");
            case "AFFAIRE_PRV": return new EdiINTERJCTPreventionEdiSortant("INTERJCT_AFFAIRE_PRV");
            case "AFFAIRE_DEP": return new EdiINTERJCTDepotPCEdiSortant("INTERJCT_AFFAIRE_DEP");
            case "AFFAIRE_DPR": return new EdiINTERJCTDepotPRVEdiSortant("INTERJCT_AFFAIRE_DPR");
            case "PARAJUD": return new EdiINTERJCTparametresEdiSortant("INTERJCT_PARAJUD");
            default: throw new ArgumentException("Extraction inconnue : " + nom);
        }
    }
}
