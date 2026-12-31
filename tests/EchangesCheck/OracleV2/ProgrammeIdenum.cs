// Appel : OracleIdenum <adresse du faux service> <liste> <sortie>. Une ligne de <liste> : siren, nom, prenom, naissance (aaaa-mm-jj), telephone, courriel, separes par des tabulations ;
// une ligne de <sortie> : « compte|identifiant|erreur », ce que WSIdNum.GetMonIdenum de RIG v2 a pose sur le destinataire.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using InfogreffeWebService.IDENUM;
using RIG.IDNUM;

internal sealed class Destinataire : IIdNumObjet
{
    public string Siren { get; set; }
    public string NomNaissance { get; set; }
    public string PremierPrenom { get; set; }
    public DateTime DateNaissance { get; set; }
    public string Email { get; set; }
    public string Telephone { get; set; }
    public bool? HasUserAccount { get; set; }
    public string Guid { get; set; }
    public string UserID => "";
    public string Erreur { get; set; }
}

internal static class Programme
{
    private static void Main(string[] args)
    {
        RIG.TOOLS.GreffeBDDuBanc.Url = args[0];
        var sorties = new List<string>();
        foreach (var ligne in File.ReadAllLines(args[1]))
        {
            var c = ligne.Split('\t');
            var d = new Destinataire { Siren = c[0], NomNaissance = c[1], PremierPrenom = c[2], DateNaissance = c[3] == "" ? DateTime.MinValue : DateTime.Parse(c[3]), Telephone = c[4], Email = c[5] };
            WSIdNum.ClearCache();
            WSIdNum.GetMonIdenum("3801", d);
            sorties.Add((d.HasUserAccount == true ? "1" : "0") + "|" + d.Guid + "|" + d.Erreur);
        }
        File.WriteAllLines(args[2], sorties);
    }
}
