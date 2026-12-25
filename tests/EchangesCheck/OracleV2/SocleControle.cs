// LE SOCLE MINIMAL DE RIG v2 sous lequel tournent, SANS UNE LIGNE CHANGEE, DematPjControle.data.cs, DematPjControle.json.cs et AmiJson.cs (lot 31 du plan-9ec7f16d), et le
// programme qui les joue : « OracleControle <liste> <sortie> ». Chaque ligne de la liste est une demande : greffe, id, fichier, type, puis une societe (6 valeurs) ou des personnes
// (4 valeurs chacune), separees par des tabulations, chaque valeur en base 64 (« - » : absente). Le corps recopie DematCrefoPJ.controle.cs:145-160 et 198-207.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using AmiSystem;
using RIG.METIER;

namespace AmiSystem
{
    public static class AmiExtensions
    {
        public static string GetDescription(this Enum v) => v.GetType().GetField(v.ToString())?.GetCustomAttributes(typeof(DescriptionAttribute), false).Cast<DescriptionAttribute>().FirstOrDefault()?.Description ?? v.ToString();
        /// <summary>AmiString.cs:1209-1213.</summary>
        public static string RemoveEmptyLines(this string t) => string.Join("\n", t.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Where(l => !string.IsNullOrWhiteSpace(l)));
    }
    public static class AmiString { public static string CleanQuote(string s) => throw new NotSupportedException(); }
}

namespace RIG.SQL { }
namespace RIG.TOOLS
{
    public sealed class RigGreffe { public bool IsDev; public string CodeGreffeReel; public static RigGreffe GetGreffe(string c) => throw new NotSupportedException(); }
}
namespace RIG.METIER.Facture { public sealed class Rien { } }

namespace RIG.METIER
{
    /// <summary>DematPjControle.cs:29-47, recopie.</summary>
    public enum eTypeDataToControl
    {
        [Description("")] None,
        [Description("ACTST-S1")] StatutsConstitutifs,
        [Description("ACS-STAJ")] StatutsConstitutifsMisAJourSTAJ,
        [Description("ACTST-S11")] StatutsConstitutifsMisAJourS11,
        [Description("ACTST-S20")] StatutsConstitutifsMisAJourS20,
        [Description("ACTST-S38")] StatutsConstitutifsMisAJourS38,
        [Description("PJ_11")] CarteIdentite
    }
    public sealed class ValeurInt { public int Valeur; }
    public sealed class RigParametre { public ValeurInt PARAM_VALEUR_INT => throw new NotSupportedException(); public static RigParametre GetRigParametre(string n, string d, string g, string t) => throw new NotSupportedException(); }
    public sealed class RigParametreGreffeDematPjControle { public bool IsActivated; public int Version; public static RigParametreGreffeDematPjControle GetParam(string g) => throw new NotSupportedException(); }

    internal static class ProgrammeControle
    {
        private static int Main(string[] args)
        {
            Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
            foreach (var ligne in File.ReadAllLines(args[0]))
            {
                var v = ligne.Split('\t').Select(x => x == "-" ? null : Encoding.UTF8.GetString(Convert.FromBase64String(x))).ToArray();
                var type = DematPjControle.ConvertToTypeDataToControl(v[3]);
                var datas = new List<DematPjControle.DataToControl>();
                if (type == eTypeDataToControl.CarteIdentite)
                    for (var i = 4; i + 3 < v.Length; i += 4)
                        datas.Add(new DematPjControle.DataToControl(type) { Data = new DematPjControle.DataCarteIdentite { Nom = v[i], Prenoms = v[i + 1].Split(new[] { "; " }, StringSplitOptions.None).ToList(), Sexe = v[i + 2], DateNaissance = v[i + 3] == null ? (DateTime?)null : DateTime.Parse(v[i + 3]) } });
                else
                    datas.Add(new DematPjControle.DataToControl(type) { Data = new DematPjControle.DataStatutsConstitutifs { FormeJuridique = v[4], Duree = v[5], Denomination = v[6], AdresseSiegeSocial = v[7], Capital = v[8], DateClotureExercice = v[9] } });
                var demande = new DematPjControle.SendControle.DemandeControle { greffe = v[0], id = v[1], fichier = v[2], typePiece = type.ToString(), donneesAExtraire = datas.Select(DematPjControle.GetDataToExtract).ToList() };
                File.WriteAllText(Path.Combine(args[1], v[1] + ".json"), AmiJson.FormatJson(AmiJson.SerializeToJson(demande)));
            }
            return 0;
        }
    }
}
