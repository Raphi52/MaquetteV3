using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE BORDEREAU D'ENVOI D'UNE COMMANDE ET LA LISTE DES EDITIONS D'UN LOT (BORDEREAU_RIG, RECAP_CMD ; lot 12 du plan-9ec7f16d, 23/12/2026) : les etats REPORT_SQL
/// qui portent une requete. RIG v2 (Source\Outils\DLL\RigEditionLot2) :
///   - l'extraction (Extraction\PlugIn_E_REPORT_SQL.cs) joue la requete ecrite dans la demande d'edition (REQUETE_SQL, « #NUMERO_GROUPE# » = le groupe d'impression)
///     et en fait un XML, une ligne « demande_edition » par document du groupe ; le nombre de lignes devient le parametre NOMBRE_LIGNE_SQL ;
///   - la fusion (Fusion\FusionXML2HTML.cs) repete le bloc « REPORT_SQL.NOEUD » du modele pour chaque ligne, puis pose les parametres (<see cref="EtatsCommande.Poser"/>).
/// La V3 ne joue JAMAIS le SQL d'une demande d'edition : elle reconnait les requetes que RIG v2 ecrit, mot pour mot, et refait leur lecture. Une autre requete
/// (six bordereaux retouches a la main en septembre et octobre 2026, sur 4 407 depuis 2025) n'est pas fabriquee.
/// </summary>
public static class DocumentsCommande
{
    public const string Bordereau = "BORDEREAU_RIG", Liste = "RECAP_CMD";

    /// <summary>Les modeles repris.</summary>
    public static readonly IReadOnlyList<string> Modeles = [Bordereau, Liste];

    private static bool Repris(string modele) => Modeles.Contains(modele.Trim(), StringComparer.OrdinalIgnoreCase);

    // ------------------------------------------------------------------------------------------------------------- LES REQUETES DE RIG v2

    private const string Entete = "select  dmned_libelle_document as 'TYPE',dmned_nombre_exemplaire as 'NB_EXEMPLAIRE',";
    private const string Fin = "  else null end As PARAM from demande_edition where dmned_num_groupe = #NUMERO_GROUPE# and dbo.getparametreedition (dmned_parametre_generation, 'NUMERO_COMMANDE')='";

    /// <summary>La requete du bordereau d'un jugement, d'un etat ou (<paramref name="ordonnance"/>) d'une ordonnance : EdiTraitementCommande*.CreateEditionBordereauRIG.</summary>
    public static string RequeteBordereau(string suivi, bool ordonnance)
        => Entete + "Case dmned_libelle_document  when 'Jugement' then ' numéro ' + dbo.GetParametreEdition (dmned_parametre_generation, 'num_role')   + ' en date du '   + dbo.GetParametreEdition (dmned_parametre_generation, 'date_jugement')"
           + "  when 'Extrait KBIS' then   'de la société '   + dbo.GetParametreEdition (dmned_parametre_generation, 'denomination_sociale')   + ' - ('   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_gestion')   + ')'"
           + "  when 'Bilan' then   'de la société '   + dbo.GetParametreEdition (dmned_parametre_generation, 'denomination_sociale')   + ' - ('   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_gestion')   + ') pour l''année'   + dbo.GetParametreEdition (dmned_parametre_generation, 'annee')"
           + "  when 'Etat de faillite ou de non faillite' then   'de la société '   + dbo.GetParametreEdition (dmned_parametre_generation, 'requis')   + ' - (RCS : '   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_siren')   + ' : '   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_gestion')   + ')'"
           + "  when 'Etat d''inscription' then   '- (RCS : '   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_siren')   + ')'"
           + (ordonnance ? " when 'Commande ordonnance JC ou PDT en matière de procédure collective' then   '- (Affaire : '   + dbo.GetParametreEdition (dmned_parametre_generation, 'NUMERO_AFFAIRE')   + ' décision du : ' + dbo.GetParametreEdition (dmned_parametre_generation, 'DATE_DECISION')   + ')'" : "")
           + Fin + suivi.Replace("'", "''") + "'";

    /// <summary>La requete du bordereau d'un certificat de non-opposition (EdiTraitementCommandeNonOpposition).</summary>
    private static string RequeteNonOpposition(string suivi)
        => Entete + " Case  when DMNED_LIBELLE_DOCUMENT like '%certificat de non-opposition%' and  dbo.GetParametreEdition (dmned_parametre_generation, 'num_siren') is not null then '- (RCS : '   + dbo.GetParametreEdition (dmned_parametre_generation, 'num_siren')   + ')'"
           + Fin + suivi.Replace("'", "''") + "'";

    /// <summary>La requete de la liste des editions (PARAMETRE_EDITION « RECAP_CMD », PRMED_LISTE).</summary>
    private const string RequeteListe = "select ltrim (rtrim(dmned_designation_destinataire)) as  'NOM', Case dbo.GetParametreEdition (dmned_parametre_generation, 'CODE_MAQUETTE') when 'RPT_EXTRAIT'  then 'Report d''extrait' when 'RPT_ETAT_ENDETTEMENT' then 'Report d''état d''inscription'"
        + " when 'RPT_ETAT_FAILLITE' then 'Report d''état de faillite' when 'RPT_JUGEMENT' then 'Report d''état de faillite' else dmned_libelle_document end As 'LIBELLE_DOCUMENT', dmned_nombre_exemplaire as 'QUANTITE',"
        + " dbo.GetParametreEdition (dmned_parametre_generation, 'DATE_COMMANDE') as DATE_COMMANDE, isnull (isnull (dbo.GetParametreEdition (dmned_parametre_generation, 'NUM_GESTION'), dbo.GetParametreEdition (dmned_parametre_generation, 'NUM_SIREN')),"
        + " dbo.GetParametreEdition (dmned_parametre_generation, 'NUM_ROLE')) as NUM_DOSSIER, Case dbo.GetParametreEdition (dmned_parametre_generation, 'ORIGINE') when '2'  then 'Infogreffe' when '4'  then 'Site local' when '8'  then 'borne d''acceuil' when '16' then 'Minitel' end As 'ORIGINE',"
        + " dbo.GetParametreEdition (dmned_parametre_generation, 'NUMERO_COMMANDE') as 'NUMERO_COMMANDE' from demande_edition where dmned_num_groupe = #NUMERO_GROUPE# and not DMNED_CODE_MAQUETTE like 'BORDEREAU_%' and not DMNED_CODE_MAQUETTE = 'RECAP_CMD' order by dmned_num_ordre_groupe";

    private static readonly Regex Suivi = new(@"'NUMERO_COMMANDE'\)='((?:[^']|'')*)'$", RegexOptions.CultureInvariant);

    private enum Forme { Bordereau, NonOpposition, Liste }

    /// <summary>La forme de la requete de cette edition et son numero de commande ; null : une requete que la V3 ne connait pas.</summary>
    private static (Forme Forme, string Commande)? Reconnaitre(string requete)
    {
        static string Net(string s) => Regex.Replace(s, @"\s+", " ").Trim();
        var r = Net(requete);
        if (r == Net(RequeteListe)) return (Forme.Liste, "");
        if (Suivi.Match(r) is not { Success: true } m) return null;
        var commande = m.Groups[1].Value.Replace("''", "'");
        if (r == Net(RequeteBordereau(commande, false)) || r == Net(RequeteBordereau(commande, true))) return (Forme.Bordereau, commande);
        return r == Net(RequeteNonOpposition(commande)) ? (Forme.NonOpposition, commande) : null;
    }

    private static string Requete(MoteurModelesHtml.Edition e) => e.Parametres.GetValueOrDefault("REQUETE_SQL") ?? e.Parametres.GetValueOrDefault("SQL") ?? "";

    // ------------------------------------------------------------------------------------------------------------- LES DONNEES

    /// <summary>Le XML de l'etat : une ligne « demande_edition » par document, ses colonnes en attributs (une colonne nulle n'y est pas : FOR XML AUTO) ; null si la
    /// requete n'est pas une de celles de RIG v2. Une edition que la V3 n'a pas encore mise dans un groupe d'impression prend les documents de sa propre demande : le groupe
    /// n'y ajoute rien, puisque la requete ne garde que la meme commande.</summary>
    public static async Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        if (Reconnaitre(Requete(e)) is not { } q) return null;
        var parDemande = q.Forme != Forme.Liste && e.Groupe.Length == 0 && e.IdDemande is not null;
        // L'ordre : celui du groupe pour la liste ; le bordereau n'en demande pas, RIG v2 rend les documents dans l'ordre de leur creation.
        await using var cmd = new SqlCommand($"""
            SELECT DMNED_LIBELLE_DOCUMENT, DMNED_NOMBRE_EXEMPLAIRE, DMNED_DESIGNATION_DESTINATAIRE, DMNED_CODE_MAQUETTE, CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION)
            FROM v2.DEMANDE_EDITION WHERE {(parDemande ? "DMNED_ID_DMND = @d" : "DMNED_NUM_GROUPE = @g")} ORDER BY {(q.Forme == Forme.Liste ? "DMNED_NUM_ORDRE_GROUPE, " : "")}DMNED_ID_DMNED
            """, cn);
        if (parDemande) cmd.Parameters.AddWithValue("@d", e.IdDemande!.Value); else cmd.Parameters.AddWithValue("@g", e.Groupe);
        var doc = new XmlDocument();
        doc.AppendChild(doc.CreateXmlDeclaration("1.0", "ISO-8859-1", null));
        var racine = doc.AppendChild(doc.CreateElement("DOCUMENT"))!;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string? T(int i) => r.IsDBNull(i) ? null : r.GetString(i);
            var (libelle, parametres) = (T(0), T(4));
            var nombre = r.IsDBNull(1) ? null : Convert.ToString(r[1], CultureInfo.InvariantCulture);
            string? P(string cle) => Parametre(parametres, cle);
            // Une comparaison a une valeur nulle n'est ni vraie ni fausse : une edition sans maquette n'est pas dans la liste.
            if (q.Forme == Forme.Liste ? T(3) is not { } maquette || maquette.StartsWith("BORDEREAU", StringComparison.OrdinalIgnoreCase) && maquette.Length > 9 || Egal(maquette, Liste) : !Egal(P("NUMERO_COMMANDE"), q.Commande)) continue;
            var ligne = doc.CreateElement("demande_edition");
            void Poser(string nom, string? valeur) { if (valeur is not null) ligne.SetAttribute(nom, valeur); }
            if (q.Forme == Forme.Liste)
            {
                Poser("NOM", T(2)?.Trim(' '));
                Poser("LIBELLE_DOCUMENT", P("CODE_MAQUETTE")?.TrimEnd().ToUpperInvariant() switch
                {
                    "RPT_EXTRAIT" => "Report d'extrait", "RPT_ETAT_ENDETTEMENT" => "Report d'état d'inscription", "RPT_ETAT_FAILLITE" or "RPT_JUGEMENT" => "Report d'état de faillite", _ => libelle,
                });
                Poser("QUANTITE", nombre);
                Poser("DATE_COMMANDE", P("DATE_COMMANDE"));
                Poser("NUM_DOSSIER", P("NUM_GESTION") ?? P("NUM_SIREN") ?? P("NUM_ROLE"));
                Poser("ORIGINE", P("ORIGINE")?.TrimEnd() switch { "2" => "Infogreffe", "4" => "Site local", "8" => "borne d'acceuil", "16" => "Minitel", _ => null });
                Poser("NUMERO_COMMANDE", P("NUMERO_COMMANDE"));
            }
            else
            {
                Poser("TYPE", libelle);
                Poser("NB_EXEMPLAIRE", nombre);
                Poser("PARAM", q.Forme == Forme.NonOpposition
                    ? (libelle ?? "").Contains("certificat de non-opposition", StringComparison.OrdinalIgnoreCase) ? Joindre("- (RCS : ", P("num_siren"), ")") : null
                    : Precision(libelle, P));
            }
            racine.AppendChild(ligne);
        }
        return doc;
    }

    /// <summary>La precision d'un document sur le bordereau, selon son libelle.</summary>
    private static string? Precision(string? libelle, Func<string, string?> p) => libelle?.TrimEnd().ToLowerInvariant() switch
    {
        "jugement" => Joindre(" numéro ", p("num_role"), " en date du ", p("date_jugement")),
        "extrait kbis" => Joindre("de la société ", p("denomination_sociale"), " - (", p("num_gestion"), ")"),
        "bilan" => Joindre("de la société ", p("denomination_sociale"), " - (", p("num_gestion"), ") pour l'année", p("annee")),
        "etat de faillite ou de non faillite" => Joindre("de la société ", p("requis"), " - (RCS : ", p("num_siren"), " : ", p("num_gestion"), ")"),
        "etat d'inscription" => Joindre("- (RCS : ", p("num_siren"), ")"),
        "commande ordonnance jc ou pdt en matière de procédure collective" => Joindre("- (Affaire : ", p("NUMERO_AFFAIRE"), " décision du : ", p("DATE_DECISION"), ")"),
        _ => null,
    };

    /// <summary>La concatenation de SQL Server : une partie nulle rend le tout nul.</summary>
    private static string? Joindre(params string?[] parties) => parties.Any(p => p is null) ? null : string.Concat(parties);

    private static bool Egal(string? a, string b) => a is not null && a.TrimEnd().Equals(b.TrimEnd(), StringComparison.OrdinalIgnoreCase);

    /// <summary>dbo.GetParametreEdition : la valeur d'un parametre, cherchee dans le texte de la liste ; null s'il n'y est pas.</summary>
    internal static string? Parametre(string? liste, string cle)
    {
        if (liste is null) return null;
        var marque = $" {cle}=\"";
        var debut = liste.IndexOf(marque, StringComparison.OrdinalIgnoreCase);
        if (debut < 0) return null;
        debut += marque.Length;
        var fin = liste.IndexOf("\" ", debut, StringComparison.Ordinal);
        return fin < 0 ? null : Conversions.Aggregate(liste[debut..fin], (s, c) => s.Replace(c.De, c.En, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>dbo.ConversionChaine, dans son ordre, ses defauts compris : « &amp;quot; » garde son point-virgule, « &amp;lt; » n'est pas traduit.</summary>
    private static readonly (string De, string En)[] Conversions =
    [
        ("&gt;", ">"), ("&apos", "'"), ("&quot", "\""), ("&tab", "CHAR(9)"), ("&#x20AC;", "€"), ("&nbsp;", " "), ("&deg;", "°"), ("&ccedil", "ç"), ("&iuml;", "ï"), ("&euml;", "ë"), ("&eacute;", "é"),
        ("&egrave;", "è"), ("&icirc;", "î"), ("&ecirc;", "ê"), ("&agrave;", "à"), ("&acirc;", "â"), ("&ucirc;", "û"), ("&micro;", "µ"), ("&pound;", "£"), ("&#x25;", "%"), ("&amp;", "&"),
    ];

    // ------------------------------------------------------------------------------------------------------------- LE DOCUMENT

    private const string Noeud = "<!--REPORT_SQL.NOEUD:";
    private static readonly Regex ValeurLigne = new("<!--REPORT_SQL\\.(?:VALEUR|PARAMETRE):([^>]+)-->", RegexOptions.CultureInvariant);

    /// <summary>FusionXML2HTML.fusionContenuXml : le texte est coupe a chaque marque de noeud, ouvrante ou fermante, et chaque morceau est repete pour chaque ligne de ce
    /// nom -- y compris celui qui SUIT la marque fermante, la fin du document. Sans aucune ligne, les deux disparaissent.</summary>
    private static string Repeter(string corps, XmlDocument flux)
    {
        var morceaux = corps.Split(Noeud);
        var sortie = new StringBuilder(morceaux[0]);
        foreach (var morceau in morceaux.Skip(1))
        {
            var fin = morceau.IndexOf("-->", StringComparison.Ordinal);
            if (fin <= 0) { sortie.Append(morceau); continue; }
            var (nom, texte) = (morceau[..fin].TrimStart('/').Trim(), morceau[(fin + 3)..]);
            foreach (var ligne in flux.DocumentElement!.ChildNodes.OfType<XmlElement>().Where(l => l.Name.Equals(nom, StringComparison.OrdinalIgnoreCase)))
                sortie.Append(ValeurLigne.Replace(texte, m => ligne.GetAttribute(m.Groups[1].Value) is { Length: > 0 } v ? EtatsCommande.Valeur(v) : m.Value));
        }
        return sortie.ToString();
    }

    /// <summary>Le modele <paramref name="m"/>, ses lignes repetees et ses parametres poses.</summary>
    public static MoteurModelesHtml.Modele Remplir(MoteurModelesHtml.Modele m, XmlDocument flux, IReadOnlyDictionary<string, string> parametres)
    {
        var tous = new Dictionary<string, string>(parametres, StringComparer.Ordinal)
        {
            ["NOMBRE_LIGNE_SQL"] = flux.DocumentElement!.ChildNodes.Count.ToString(CultureInfo.InvariantCulture),
        };
        return EtatsCommande.Poser(m with { Corps = Repeter(m.Corps, flux), Entete = m.Entete is null ? null : Repeter(m.Entete, flux) }, tous);
    }

    /// <summary>Le XML vide que la fusion generale attend : ces modeles n'ont aucun champ d'etape.</summary>
    public static readonly XmlDocument SansEtape = Vide();

    private static XmlDocument Vide()
    {
        var doc = new XmlDocument();
        doc.AppendChild(doc.CreateElement("DOCUMENT"));
        return doc;
    }

    /// <summary>« Visualiser » d'un bordereau ou d'une liste que RIG v2 n'a pas produits, date de <paramref name="maintenant"/> ; null : la V3 ne le fabrique pas.</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int id, DateTime maintenant, CancellationToken ct)
    {
        if (await MoteurModelesHtml.EditionAsync(cn, id, ct, type: EtatsCommande.TypeGeneration) is not { } e || !Repris(e.Maquette)) return null;
        if (await MoteurModelesHtml.ModeleAsync(cn, e.Maquette, ct) is not { } modele || await FluxAsync(cn, e, ct) is not { } flux) return null;
        var d = MoteurModelesHtml.Fabriquer(Remplir(modele, flux, e.Parametres), SansEtape, await MoteurModelesHtml.ContexteAsync(cn, e, maintenant, ct));
        return new DocumentEdition(MoteurModelesHtml.NomFichier(e.Libelle.Length > 0 ? e.Libelle : e.Maquette), null, d.Octets);
    }

    /// <summary>Parmi <paramref name="ids"/>, les bordereaux et listes non produits que la V3 fabrique.</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT DMNED_ID_DMNED, CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION) FROM v2.DEMANDE_EDITION
            WHERE DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND DMNED_NUM_DOCUMENT_EDITION IS NULL AND DMNED_TYPE_GENERATION = '{EtatsCommande.TypeGeneration}'
              AND DMNED_CODE_MAQUETTE IN ('{Bordereau}', '{Liste}')
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            if (MoteurModelesHtml.ListeParametres(r.IsDBNull(1) ? "" : r.GetString(1)) is var p && Reconnaitre(p.GetValueOrDefault("REQUETE_SQL") ?? p.GetValueOrDefault("SQL") ?? "") is not null) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }
}
