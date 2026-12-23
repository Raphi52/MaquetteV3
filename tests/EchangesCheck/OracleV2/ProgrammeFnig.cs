// Appel : OracleFnig <chaine de connexion> <adresse du faux service> <liste>, ou <liste> a une ligne « demande;type » : le client de RIG v2 declare chaque demande.
// Il ne remplace que le journal (AmiLog) et la liste de parametres d'AmiSystem ; ce qui part sur le reseau est le code de RIG v2.
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.IO;
using AMIWSFNIG.SERVICE;
using AMIWSFNIG.SERVICE.MODEL;

namespace AmiSystem
{
    public class AmiLog
    {
        public enum eTypeFonctionnement { SERVICE }
        public AmiLog(string nom, eTypeFonctionnement type) { }
        public void Write(Exception ex, string message) => Console.Error.WriteLine(message + " : " + ex.Message);
    }
    public class ListeParametre
    {
        private readonly List<string> valeurs = new List<string>();
        public void SetParametre(string cle, string valeur) => valeurs.Add(cle + "=" + valeur);
        public override string ToString() => string.Join(";", valeurs);
    }
}

internal static class Programme
{
    private static List<Dictionary<string, object>> Lire(SqlConnection cn, string sql)
    {
        var lignes = new List<Dictionary<string, object>>();
        using (var cmd = new SqlCommand(sql, cn))
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                var l = new Dictionary<string, object>();
                for (var i = 0; i < r.FieldCount; i++) l[r.GetName(i)] = r[i];
                lignes.Add(l);
            }
        return lignes;
    }

    private static void Main(string[] args)
    {
        using (var cn = new SqlConnection(args[0]))
        {
            cn.Open();
            foreach (var ligne in File.ReadAllLines(args[2]))
            {
                var c = ligne.Split(';');
                var d = Lire(cn, "SELECT * FROM dbo.CASIER_JUDICIAIRE_FNIG WHERE CFNIG_ID_CFNIG = " + int.Parse(c[0]))[0];
                string T(string n) => d["CFNIG_" + n] as string ?? "";
                DateTime D(string n) => (DateTime)d["CFNIG_" + n];
                if (c[1] == "Desactivation") { FnigService.DisableJugement(args[1], T("UTILISATEUR"), T("ID_FNIG"), "Décision infirmée & annulée"); continue; }
                Enum.TryParse(T("TYPE_PROHIBITION"), out TypeProhibition type);
                var j = new AddUpdateJugement
                {
                    date = D("DATE_JUGEMENT"), prohibitionType = type, prohibitionStartDate = D("DATE_DEBUT_INTERDICTION"), prohibitionEndDate = D("DATE_FIN_INTERDICTION"), sanction = T("SANCTION"), jurisdiction = T("JURIDICTION"),
                    person = new AddUpdatePerson
                    {
                        lastname = T("NOM"), usageLastname = T("NOM_USAGE"), firstnames = T("PRENOM"), birthday = new Birthday { day = D("DATE_NAISSANCE").Day, month = D("DATE_NAISSANCE").Month, year = D("DATE_NAISSANCE").Year },
                        cityBirthplace = T("LIEU_NAISSANCE"), countryBirthplace = T("PAYS_NAISSANCE"), nationality = T("NATIONALITE"), firstAddressLine = T("ADRESSE"), secondAddressLine = T("SUITE_ADRESSE"), zipCode = T("CODE_POSTAL"),
                        city = T("VILLE"), country = T("PAYS"),
                    },
                };
                foreach (var e in Lire(cn, "SELECT * FROM dbo.CASIER_JUDICIAIRE_FNIG_ENTREPRISE WHERE CFNET_ID_CFNIG = " + int.Parse(c[0]) + " ORDER BY CFNET_ID_CFNET"))
                {
                    string E(string n) => e["CFNET_" + n] as string ?? "";
                    j.companies.Add(new Company { corporateName = E("DENOMINATION"), siren = E("SIREN"), street = E("ADRESSE"), zipCode = E("CODE_POSTAL"), city = E("VILLE"), country = E("PAYS") });
                }
                if (c[1] == "Modification") FnigService.UpdateJugement(args[1], T("UTILISATEUR"), T("ID_FNIG"), j);
                else FnigService.AddJugement(args[1], T("UTILISATEUR"), j);
            }
        }
    }
}
