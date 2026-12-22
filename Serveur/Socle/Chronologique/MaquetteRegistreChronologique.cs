using System.Text;
using static RigV3.Serveur.Socle.Arrivees.MaquetteRegistre;

namespace RigV3.Serveur.Socle.Chronologique;

/// <summary>
/// LA MAQUETTE WORD DU REGISTRE CHRONOLOGIQUE (SED-018, lot 16 du plan-78e3a1ea). Celle de RIG v2 (LCHRORC_3_IMP, ULT_R9CREG.cls) est un
/// etat de son moteur VB6, que la V3 n'a pas : la V3 en donne une, au format des maquettes .docx des greffes, que le moteur commun fusionne
/// (MoteurEditions, lot 1). Posee dans la base du greffe a la premiere edition si elle n'y est pas ; un greffe qui la remplace par la
/// sienne (meme code) garde la sienne. Ecrite avec les aides de la maquette du registre des arrivees (lot 6), sans les recopier.
///
/// SES CHAMPS (le flux de RegistreChronologique.Flux) : en tete, le titre et le numero du registre, le greffe (TypeEtNomGreffeMin), la
/// suite (le registre qu'il continue), sa periode exacte, ses premier et dernier numeros, le nombre de formalites et les rattrapees ; une
/// ligne de tableau par etape « Formalite » (region TableStart:Formalite) ; puis les numeros sans formalite et leur motif (region
/// TableStart:Manquant, retiree par le moteur quand il n'y en a pas) ; au pied, « page X / Y ». Paysage A4.
/// </summary>
internal static class MaquetteRegistreChronologique
{
    /// <summary>Le code de la maquette (v2.MAQUETTE.MQTT_CODE_MAQUETTE, 40 caracteres au plus) et son libelle (32 au plus).</summary>
    internal const string Code = "RIGV3_REGISTRE_CHRONOLOGIQUE", Libelle = "Registre chronologique";

    /// <summary>Les colonnes des formalites : titre, ULT de l'operation « Formalite », largeur (vingtiemes de point).</summary>
    internal static readonly (string Titre, string Ult, int Largeur)[] Colonnes =
    [
        ("N° chrono", "Numero", 1700), ("Date de la formalité", "Date", 2600), ("Inscription", "Type", 3400), ("N° de gestion", "Gestion", 1900),
        ("Dénomination", "Denomination", 4300), ("Note", "Note", 1200),
    ];

    /// <summary>Les colonnes des numeros sans formalite.</summary>
    internal static readonly (string Titre, string Ult, int Largeur)[] ColonnesManquants = [("N° chrono", "Numero", 1700), ("Motif", "Motif", 8000)];

    /// <summary>La maquette .docx.</summary>
    internal static byte[] Docx()
    {
        var corps = new StringBuilder();
        corps.Append(P(R("Registre chronologique du RCS", gras: true, taille: 32), "center"));
        corps.Append(P(Champ("Registre-Registre-Titre"), "center"));
        corps.Append(P(R("N° ", gras: true) + Champ("Registre-Registre-Numero"), "center"));
        corps.Append(P(Champ("TypeEtNomGreffeMin"), "center"));
        corps.Append(P(Champ("Registre-Registre-Suite")));
        corps.Append(P(R("Période : ", gras: true) + R("du ") + Champ("Registre-Registre-Du") + R(" au ") + Champ("Registre-Registre-Au")));
        corps.Append(P(R("Numéros chronologiques : ", gras: true) + R("du ") + Champ("Registre-Registre-Premier") + R(" au ") + Champ("Registre-Registre-Dernier")
                       + R(" — ") + Champ("Registre-Registre-Nombre")));
        corps.Append(P(Champ("Registre-Registre-Rattrapees")));
        corps.Append(P(R("Édité le ") + Champ("Registre-Registre-EditeLe") + R(" par ") + Champ("Registre-Registre-Par")));
        Tableau(corps, Colonnes, "Formalite");
        corps.Append(P(""));
        // Le titre vient du flux (« … : aucun. » quand il n'y en a pas) ; le tableau n'a pas de ligne de titres : sans numero, le moteur
        // retire sa seule ligne et rien n'en reste (relu le 21/12/2026 : un en-tete seul restait sous un titre sans objet).
        corps.Append(P(Champ("Registre-Registre-Manquants")));
        Tableau(corps, ColonnesManquants, "Manquant", titres: false);
        corps.Append(P(""));
        var pied = P(R("Registre chronologique n° ") + Champ("Registre-Registre-Numero") + R(" — page ") + Page("PAGE") + R(" / ") + Page("NUMPAGES"), "right");
        return Paquet(corps.ToString(), pied);
    }

    /// <summary>Un tableau : la ligne des titres (<paramref name="titres"/>), puis la ligne repetee par etape <paramref name="region"/>
    /// (champs region-region-ULT).</summary>
    // fix-ok: fichier NEUF (lot 16) ; 3e passe = un defaut vu en relisant le PDF de 7 pages (en-tete du tableau des numeros sans formalite
    // reste seul quand il n'y en a aucun), pas un correctif a l'aveugle.
    private static void Tableau(StringBuilder corps, (string Titre, string Ult, int Largeur)[] colonnes, string region, bool titres = true)
    {
        corps.Append("<w:tbl><w:tblPr><w:tblStyle w:val=\"Grille\"/><w:tblW w:w=\"0\" w:type=\"auto\"/></w:tblPr><w:tblGrid>");
        foreach (var c in colonnes) corps.Append($"<w:gridCol w:w=\"{c.Largeur}\"/>");
        corps.Append("</w:tblGrid>");
        if (titres)
        {
            corps.Append("<w:tr>");
            foreach (var c in colonnes) corps.Append(Cellule(c.Largeur, R(c.Titre, gras: true)));
            corps.Append("</w:tr>");
        }
        corps.Append("<w:tr>");
        for (var i = 0; i < colonnes.Length; i++)
        {
            var c = colonnes[i];
            var contenu = (i == 0 ? Champ($"TableStart:{region}") : "") + Champ($"{region}-{region}-{c.Ult}")
                          + (i == colonnes.Length - 1 ? Champ($"TableEnd:{region}") : "");
            corps.Append(Cellule(c.Largeur, contenu));
        }
        corps.Append("</w:tr></w:tbl>");
    }
}
