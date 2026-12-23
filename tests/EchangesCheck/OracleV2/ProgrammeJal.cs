// Appel : OracleJal <chaine de connexion> <dossier> <liste>, ou <liste> a une ligne « bordereau;numero de transmission;date » ; ecrit <dossier>\<bordereau>.xml
// par la methode _GenererXmlParution de RIG v2 (V2._GenererXmlParution.cs, extraite telle quelle par le banc).
using System;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Text;

internal partial class Extrait
{
    private static void Main(string[] args)
    {
        using (var cn = new SqlConnection(args[0]))
        {
            cn.Open();
            foreach (var ligne in File.ReadAllLines(args[2]))
            {
                var c = ligne.Split(';');
                using (var cmd = new SqlCommand("SELECT BRDRJ_DONNEES_XML FROM dbo.BORDEREAU_JAL WHERE BRDRJ_ID_BRDRJ = " + int.Parse(c[0]), cn))
                    File.WriteAllText(Path.Combine(args[1], c[0] + ".xml"),
                        new Extrait()._GenererXmlParution((string)cmd.ExecuteScalar(), "V02", int.Parse(c[1]), DateTime.Parse(c[2], CultureInfo.InvariantCulture), "3801"), new UTF8Encoding(false));
            }
        }
    }
}
