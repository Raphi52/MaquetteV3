using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE MOTEUR DES MODELES « RIG .html » DE RIG v2, refait par la V3 (lot 1 du plan-e9308773, 19/12/2026). 690 des 717 modeles MAQUETTE prioritaires
/// sont de ce type (docs/reconstruction/couverture-v2/editions.md, section 2). Ce que RIG v2 fait, lu dans ses sources :
///   [MAQ] le modele : la ligne MAQUETTE (MQTT_TYPE_MAQUETTE = RIG) nomme un document de GED_RIG (MQTT_NUM_DOCUMENT), une archive ZIP de
///         « maquette.html », sa forme compilee « maquette.ht2 » (celle que la fusion lit) et le dossier « maquette_fichiers » (en-tete et pied
///         « header.ht2 », images, theme). DemandeEdition.Maquette (RigMetier\Edition\DemandeEdition.cs:769-780) ; le .docx de MQTT_NUM_DOCUMENT_DOCX
///         ne sert que si MQTT_USE_DOCX (Maquette.IsUseDocx, RigMetier\Maquette\Maquette.cs:167-183) : fusion Aspose, refaite par ModelesWord.
///   [FLX] les donnees : un XML « DOCUMENT / ETAPE / OPERATION / ULT (LIBELLE, VALEUR) » que l'extraction pose en GED (DMNED_NUM_DOCUMENT_FLUX) :
///         un greffon C# de PROC_ProcessusEditionLot2 (Extraction\PlugIn_E_&lt;processus&gt;.cs) ou le moteur C++ des processus
///         (RigMoteurCPP\MoteurCPP.cs:273-327, GenererFichierDonneesLot2). La V3 le fabrique depuis SA base : <see cref="FluxModelesHtml"/>.
///   [FUS] la fusion (RigEditionLot2\FusionOld\FusionRig.cs:30-62 et :76-330, choisie par Fusion\FusionRig.cs:50-54 pour un modele .ht2) :
///         « {~ etape ~ … ~} » se repete pour chaque ETAPE du XML de ce LIBELLE, « {¤ operation ¤ … ¤} » pour chaque OPERATION, « [ult] » prend la
///         VALEUR de l'ULT (FusionPartage.FiltrerValue : « | » et ;cr;;lf; deviennent des retours a la ligne) ; une etape ou une operation absente du
///         XML disparait ; les « [x] » restants s'effacent. Puis les balises du greffe et de la demande (FusionOld\FusionPartage.cs:19-111 :
///         (NomMin), (VilleMaj), (TypeEtNomGreffeMin), (Date), (AdresseDestinataire)…), les images (%%LOGO%%, %%SCEAU%% : ELEMENT_FUSION, :140-200),
///         les balises speciales « (=chemin) » lues dans DMND_INTERROMPU (:268-327) et les DataMatrix « {# hauteur, code #} » (:358-399).
///   [ENT] l'en-tete et le pied (« maquette_fichiers/header.ht2 ») sont fusionnes de meme avec le meme XML (Generation\PlugIn_G_FUSION_RIG.cs:82-110),
///         et les fichiers du modele (hors .ht2) l'accompagnent.
///   [RND] le rendu : le HTML fusionne est ecrit « maquette.doc » et le service Word de RIG v2 le passe en Word 97 (RigMessageWord.SendDemandePassageEnDOC,
///         ServiceWord\ThreadWord.cs:270-279 : Word ouvre le HTML, Aspose l'enregistre en .doc) ; le .doc va en GED (DMNED_NUM_DOCUMENT_EDITION), puis a
///         l'impression ou au courriel. La V3 rend le meme HTML en une seule piece : une archive web MHTML (RFC 2557 ; le format « page web a fichier
///         unique » de Word) qui porte l'en-tete et les images, nommee « .doc » : le Word du poste l'ouvre comme RIG v2 ouvrait le HTML
///         (Pont/ApercuEditionPlan.cs, ConversionWord : apercu en PDF, « Ouvrir » dans Word).
/// ECART NOMME : une balise speciale « (Classe.Propriete=chemin) » (une classe de RigMetier appelee par reflexion) n'est pas refaite : le document n'est
/// pas fabrique (<see cref="NonRepris"/>). Aucun des 896 modeles de RIG_DEV n'en porte (mesure du 22/12/2026) ; les 144 qui portent un code carre
/// (« {# 40, [code DataMatrixDebut]#} ») sont fabriques depuis cette date (<see cref="CodesCarres"/>).
/// </summary>
public static class MoteurModelesHtml
{
    static MoteurModelesHtml() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>Le type de generation des editions de ces modeles (DemandeEdition.eTypeGeneration.FUSION_RIG).</summary>
    public const string TypeGeneration = "FUSION_RIG";

    /// <summary>L'encodage des modeles et du document (File.ReadAllText / WriteAllText en Encoding.Default de RIG v2 : windows-1252).</summary>
    public static Encoding Ansi => Encoding.GetEncoding(1252);

    /// <summary>La hauteur d'une image fusionnee (FusionPartage.HAUTEUR_SCEAU).</summary>
    public const int HauteurImage = 90;

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Un modele : son code, le nom de son fichier (« maquette.html »), le texte de son .ht2, celui de son en-tete (header.ht2) s'il en a un et
    /// le nom de l'en-tete fusionne (header.htm ou header.html), les autres fichiers de son dossier « _fichiers » (hors .ht2).</summary>
    public sealed record Modele(string Code, string Nom, string Corps, string? Entete, string NomEntete, IReadOnlyList<Fichier> Fichiers)
    {
        /// <summary>RIG v2 imprime ce modele avec sa version Word (MQTT_USE_DOCX, 662 des 904 modeles de RIG_DEV) : sa fusion Word retrouve un champ sans regarder les
        /// majuscules, les espaces ni les « _ » (EtapeMailMergeDataSource, <see cref="FusionMaquette"/>), celle des modeles .html a la lettre pres (FusionRig.cs:132-172).
        /// Vrai aussi pour un courrier cree dans la V3. fix-ok: cause lue le 23/12/2026 (conv-3072) : LOT2_IP_PV_OPPO ecrit « [adresse] » dans ses deux versions, la donnee
        /// s'appelle « Adresse » ; RIG v2 imprimait l'adresse des parties, la V3 non.</summary>
        public bool Souple { get; init; }

        /// <summary>Le greffe a change son texte dans la V3 (ecran « Modèles de courriers ») : c'est ce texte qui s'imprime, pas la version Word de RIG v2.</summary>
        public bool Change { get; init; }

        /// <summary>Le dossier des fichiers du document (« maquette_fichiers »), comme AmiSystem.ChangeExtension(fichier, "_fichiers").</summary>
        public string Dossier => Path.GetFileNameWithoutExtension(Nom) + "_fichiers";
    }

    public sealed record Fichier(string Nom, byte[] Octets);

    /// <summary>Une image de fusion du greffe (ELEMENT_FUSION) : %%REFERENCE%% dans un modele.</summary>
    public sealed record ElementFusion(string Reference, string Version, bool ParDefaut, string NomFichier, byte[] Octets);

    /// <summary>Ce que la fusion prend hors du XML : les parametres d'edition du greffe (RigGreffe.ParamEdition, cles « NomMin »…), ceux de la demande
    /// d'edition (DemandeEditionPourServices.TousParametres : DESIGNATION_DESTINATAIRE, ADRESSE_POSTALE_DESTINATAIRE, DATE_GENERATION, ELEMENT_GEN_x…),
    /// les images du greffe, le XML DMND_INTERROMPU de la demande (null : la demande d'edition n'a pas de demande), la date de generation et le
    /// nombre d'occurrences au plus d'une etape ou d'une operation (NB_MAX_OPE_ET_ETP_&lt;processus&gt;, 100 par defaut).</summary>
    public sealed record Contexte(IReadOnlyDictionary<string, string> Greffe, IReadOnlyDictionary<string, string> Parametres,
                                  IReadOnlyDictionary<string, ElementFusion> Elements, string? Interrompu, bool AvecDemande, DateTime Maintenant,
                                  int Max = 100);

    /// <summary>Le document fabrique : l'archive web (« .doc »), le HTML du corps et celui de l'en-tete fusionnes.</summary>
    public sealed record Document(byte[] Octets, string Corps, string? Entete);

    /// <summary>Ce que la V3 ne refait pas dans un modele (null : rien) -- voir l'ecart nomme du resume.</summary>
    public static string? NonRepris(Modele m)
    {
        foreach (var texte in new[] { m.Corps, m.Entete ?? "" })
        {
            foreach (Match s in BaliseSpeciale.Matches(texte))
                if (s.Groups[1].Value.Length > 0) return $"balise speciale « {s.Value} » (classe de RigMetier appelee par reflexion)";
        }
        return null;
    }

    /// <summary>Les ULT qu'un modele lit : (etape, operation, ult) de chaque « [ult] » d'une operation « {¤ … ¤} » d'une etape « {~ … ~} », dans
    /// le corps puis l'en-tete, decoupes comme la fusion les decoupe.</summary>
    public static IReadOnlyList<(string Etape, string Operation, string Ult)> References(Modele m)
    {
        var refs = new List<(string, string, string)>();
        foreach (var texte in new[] { m.Corps, m.Entete ?? "" })
        {
            var first = true;
            foreach (var txtEtape in texte.Replace("(Sceau)", "%%Sceau%%", StringComparison.Ordinal).Replace("{~", "µ", StringComparison.Ordinal).Split('µ'))
            {
                if (first || !txtEtape.Contains('~') || txtEtape.Split('~').Length < 2) { first = false; continue; }
                var etape = txtEtape.Split('~')[0].Trim();
                foreach (var txtOperation in txtEtape.Split('~')[1].Replace("{¤", "µ", StringComparison.Ordinal).Split('µ'))
                {
                    if (!txtOperation.Contains('¤') || txtOperation.Split('¤').Length < 2) continue;
                    var operation = txtOperation.Split('¤')[0].Trim();
                    foreach (Match u in CrochetsSansBalise.Matches(txtOperation.Split('¤')[1]))
                    {
                        var ult = u.Value[1..^1];
                        if (!ult.StartsWith("if ", StringComparison.Ordinal) && ult != "endif") refs.Add((etape, operation, ult));
                    }
                }
            }
        }
        return refs;
    }

    // ------------------------------------------------------------------------------------------------------------- FUSION (FusionOld\FusionRig.cs)

    /// <summary>Le modele <paramref name="m"/> fusionne avec le XML <paramref name="flux"/> : l'archive web du document.</summary>
    public static Document Fabriquer(Modele m, XmlDocument flux, Contexte c)
    {
        var (corps, entete, fichiers) = Remplir(m, flux, c);
        corps = CodesCarres(corps, false, fichiers, m.Dossier);
        if (entete is not null) entete = CodesCarres(entete, true, fichiers, m.Dossier);
        corps = CodeBarre128.DansHtml(corps, false, fichiers, m.Dossier);
        if (entete is not null) entete = CodeBarre128.DansHtml(entete, true, fichiers, m.Dossier);
        return new Document(Mhtml(m, corps, entete, fichiers), corps, entete);
    }

    /// <summary>Le corps et l'en-tete fusionnes, et les fichiers qui les accompagnent : ce que <see cref="Fabriquer"/> met en archive web, et que
    /// l'ecran « Modèles de courriers » montre et imprime lui-meme (<see cref="ModelesCourriers"/>).</summary>
    internal static (string Corps, string? Entete, List<Fichier> Fichiers) Remplir(Modele m, XmlDocument flux, Contexte c)
    {
        var fichiers = new List<Fichier>();
        var corps = Generer(m.Corps, flux, c, false, fichiers, m);
        string? entete = null;
        if (m.Entete is not null)
        {
            // [ENT] PlugIn_G_FUSION_RIG.cs:86-95 : les fichiers du modele (hors .ht2) ne sont recopies que s'il a un en-tete.
            // L'en-tete fusionne remplace le header.htm(l) du modele (PlugIn_G_FUSION_RIG.cs:96-109 l'ecrit par-dessus la copie).
            foreach (var f in m.Fichiers)
                if (!f.Nom.Equals(m.NomEntete, StringComparison.OrdinalIgnoreCase) && !fichiers.Any(x => x.Nom.Equals(f.Nom, StringComparison.OrdinalIgnoreCase)))
                    fichiers.Add(f);
            entete = Generer(m.Entete, flux, c, true, fichiers, m);
        }
        return (corps, entete, fichiers);
    }

    /// <summary>Le modele sans dossier : les balises du greffe et les images posees, les etapes, operations et « [ult] » laisses tels quels
    /// (l'ecran « Modèles de courriers » y montre le nom de chaque champ).</summary>
    internal static (string Corps, string? Entete, List<Fichier> Fichiers) SansDossier(Modele m, Contexte c)
    {
        var fichiers = new List<Fichier>();
        string Poser(string texte, bool entete)
            => Images(Balises(texte.Replace("(Sceau)", "%%Sceau%%", StringComparison.Ordinal), c), entete, c, fichiers, m.Dossier);
        return (Poser(m.Corps, false), m.Entete is null ? null : Poser(m.Entete, true), fichiers);
    }

    /// <summary>FusionRig.Generer (FusionOld\FusionRig.cs:30-62) : fusion, balises, images, balises speciales, DataMatrix. Les images vont dans
    /// <paramref name="fichiers"/>, sous leur nom dans le dossier des fichiers du document.</summary>
    private static string Generer(string ht2, XmlDocument flux, Contexte c, bool entete, List<Fichier> fichiers, Modele m)
    {
        var s = Fusionner(ht2, flux, c.Max, m.Souple);
        s = Balises(s, c);
        s = Images(s, entete, c, fichiers, m.Dossier);
        if (c.AvecDemande) s = BalisesSpeciales(s, c.Interrompu);
        return s;
    }

    /// <summary>FusionRig.fusionner (FusionOld\FusionRig.cs:76-130), a l'identique, bizarreries comprises (les separateurs « µ » des Split).
    /// <paramref name="souple"/> : <see cref="Modele.Souple"/>.</summary>
    public static string Fusionner(string maquette, XmlDocument flux, int max = 100, bool souple = false)
    {
        var texteMaquette = maquette.Replace("(Sceau)", "%%Sceau%%", StringComparison.Ordinal);
        var builder = new StringBuilder();
        var lsEtape = texteMaquette.Replace("{~", "µ", StringComparison.Ordinal).Split('µ');
        var first = true;
        foreach (var txtEtape in lsEtape)
        {
            if (first || !txtEtape.Contains('~') || txtEtape.Split('~').Length < 2)
            {
                builder.Append(txtEtape);
                first = false;
                continue;
            }
            var nomEtape = txtEtape.Split('~')[0];
            var contenuEtape = txtEtape.Split('~')[1];
            var j = 0;
            while (j >= 0 && j < max)
            {
                var tmp = new StringBuilder();
                var lsOperation = contenuEtape.Replace("{¤", "µ", StringComparison.Ordinal).Split('µ');
                var etapeCourante = EtapeParNom(nomEtape, flux, j);
                var ordreXml = etapeCourante?.Attributes?["CONSERVER_ORDRE_XML"]?.Value == "1";
                var rempli = ordreXml ? EtapeAvecOrdreXml(max, flux, nomEtape, j, tmp, lsOperation, souple)
                                      : EtapeSansOrdreXml(max, flux, nomEtape, j, tmp, lsOperation, souple);
                if (!rempli) j = -2;
                else builder.Append(tmp);
                j++;
            }
            var apres = txtEtape.Replace("~}", "µ", StringComparison.Ordinal).Split('µ');
            if (apres.Length > 1) builder.Append(apres[1]);
        }
        return builder.ToString();
    }

    private static IEnumerable<XmlNode> Enfants(XmlNode n) => n.ChildNodes.Cast<XmlNode>();

    private static string Libelle(XmlNode n) => n.Attributes?["LIBELLE"]?.Value ?? "";

    /// <summary>Le nom d'un champ sans blancs ni « _ » (Word coupe les noms longs par un retour a la ligne dans le .html).</summary>
    private static string Serrer(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c) && c != '_'));

    private static XmlNode? EtapeParNom(string nomEtape, XmlDocument flux, int j)
    {
        foreach (XmlNode node in flux.ChildNodes)
        {
            var trouve = Enfants(node).Where(n => Libelle(n).Trim() == nomEtape.Trim()).Skip(j).FirstOrDefault();
            if (trouve is not null) return trouve;
        }
        return null;
    }

    /// <summary>FusionRig._FusionnerEtapeSansOrdreXML (FusionOld\FusionRig.cs:214-252).</summary>
    private static bool EtapeSansOrdreXml(int max, XmlDocument flux, string nomEtape, int j, StringBuilder tmp, string[] lsOperation, bool souple)
    {
        var rempli = false;
        foreach (var txtOperation in lsOperation)
        {
            if (!txtOperation.Contains('¤') || txtOperation.Split('¤').Length < 2)
            {
                tmp.Append(txtOperation);
                continue;
            }
            bool isFusion = true, isFilled = true, isFusion2 = true;
            var i = 0;
            var nomOperation = txtOperation.Split('¤')[0];
            var gabarit = txtOperation.Split('¤')[1];
            var gabaritVide = Crochets.Replace(gabarit, "");
            while ((isFilled || isFusion || isFusion2) && i < max)
            {
                var contenu = FusionUlt(gabarit, flux, nomEtape, nomOperation, i, j, souple);
                isFusion = OperationPresente(flux, nomEtape, nomOperation, i, j, etapeVideCompte: true);
                isFusion2 = OperationPresente(flux, nomEtape, nomOperation, i, j, etapeVideCompte: false);
                isFilled = contenu != gabaritVide;
                if (isFilled || isFusion2)
                {
                    tmp.Append(contenu);
                    rempli = true;
                }
                if (isFusion) rempli = true;
                i++;
            }
            var fin = txtOperation.Replace("¤}", "µ", StringComparison.Ordinal).Split('µ');
            if (fin.Length > 1) tmp.Append(fin[1]);
        }
        return rempli;
    }

    /// <summary>FusionRig._FusionnerEtapeAvecOrdreXML (FusionOld\FusionRig.cs:150-212) : les operations dans l'ordre du XML.</summary>
    private static bool EtapeAvecOrdreXml(int max, XmlDocument flux, string nomEtape, int j, StringBuilder tmp, string[] lsOperation, bool souple)
    {
        var rempli = false;
        foreach (XmlNode noeud in flux.ChildNodes)
        {
            var idxEtape = Enfants(noeud).Count(n => Libelle(n) == nomEtape.Trim());
            if (idxEtape <= j) continue;
            foreach (XmlNode noeudEtape in noeud.ChildNodes)
            {
                if (Libelle(noeudEtape) != nomEtape.Trim()) continue;
                bool isFusion = true, isFilled = true, isFusion2 = true;
                var i = 0;
                foreach (XmlNode noeudOperation in noeudEtape.ChildNodes)
                {
                    var operation = Libelle(noeudOperation);
                    foreach (var txtOperation in lsOperation)
                    {
                        if (!txtOperation.Contains('¤') || txtOperation.Split('¤').Length < 2)
                        {
                            tmp.Append(txtOperation);
                            continue;
                        }
                        var nomOperation = txtOperation.Split('¤')[0];
                        var contenu = txtOperation.Split('¤')[1];
                        if (operation != nomOperation.Trim()) continue;
                        if ((isFilled || isFusion || isFusion2) && i < max) contenu = Remplacer(contenu, [noeudOperation], souple);
                        contenu = CrochetsSansBalise.Replace(contenu, "");
                        isFusion = OperationPresente(flux, nomEtape, nomOperation, i, j, etapeVideCompte: true);
                        isFusion2 = OperationPresente(flux, nomEtape, nomOperation, i, j, etapeVideCompte: false);
                        isFilled = contenu != Crochets.Replace(txtOperation.Split('¤')[1], "");
                        if (isFilled || isFusion2)
                        {
                            tmp.Append(contenu);
                            rempli = true;
                        }
                        if (isFusion) rempli = true;
                        var fin = txtOperation.Replace("¤}", "µ", StringComparison.Ordinal).Split('µ');
                        if (fin.Length > 1) tmp.Append(fin[1]);
                    }
                    i++;
                }
            }
        }
        return rempli;
    }

    /// <summary>« [x] » sans balise HTML (FusionRig.fusionUlt, :170) et « [x] » quelconque (le controle isFilled, :240).</summary>
    private static readonly Regex CrochetsSansBalise = new(@"\[[^]<>]+\]", RegexOptions.CultureInvariant);
    private static readonly Regex Crochets = new(@"\[[^]]+\]", RegexOptions.CultureInvariant);

    private static string Valeur(XmlNode ult)
    {
        var v = ult.Attributes?["VALEUR"]?.Value;
        if (string.IsNullOrEmpty(v)) return "";
        v = FiltrerValeur(v);
        return ult.Attributes?["GRAS"] is null ? v : v.Replace("&lt;b&gt;", "<b>", StringComparison.Ordinal).Replace("&lt;/b&gt;", "</b>", StringComparison.Ordinal);
    }

    /// <summary>FusionRig.fusionUlt (FusionOld\FusionRig.cs:132-172) : les ULT de la <paramref name="skip"/>-ieme operation de ce nom, dans la
    /// <paramref name="skipEtape"/>-ieme etape de ce nom ; comme RIG v2, les operations suivantes du meme nom remplissent ce qui reste.</summary>
    private static string FusionUlt(string contenu, XmlDocument flux, string nomEtape, string nomOperation, int skip, int skipEtape, bool souple)
    {
        int i = 0, j = 0;
        var operations = new List<XmlNode>();
        foreach (XmlNode noeud in flux.ChildNodes)
            foreach (XmlNode noeudEtape in noeud.ChildNodes)
            {
                if (Libelle(noeudEtape) != nomEtape.Trim()) continue;
                if (j != skipEtape) { j++; continue; }
                j++;
                foreach (XmlNode noeudOperation in noeudEtape.ChildNodes)
                {
                    if (Libelle(noeudOperation) != nomOperation.Trim()) continue;
                    if (i < skip) { i++; continue; }
                    operations.Add(noeudOperation);
                }
            }
        return CrochetsSansBalise.Replace(Remplacer(contenu, operations, souple), "");
    }

    /// <summary>Les « [ult] » de <paramref name="contenu"/> remplis par ces operations, dans l'ordre : a la lettre pres d'abord ; puis, si le modele est
    /// <paramref name="souple"/>, ce qui reste sans regarder les majuscules, les espaces ni les « _ ». Le nom de l'etape et de
    /// l'operation reste a la lettre pres : 3801_01AVISJC_FINRP coupe « juge commissaire titulaire » par un retour a la ligne, et RIG v2 n'y imprime pas le juge.</summary>
    private static string Remplacer(string contenu, List<XmlNode> operations, bool souple)
    {
        foreach (var ult in operations.SelectMany(Enfants)) contenu = contenu.Replace("[" + Libelle(ult) + "]", Valeur(ult), StringComparison.Ordinal);
        if (!souple || !contenu.Contains('[')) return contenu;
        var valeurs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ult in operations.SelectMany(Enfants)) valeurs.TryAdd(Serrer(Libelle(ult)), Valeur(ult));
        return CrochetsSansBalise.Replace(contenu, x => valeurs.GetValueOrDefault(Serrer(x.Value[1..^1]), x.Value));
    }

    /// <summary>FusionRig.isFusionUlt / isFusionUlt2 (FusionOld\FusionRig.cs:174-212) : la <paramref name="skip"/>-ieme operation existe dans la
    /// <paramref name="skipEtape"/>-ieme etape ; isFusionUlt compte aussi une etape sans operation.</summary>
    private static bool OperationPresente(XmlDocument flux, string nomEtape, string nomOperation, int skip, int skipEtape, bool etapeVideCompte)
    {
        int i = 0, j = 0;
        foreach (XmlNode noeud in flux.ChildNodes)
            foreach (XmlNode noeudEtape in noeud.ChildNodes)
            {
                if (Libelle(noeudEtape) != nomEtape.Trim()) continue;
                if (j != skipEtape) { j++; continue; }
                j++;
                if (etapeVideCompte && noeudEtape.ChildNodes.Count == 0) return true;
                foreach (XmlNode noeudOperation in noeudEtape.ChildNodes)
                {
                    if (Libelle(noeudOperation) != nomOperation.Trim()) continue;
                    if (i < skip) { i++; continue; }
                    return true;
                }
            }
        return false;
    }

    /// <summary>FusionPartage.FiltrerValue (FusionOld\FusionPartage.cs:118-133).</summary>
    public static string FiltrerValeur(string value)
    {
        value = value.Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
        value = value.Replace(";cr;;lf;", "<br/>", StringComparison.Ordinal).Replace(";lf;;cr;", "<br/>", StringComparison.Ordinal);
        value = value.Replace(";lf;", "<br/>", StringComparison.Ordinal).Replace(";cr;", "<br/>", StringComparison.Ordinal);
        value = value.Replace(";tab;", Insecables, StringComparison.Ordinal).Replace(";cr;;lf;", "<br/>", StringComparison.Ordinal);
        value = value.Replace("          ", Insecables, StringComparison.Ordinal);
        return value.Replace("|", "<br/>", StringComparison.Ordinal);
    }

    private const string Insecables = "&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;";

    /// <summary>FusionPartage.FiltrerValue2 (:114-116).</summary>
    private static string FiltrerValeur2(string value) => value.Replace("\n", "<br/>", StringComparison.Ordinal).Replace("|", "<br/>", StringComparison.Ordinal);

    // ------------------------------------------------------------------------------------------------------------- BALISES (FusionPartage.FusionTags)

    private static readonly (string Balise, string Cle)[] BalisesGreffe =
    [
        ("NomMin", "NomMin"), ("NomMaj", "NomMaj"), ("De NomMin", "DeNomMin"), ("De NomMaj", "DeNomMaj"), ("VilleMin", "VilleMin"), ("VilleMaj", "VilleMaj"),
        ("De VilleMin", "DeVilleMin"), ("De VilleMaj", "DeVilleMaj"), ("AbregeMin", "AbregeMin"), ("AbregeMaj", "AbregeMaj"),
    ];

    private static readonly string[] BalisesType =
        ["TypeGreffeMin", "TypeGreffeMaj", "TypeTribunalMin", "TypeTribunalMaj", "TypeEtNomGreffeMin", "TypeEtNomGreffeMaj", "TypeEtNomTribunalMin", "TypeEtNomTribunalMaj"];

    private static string G(Contexte c, string cle) => c.Greffe.TryGetValue(cle, out var v) ? v : "";

    private static string P(Contexte c, string cle) => c.Parametres.TryGetValue(cle, out var v) ? v : "";

    /// <summary>FusionPartage.FusionTags (FusionOld\FusionPartage.cs:19-111), dans le meme ordre.</summary>
    public static string Balises(string doc, Contexte c)
    {
        doc = Regex.Replace(doc, @"{(<([^><#{}]+|>[ \r\f\n\v\t]*<)>)*#", "{#", RegexOptions.Multiline);
        doc = Regex.Replace(doc, @"#(<([^><#{}]+|>[ \r\f\n\v\t]*<)>)*}", "#}", RegexOptions.Multiline);
        doc = BalisesNettoyees(doc);
        doc = Regex.Replace(doc, @"<span class=SpellE>(.*)</span>", "$1", RegexOptions.IgnoreCase);
        foreach (var (balise, cle) in BalisesGreffe) doc = Remplacer(doc, $@"\({Regex.Escape(balise)}\)", G(c, cle));
        doc = Remplacer(doc, @"\(AdresseMin\)", G(c, "AdresseMin").Replace("|", "<BR>", StringComparison.Ordinal));
        doc = Remplacer(doc, @"\(AdresseMaj\)", G(c, "AdresseMaj").Replace("|", "<BR>", StringComparison.Ordinal));
        foreach (var t in BalisesType) doc = Remplacer(doc, $@"\([^\(\)]*{t}[^\(\)]*\)", G(c, t).Replace("|", "<BR>", StringComparison.Ordinal));
        var date = c.Maintenant;
        if (P(c, "DATE_GENERATION") is { Length: > 0 } dg && DateTime.TryParse(dg, Fr, DateTimeStyles.None, out var d) && d.Year > 1900) date = d;
        doc = Remplacer(doc, @"\(Date\)", date.ToString("d", Fr));
        doc = Remplacer(doc, @"\(Heure\)", date.ToString("t", Fr));
        doc = Remplacer(doc, @"\(Personnalisation\)", "");
        var valeur = FiltrerValeur2(P(c, "ADRESSE_POSTALE_DESTINATAIRE"));
        doc = Remplacer(doc, @"\(AdresseDestinataire\)", valeur);
        var designation = P(c, "DESIGNATION_DESTINATAIRE");
        if (designation != "Document interne") valeur = FiltrerValeur2(designation);
        doc = Remplacer(doc, @"\(DesignationDestinataire\)", valeur);
        doc = Remplacer(doc, @"\(ReferenceDestinataire\)", P(c, "REFERENCE_DESTINATAIRE"));
        doc = doc.Replace("<![if !supportEmptyParas]>&nbsp;<![endif]>", "&nbsp;", StringComparison.Ordinal);
        return doc.Replace("<o:p>", "", StringComparison.Ordinal).Replace("</o:p>", "", StringComparison.Ordinal);
    }

    /// <summary>Le remplacement d'une balise, comme Regex.Replace : « $ » dans la valeur reste un « $ ».</summary>
    private static string Remplacer(string doc, string motif, string valeur)
        => Regex.Replace(doc, motif, _ => valeur, RegexOptions.IgnoreCase);

    private static readonly Regex CodeCarre = new(@"\{#\s*(\d{1,3})\s*,([^#]*)#\}", RegexOptions.CultureInvariant);

    /// <summary>FusionPartage.FusionDataMatrix (FusionOld\FusionPartage.cs:358-399) : « {# hauteur, code #} » devient l'image du code carre (DataMatrix ECC 200),
    /// a cette hauteur en pixels ; un code vide laisse une espace. Les balises que Word y glissait sont deja retirees (<see cref="BalisesNettoyees"/>).</summary>
    private static string CodesCarres(string doc, bool entete, List<Fichier> fichiers, string dossier)
    {
        var n = 0;
        return CodeCarre.Replace(doc, m =>
        {
            var texte = System.Net.WebUtility.HtmlDecode(m.Groups[2].Value).Trim();
            if (texte.Length == 0) return " ";
            var nom = $"datamatrix{(entete ? "-entete" : "")}{n++}.png";
            fichiers.Add(new Fichier(nom, DataMatrix.Png(texte)));
            return $"<img style=\"border-style: none\" border=\"0\" height=\"{m.Groups[1].Value}\" width=\"{m.Groups[1].Value}\" src=\"{(entete ? nom : dossier + "/" + nom)}\">";
        });
    }

    /// <summary>Les balises HTML retirees de l'interieur des DataMatrix (FusionPartage.cs:25-33).</summary>
    private static string BalisesNettoyees(string doc)
    {
        foreach (Match m in Regex.Matches(doc, @"{#[^}#]+#}"))
        {
            var tag = m.Value;
            if (string.IsNullOrWhiteSpace(tag) || tag.Length < 5) continue;
            doc = doc.Replace(tag, Regex.Replace(tag, @"<[^><#{}]+>", "", RegexOptions.Multiline), StringComparison.Ordinal);
        }
        return doc;
    }

    // ------------------------------------------------------------------------------------------------------------- IMAGES (FusionPartage.FusionImage)

    /// <summary>FusionPartage.FusionImage (FusionOld\FusionPartage.cs:144-200) : %%REFERENCE%% devient l'image ELEMENT_FUSION de cette reference
    /// (sa version ELEMENT_GEN_&lt;reference&gt;, a defaut celle « par defaut »), haute de 90 ; « IGNORE » l'efface.</summary>
    private static string Images(string doc, bool entete, Contexte c, List<Fichier> fichiers, string dossier)
    {
        var aRetirer = new List<string>();
        foreach (Match m in Regex.Matches(doc, "%%[_a-zA-Z0-9]+%%"))
        {
            var tag = m.Value.Replace("%%", "", StringComparison.Ordinal);
            var version = P(c, "ELEMENT_GEN_" + tag);
            if (!c.Elements.TryGetValue(tag.ToUpperInvariant(), out var e)) continue;
            if (string.IsNullOrEmpty(version))
            {
                if (!e.ParDefaut) continue;
            }
            else if (e.Version != version)
            {
                if (version.Equals("IGNORE", StringComparison.OrdinalIgnoreCase)) aRetirer.Add(tag);
                continue;
            }
            if (!fichiers.Any(f => f.Nom.Equals(e.NomFichier, StringComparison.OrdinalIgnoreCase))) fichiers.Add(new Fichier(e.NomFichier, e.Octets));
            var src = entete ? e.NomFichier : dossier + "/" + e.NomFichier;
            var (l, h) = Dimensions(e.Octets);
            var largeur = h > 0 ? (int)(l * ((double)HauteurImage / h)) : 0;
            doc = doc.Replace(m.Value, $"<img src=\"{src}\" width={largeur} height={HauteurImage}>", StringComparison.Ordinal);
        }
        foreach (var tag in aRetirer) doc = doc.Replace("%%" + tag + "%%", "", StringComparison.Ordinal);
        return doc;
    }

    /// <summary>La largeur et la hauteur d'une image PNG, GIF, JPEG ou BMP, lues dans son en-tete ; (0, 0) si le format n'est pas reconnu.</summary>
    public static (int Largeur, int Hauteur) Dimensions(byte[] o)
    {
        if (o.Length > 24 && o[0] == 0x89 && o[1] == (byte)'P')
            return ((o[16] << 24) | (o[17] << 16) | (o[18] << 8) | o[19], (o[20] << 24) | (o[21] << 16) | (o[22] << 8) | o[23]);
        if (o.Length > 10 && o[0] == (byte)'G' && o[1] == (byte)'I' && o[2] == (byte)'F') return (o[6] | (o[7] << 8), o[8] | (o[9] << 8));
        if (o.Length > 26 && o[0] == (byte)'B' && o[1] == (byte)'M')
            return (BitConverter.ToInt32(o, 18), Math.Abs(BitConverter.ToInt32(o, 22)));
        if (o.Length > 4 && o[0] == 0xFF && o[1] == 0xD8)
        {
            var i = 2;
            while (i + 9 < o.Length)
            {
                if (o[i] != 0xFF) { i++; continue; }
                var marqueur = o[i + 1];
                var longueur = (o[i + 2] << 8) | o[i + 3];
                if (marqueur is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                    return ((o[i + 7] << 8) | o[i + 8], (o[i + 5] << 8) | o[i + 6]);
                i += 2 + longueur;
            }
        }
        return (0, 0);
    }

    // ------------------------------------------------------------------------------------------------------------- BALISES SPECIALES

    private static readonly Regex BaliseSpeciale = new(@"\(([a-zA-Z0-9._]*)=([a-zA-Z0-9._|]+)\)", RegexOptions.CultureInvariant);

    /// <summary>FusionPartage.FusionTagSpeciaux (FusionOld\FusionPartage.cs:268-294) pour une balise sans classe « (=chemin) » : la valeur du chemin
    /// dans le XML DMND_INTERROMPU de la demande (GetValueInOpeXML, :296-321), encodee HTML, « | » en retour a la ligne.</summary>
    private static string BalisesSpeciales(string doc, string? interrompu)
    {
        System.Xml.Linq.XElement elt;
        try { elt = string.IsNullOrEmpty(interrompu) ? new System.Xml.Linq.XElement("vide") : System.Xml.Linq.XElement.Parse(interrompu); }
        catch (XmlException) { elt = new System.Xml.Linq.XElement("vide"); }
        foreach (Match m in BaliseSpeciale.Matches(doc))
        {
            if (m.Groups[1].Value.Length > 0) continue;   // une classe de RigMetier : NonRepris l'a refusee avant
            var valeur = System.Net.WebUtility.HtmlEncode(ValeurInterrompu(m.Groups[2].Value, elt)).Replace("|", "<br>", StringComparison.Ordinal);
            doc = doc.Replace(m.Value, valeur, StringComparison.Ordinal);
        }
        return doc;
    }

    private static string ValeurInterrompu(string chemin, System.Xml.Linq.XElement elt)
    {
        foreach (var champ in chemin.Split('.'))
        {
            var suivant = elt.Elements().FirstOrDefault(x => x.Name.LocalName == champ || x.Name.LocalName.EndsWith("." + champ, StringComparison.Ordinal));
            if (suivant is null) return "";
            elt = suivant;
        }
        return (string?)elt.Attribute("ValeurText") ?? (string?)elt.Attribute("ValeurObj") ?? "";
    }

    // ------------------------------------------------------------------------------------------------------------- RENDU : ARCHIVE WEB (MHTML)

    private const string Racine = "file:///C:/RIGV3/";
    private const string Frontiere = "----=_RigV3_ModeleHtml";

    /// <summary>Le corps, l'en-tete et les fichiers en une archive web : le corps a « Racine/&lt;modele&gt;.htm », les autres sous
    /// « Racine/&lt;dossier&gt;/ » -- les liens relatifs du modele (« maquette_fichiers/header.html ») s'y resolvent comme sur le disque de RIG v2.</summary>
    internal static byte[] Mhtml(Modele m, string corps, string? entete, List<Fichier> fichiers)
    {
        var sb = new StringBuilder();
        sb.Append("MIME-Version: 1.0\r\n");
        sb.Append($"Content-Type: multipart/related; boundary=\"{Frontiere}\"; type=\"text/html\"\r\n\r\n");
        void Partie(string emplacement, string type, byte[] octets)
        {
            sb.Append($"--{Frontiere}\r\n");
            sb.Append($"Content-Location: {emplacement}\r\n");
            sb.Append("Content-Transfer-Encoding: base64\r\n");
            sb.Append($"Content-Type: {type}\r\n\r\n");
            sb.Append(Convert.ToBase64String(octets, Base64FormattingOptions.InsertLineBreaks)).Append("\r\n\r\n");
        }
        var radical = Path.GetFileNameWithoutExtension(m.Nom);
        Partie(Racine + radical + ".htm", "text/html; charset=\"windows-1252\"", Ansi.GetBytes(corps));
        if (entete is not null) Partie(Racine + m.Dossier + "/" + m.NomEntete, "text/html; charset=\"windows-1252\"", Ansi.GetBytes(entete));
        foreach (var f in fichiers) Partie(Racine + m.Dossier + "/" + f.Nom, TypeMime(f.Nom), f.Octets);
        sb.Append($"--{Frontiere}--\r\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    internal static string TypeMime(string nom) => Path.GetExtension(nom).ToLowerInvariant() switch
    {
        ".gif" => "image/gif", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".bmp" => "image/bmp", ".xml" => "text/xml",
        ".htm" or ".html" => "text/html; charset=\"windows-1252\"", ".thmx" => "application/vnd.ms-officetheme", ".emz" => "image/x-emz",
        ".wmz" => "image/x-wmz", _ => "application/octet-stream",
    };

    // ------------------------------------------------------------------------------------------------------------- LA BASE V3

    /// <summary>Le modele <paramref name="code"/> lu dans la base V3 (v2.MAQUETTE, type RIG, et son archive de v2.GED_RIG) ; null s'il n'y est pas ou
    /// si son archive n'a pas de .ht2. Son corps est celui de sa derniere version ecrite dans la V3 (edi.VersionModele, ecran « Modèles de
    /// courriers », <see cref="ModelesCourriers"/>) ; <paramref name="version"/> : 1, le modele repris de RIG v2 (les bancs qui comparent au document
    /// de RIG v2) ou, pour un courrier cree dans l'application (<see cref="CourriersNeufs"/>), son texte de depart ; n, la version n ; null, la derniere. Une
    /// version demandee qui n'existe pas rend null.</summary>
    public static async Task<Modele?> ModeleAsync(SqlConnection cn, string code, CancellationToken ct, int? version = null)
    {
        byte[]? archive = null;
        var nom = "";
        var word = false;
        await using (var cmd = new SqlCommand("""
            SELECT g.GDRG_FICHIER, ISNULL(g.GDRG_NOM_FICHIER, ''), CONVERT(bit, ISNULL(m.MQTT_USE_DOCX, 0))
            FROM v2.MAQUETTE AS m JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT
            WHERE m.MQTT_CODE_MAQUETTE = @c AND m.MQTT_TYPE_MAQUETTE = 'RIG'
            """, cn))
        {
            cmd.Parameters.AddWithValue("@c", code);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) (archive, nom, word) = ((byte[])r[0], r.GetString(1).Trim(), r.GetBoolean(2));
        }
        if ((archive is null ? await CourriersNeufs.ModeleAsync(cn, code, ct) : Lire(code, nom, archive) is { } lu ? lu with { Souple = word } : null) is not { } origine) return null;
        if (version == Origine) return origine;
        await using var derniere = new SqlCommand("""
            SELECT TOP (1) Corps FROM edi.VersionModele WHERE CodeMaquette = @c AND (@v IS NULL OR Numero = @v) ORDER BY Numero DESC
            """, cn);
        derniere.Parameters.Add("@c", System.Data.SqlDbType.NVarChar, 40).Value = code;
        derniere.Parameters.Add("@v", System.Data.SqlDbType.Int).Value = (object?)version ?? DBNull.Value;
        return await derniere.ExecuteScalarAsync(ct) is string corps ? origine with { Corps = corps, Change = true } : version is null ? origine : null;
    }

    /// <summary>Le numero de la version reprise de RIG v2 ; celles de la V3 suivent.</summary>
    public const int Origine = 1;

    /// <summary>Tous les modeles du greffe a leur derniere version, un par un (les archives ne tiennent pas ensemble en memoire) : code et corps. Ceux crees dans
    /// l'application compris (<see cref="CourriersNeufs"/>), sauf ceux qui sont retires.</summary>
    internal static async IAsyncEnumerable<(string Code, string Corps)> CorpsDesModelesAsync(SqlConnection cn,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT m.MQTT_CODE_MAQUETTE, ISNULL(g.GDRG_NOM_FICHIER, ''), CASE WHEN v.Corps IS NULL THEN g.GDRG_FICHIER END, v.Corps
            FROM v2.MAQUETTE AS m JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT
            OUTER APPLY (SELECT TOP (1) x.Corps FROM edi.VersionModele AS x WHERE x.CodeMaquette = m.MQTT_CODE_MAQUETTE ORDER BY x.Numero DESC) AS v
            WHERE m.MQTT_TYPE_MAQUETTE = 'RIG' AND g.GDRG_FICHIER IS NOT NULL
            UNION ALL
            SELECT n.Code, '', NULL, ISNULL((SELECT TOP (1) x.Corps FROM edi.VersionModele AS x WHERE x.CodeMaquette = n.Code ORDER BY x.Numero DESC), n.Corps)
            FROM edi.ModeleCourrier AS n WHERE n.RetireLe IS NULL
            """, cn) { CommandTimeout = 120 };
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var code = r.GetString(0).Trim();
            if (!r.IsDBNull(3)) yield return (code, r.GetString(3));
            else if (Lire(code, r.GetString(1).Trim(), (byte[])r[2]) is { } m) yield return (code, m.Corps);
        }
    }

    /// <summary>Les modeles « RIG .html » du greffe, avec le nombre de courriers demandes avec chacun, les plus demandes d'abord.</summary>
    internal static async Task<List<(string Code, string Libelle, int Editions)>> ListerAsync(SqlConnection cn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT m.MQTT_CODE_MAQUETTE, ISNULL(m.MQTT_LIBELLE, ''), ISNULL(e.Nombre, 0)
            FROM v2.MAQUETTE AS m
            LEFT JOIN (SELECT CodeMaquette AS Code, COUNT(*) AS Nombre FROM edi.Edition GROUP BY CodeMaquette) AS e
                   ON e.Code = m.MQTT_CODE_MAQUETTE
            WHERE m.MQTT_TYPE_MAQUETTE = 'RIG' AND EXISTS (SELECT 1 FROM v2.GED_RIG AS g WHERE g.GDRG_NUM_DOCUMENT = m.MQTT_NUM_DOCUMENT AND g.GDRG_FICHIER IS NOT NULL)
            ORDER BY ISNULL(e.Nombre, 0) DESC, m.MQTT_CODE_MAQUETTE
            """, cn) { CommandTimeout = 120 };
        var modeles = new List<(string, string, int)>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) modeles.Add((r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetInt32(2)));
        return modeles;
    }

    /// <summary>Le libelle du modele <paramref name="code"/> ; null s'il n'y est pas.</summary>
    internal static async Task<string?> LibelleAsync(SqlConnection cn, string code, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT MQTT_LIBELLE FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE = @c AND MQTT_TYPE_MAQUETTE = 'RIG'
            UNION ALL SELECT Libelle FROM edi.ModeleCourrier WHERE Code = @c
            """, cn);
        cmd.Parameters.AddWithValue("@c", code);
        return (await cmd.ExecuteScalarAsync(ct) as string)?.Trim() is { Length: > 0 } l ? l : null;
    }

    /// <summary>Le nombre de modeles « RIG .html » de la base, ceux crees dans l'application compris.</summary>
    internal static async Task<int> NombreAsync(SqlConnection cn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT (SELECT COUNT(*) FROM v2.MAQUETTE WHERE MQTT_TYPE_MAQUETTE = 'RIG') + (SELECT COUNT(*) FROM edi.ModeleCourrier WHERE RetireLe IS NULL)
            """, cn);
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Les dernieres editions du modele <paramref name="code"/> : celles dont RIG v2 a garde les donnees en GED d'abord, puis celles dont la V3
    /// sait extraire les donnees (<see cref="FluxModelesHtml.SaitExtraire"/>). <c>Garde</c> : ses donnees sont en GED.</summary>
    internal static async Task<List<(int Id, string Destinataire, string Demande, DateTime Le, bool Garde)>> EditionsDuModeleAsync(
        SqlConnection cn, string code, int max, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT TOP (@max) d.Id, ISNULL(d.NomDestinataire, ''), ISNULL(dm.NumeroDemande, ''), d.CreeLe,
                   CASE WHEN f.GDRG_FICHIER IS NULL THEN 0 ELSE 1 END, ISNULL(d.CodeProcessus, '')
            FROM edi.Edition AS d
            LEFT JOIN v2.GED_RIG AS f ON f.GDRG_NUM_DOCUMENT = d.NumeroDonnees
            LEFT JOIN rcs.Demande AS dm ON dm.Id = d.IdDemande
            WHERE d.CodeMaquette = @c AND d.TypeGeneration IN ('{TypeGeneration}', 'INFOGREFFE')
            ORDER BY CASE WHEN f.GDRG_FICHIER IS NULL THEN 0 ELSE 1 END DESC, d.Id DESC
            """, cn);
        cmd.Parameters.AddWithValue("@c", code);
        cmd.Parameters.AddWithValue("@max", max);
        var editions = new List<(int, string, string, DateTime, bool)>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            if (r.GetInt32(4) == 1 || FluxModelesHtml.SaitExtraire(r.GetString(5), code))
                editions.Add((r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), r.GetDateTime(3), r.GetInt32(4) == 1));
        return editions;
    }

    /// <summary>La date d'un vrai courrier : celle de sa fabrication, sinon de sa demande.</summary>
    internal static DateTime DateDuCourrier(Edition e) => e.PreGeneration ?? e.Creation;

    /// <summary>Les donnees de l'edition <paramref name="e"/> : le XML que RIG v2 a pose en GED pour elle (DMNED_NUM_DOCUMENT_FLUX), sinon celui que la V3
    /// extrait de sa base ; null si aucun des deux n'est lisible.</summary>
    internal static async Task<XmlDocument?> DonneesAsync(SqlConnection cn, Edition e, CancellationToken ct)
    {
        byte[]? octets;
        await using (var cmd = new SqlCommand("""
            SELECT f.GDRG_FICHIER FROM edi.Edition AS d JOIN v2.GED_RIG AS f ON f.GDRG_NUM_DOCUMENT = d.NumeroDonnees WHERE d.Id = @id
            """, cn))
        {
            cmd.Parameters.AddWithValue("@id", e.Id);
            octets = await cmd.ExecuteScalarAsync(ct) as byte[];
        }
        if (octets is null || Extraire(octets, "") is not { Octets: { } contenu }) return await FluxModelesHtml.FluxAsync(cn, e, ct, DateDuCourrier(e));
        var doc = new XmlDocument { XmlResolver = null };
        try { doc.Load(new MemoryStream(contenu)); }
        catch (XmlException) { return await FluxModelesHtml.FluxAsync(cn, e, ct, DateDuCourrier(e)); }
        return doc;
    }

    /// <summary>Le modele d'une archive de la GED (MaquetteRigNet : le .html, le .ht2 et le dossier « _fichiers »).</summary>
    public static Modele? Lire(string code, string nom, byte[] archive)
    {
        if (archive is not [(byte)'P', (byte)'K', ..]) return null;
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        var entrees = zip.Entries.Where(e => e.Length > 0).ToDictionary(e => e.FullName.Replace('\\', '/'), Octets, StringComparer.OrdinalIgnoreCase);
        // Le nom de la GED est celui du modele, ou celui de l'archive (« B924CE92-….zip » : huit modeles de RIG_DEV, dont LOT2_ETAT_END_RSM, 22/12/2026).
        var nomHtml = nom.Length > 0 && entrees.ContainsKey(Path.GetFileNameWithoutExtension(nom) + ".ht2") ? Path.GetFileName(nom)
            : entrees.Keys.FirstOrDefault(k => !k.Contains('/') && k.EndsWith(".html", StringComparison.OrdinalIgnoreCase)) ?? "maquette.html";
        var radical = Path.GetFileNameWithoutExtension(nomHtml);
        if (!entrees.TryGetValue(radical + ".ht2", out var ht2)) return null;
        var dossier = radical + "_fichiers/";
        entrees.TryGetValue(dossier + "header.ht2", out var entete);
        var nomEntete = entrees.ContainsKey(dossier + "header.htm") ? "header.htm" : "header.html";
        var fichiers = entrees.Where(p => p.Key.StartsWith(dossier, StringComparison.OrdinalIgnoreCase) && !p.Key.EndsWith(".ht2", StringComparison.OrdinalIgnoreCase))
                              .Select(p => new Fichier(p.Key[dossier.Length..], p.Value)).ToList();
        return new Modele(code, nomHtml, Ansi.GetString(ht2), entete is null ? null : Ansi.GetString(entete), nomEntete, fichiers);
    }

    private static byte[] Octets(ZipArchiveEntry e)
    {
        using var s = e.Open();
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    /// <summary>Les parametres d'edition du greffe comme RigGreffe.ParamEdition (RigTools\TOOLS\RigGreffe.cs:1515-1586) : la ligne de PARAM_EDITIONS
    /// (« | » devenu « &lt;BR&gt; ») et les noms du type de greffe (CODE_GREFFE du greffe des editions, TYPE_GREFFE).</summary>
    public static async Task<IReadOnlyDictionary<string, string>> GreffeAsync(SqlConnection cn, CancellationToken ct,
        SqlTransaction? transaction = null)
    {
        var g = new Dictionary<string, string>(StringComparer.Ordinal);
        (string Cle, string Colonne)[] colonnes =
        [
            ("NomMin", "PRMED_NOM_MIN"), ("NomMaj", "PRMED_NOM_MAJ"), ("DeNomMin", "PRMED_DE_NOM_MIN"), ("DeNomMaj", "PRMED_DE_NOM_MAJ"),
            ("VilleMin", "PRMED_VILLE_MIN"), ("VilleMaj", "PRMED_VILLE_MAJ"), ("DeVilleMin", "PRMED_DE_VILLE_MIN"), ("DeVilleMaj", "PRMED_DE_VILLE_MAJ"),
            ("AbregeMin", "PRMED_ABREGE_MIN"), ("AbregeMaj", "PRMED_ABREGE_MAJ"), ("AdresseMin", "PRMED_ADRESSE_MIN"), ("AdresseMaj", "PRMED_ADRESSE_MAJ"),
            ("Telephone", "PRMED_TELEPHONE"), ("Telecopie", "PRMED_TELECOPIE"),
        ];
        await using (var cmd = new SqlCommand($"SELECT TOP (1) {string.Join(", ", colonnes.Select(c => $"ISNULL({c.Colonne}, '')"))} FROM v2.PARAM_EDITIONS", cn, transaction))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct))
                for (var i = 0; i < colonnes.Length; i++) g[colonnes[i].Cle] = r.GetString(i).Replace("|", "<BR>", StringComparison.Ordinal);
        // Le type du greffe : la lecture commune de l'identite du greffe (GreffeEditions.TribunalAsync, ref.Greffe et ref.TypeGreffe).
        if (await GreffeEditions.TribunalAsync(cn, await GreffeEditions.CodeGreffeAsync(cn, ct, transaction), ct, transaction) is { } t)
        {
            string Nom(string cle) => g.TryGetValue(cle, out var v) ? v : "";
            g["TypeGreffeMin"] = t.NomGreffeMin;
            g["TypeGreffeMaj"] = t.NomGreffeMaj;
            g["TypeTribunalMin"] = t.NomTribunalMin;
            g["TypeTribunalMaj"] = t.NomTribunalMaj;
            g["TypeEtNomGreffeMin"] = t.NomGreffeMin + " " + Nom("DeNomMin");
            g["TypeEtNomGreffeMaj"] = t.NomGreffeMaj + " " + Nom("DeNomMaj");
            g["TypeEtNomTribunalMin"] = t.NomTribunalMin + " " + Nom("DeNomMin");
            g["TypeEtNomTribunalMaj"] = t.NomTribunalMaj + " " + Nom("DeNomMaj");
        }
        return g;
    }

    /// <summary>Les images de fusion du greffe (v2.ELEMENT_FUSION et leur document de v2.GED_RIG), par reference (RigGreffe.GetDicoElementFusion,
    /// RigGreffe.cs:2012-2040 : la premiere ligne d'une reference).</summary>
    public static async Task<IReadOnlyDictionary<string, ElementFusion>> ElementsAsync(SqlConnection cn, CancellationToken ct,
        SqlTransaction? transaction = null)
    {
        var elements = new Dictionary<string, ElementFusion>(StringComparer.Ordinal);
        await using var cmd = new SqlCommand("""
            SELECT e.ELMFS_REFERENCE, ISNULL(e.ELMFS_VERSION, ''), ISNULL(e.ELMFS_PAR_DEFAUT, 0), ISNULL(g.GDRG_NOM_FICHIER, ''), g.GDRG_FICHIER
            FROM v2.ELEMENT_FUSION AS e LEFT JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = e.ELMFS_NUM_DOCUMENT
            ORDER BY e.ELMFS_ID_ELMFS
            """, cn, transaction);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var reference = r.GetString(0).Trim();
            if (elements.ContainsKey(reference) || r.IsDBNull(4)) continue;
            var (nom, octets) = Extraire((byte[])r[4], r.GetString(3).Trim());
            if (octets is null) continue;
            elements[reference] = new ElementFusion(reference, r.GetString(1), r.GetBoolean(2), nom, octets);
        }
        return elements;
    }

    /// <summary>Le fichier d'un document de la GED : l'entree d'une archive ZIP (son nom), sinon le fichier tel quel.</summary>
    private static (string Nom, byte[]? Octets) Extraire(byte[] fichier, string nom)
    {
        if (fichier is not [(byte)'P', (byte)'K', ..]) return (Path.GetFileName(nom), fichier);
        using var zip = new ZipArchive(new MemoryStream(fichier), ZipArchiveMode.Read);
        var e = zip.Entries.FirstOrDefault(x => x.Length > 0);
        return e is null ? (nom, null) : (Path.GetFileName(e.FullName), Octets(e));
    }

    /// <summary>Une demande d'edition FUSION_RIG lue dans la base V3 (edi.Edition) : ce que la fusion et l'extraction en prennent.</summary>
    public sealed record Edition(int Id, int? IdDemande, string Maquette, string Processus, string EntiteSource, string IdSource, string Liste,
                                 string Designation, string BlocAdresse, string Reference, string Libelle, DateTime Creation, DateTime? PreGeneration,
                                 string? NumeroDocument, string Groupe, IReadOnlyDictionary<string, string> Parametres)
    {
        /// <summary>L'edition d'un courrier que personne n'a encore demande : le remplir, ou verifier qu'il se fabrique, sans rien ecrire.</summary>
        internal static Edition Neuve(string maquette, string processus, string entite, string idSource, string designation, string bloc, string libelle, DateTime maintenant)
        {
            var e = new Edition(0, null, maquette, processus, entite, idSource, "", designation, bloc, "", libelle, maintenant, maintenant, null, "", new Dictionary<string, string>());
            return e with { Parametres = MoteurModelesHtml.Parametres(e) };
        }
    }

    /// <summary>Les demandes d'edition : la table de la base V3, ou celle de RIG v2 (« dbo ») pour le banc qui compare les deux.</summary>
    internal static string SourceEditions(string schema)
        => schema switch
        {
            "v2" => "edi.Edition",
            // La ligne d'origine dans RIG_DEV, lue par le banc sous les noms de la table neuve.
            "dbo" => """
                (SELECT DMNED_ID_DMNED AS Id, DMNED_ID_DMND AS IdDemande, DMNED_ID_INFDS AS IdDestinataire, DMNED_ID_LGEDT AS IdLigneEdition,
                        DMNED_CODE_MAQUETTE AS CodeMaquette, DMNED_CODE_PROCESSUS AS CodeProcessus, DMNED_CODE_ENTITE_SOURCE AS EntiteSource,
                        DMNED_VALEUR_ID_SOURCE AS ValeurSource, DMNED_PARAMETRE_GENERATION AS Parametres, DMNED_DESIGNATION_DESTINATAIRE AS NomDestinataire,
                        DMNED_BLOC_ADRESSE_DESTINATAIRE AS BlocAdresse, DMNED_REFERENCE_DESTINATAIRE AS ReferenceDestinataire,
                        DMNED_LIBELLE_DOCUMENT AS LibelleDocument, DMNED_DATE_CREATION AS CreeLe, DMNED_DATE_PRE_GENERATION AS PreGenereeLe,
                        DMNED_NUM_DOCUMENT_EDITION AS NumeroDocument, DMNED_TYPE_GENERATION AS TypeGeneration, DMNED_NUM_GROUPE AS NumeroGroupe,
                        DMNED_OBSERVATION AS Observation
                 FROM dbo.DEMANDE_EDITION)
                """,
            _ => throw new ArgumentException("schema v2 ou dbo", nameof(schema)),
        };

    /// <summary>L'edition <paramref name="id"/> si c'est une FUSION_RIG ; null sinon. <paramref name="schema"/> : « v2 » dans la base V3 ; le banc
    /// lit la meme ligne dans RIG_DEV (« dbo ») pour fabriquer le document de la meme demande que RIG v2. <paramref name="type"/> : un autre type de
    /// generation (REPORT_SQL des etats de commande, <see cref="EtatsCommande"/>).</summary>
    public static async Task<Edition?> EditionAsync(SqlConnection cn, int id, CancellationToken ct, string schema = "v2", string type = TypeGeneration)
    {
        await using var cmd = new SqlCommand($"""
            SELECT Id, IdDemande, ISNULL(CodeMaquette, ''), ISNULL(CodeProcessus, ''), ISNULL(EntiteSource, ''),
                   ISNULL(ValeurSource, ''), ISNULL(CONVERT(nvarchar(max), Parametres), ''), ISNULL(NomDestinataire, ''),
                   ISNULL(CONVERT(nvarchar(max), BlocAdresse), ''), ISNULL(ReferenceDestinataire, ''),
                   ISNULL(LibelleDocument, ''), CreeLe, PreGenereeLe, CONVERT(varchar(64), NumeroDocument),
                   ISNULL(TypeGeneration, ''), ISNULL(NumeroGroupe, '')
            FROM {SourceEditions(schema)} AS e WHERE e.Id = @id
            """, cn);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        if (!string.Equals(r.GetString(14).Trim(), type, StringComparison.OrdinalIgnoreCase)
            && !(type == TypeGeneration && string.Equals(r.GetString(14).Trim(), "INFOGREFFE", StringComparison.OrdinalIgnoreCase))) return null;
        var liste = r.GetString(6);
        var e = new Edition(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.GetString(2).Trim(), r.GetString(3).Trim(), r.GetString(4).Trim(),
                            r.GetString(5).Trim(), liste, r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10).Trim(), r.GetDateTime(11),
                            r.IsDBNull(12) ? null : r.GetDateTime(12), r.IsDBNull(13) ? null : r.GetString(13).Trim(), r.GetString(15).Trim(),
                            new Dictionary<string, string>());
        return e with { Parametres = Parametres(e) };
    }

    /// <summary>Les parametres de la demande d'edition que la fusion lit (DemandeEditionPourServices.TousParametres, :548-697) : ceux de
    /// DMNED_PARAMETRE_GENERATION (non vides), les champs de la ligne sans leur prefixe, ADRESSE_POSTALE_DESTINATAIRE = le bloc adresse (sauf
    /// code postal et ville a part), DATE_GENERATION = DMNED_DATE_PRE_GENERATION.</summary>
    private static Dictionary<string, string> Parametres(Edition e)
    {
        var p = new Dictionary<string, string>(StringComparer.Ordinal);
        var liste = ListeParametres(e.Liste);
        foreach (var (k, v) in liste) if (v.Length > 0) p[k] = v;
        p["DESIGNATION_DESTINATAIRE"] = e.Designation;
        p["BLOC_ADRESSE_DESTINATAIRE"] = e.BlocAdresse;
        p["REFERENCE_DESTINATAIRE"] = e.Reference;
        var separe = liste.GetValueOrDefault("CODE_POSTAL_DESTINATAIRE", "").Trim().Length > 0 && liste.GetValueOrDefault("VILLE_DESTINATAIRE", "").Trim().Length > 0
                     && liste.GetValueOrDefault("ADRESSE_POSTALE_DESTINATAIRE", "").Trim().Length > 0;
        if (e.BlocAdresse.Length > 0 && !separe) p["ADRESSE_POSTALE_DESTINATAIRE"] = e.BlocAdresse;
        if (e.PreGeneration is { } d) p["DATE_GENERATION"] = d.ToString(Fr);
        return p;
    }

    /// <summary>La liste de parametres d'une demande d'edition (ListeParametre.GetXmlParametre : &lt;PARAMETRES cle="valeur" … /&gt;).</summary>
    public static Dictionary<string, string> ListeParametres(string liste)
    {
        var p = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(liste)) return p;
        try
        {
            foreach (var a in System.Xml.Linq.XElement.Parse(liste).Attributes()) p[a.Name.LocalName] = a.Value;
        }
        catch (XmlException) { }
        return p;
    }

    /// <summary>modOutils.bas, XML2Text (RIG_CliSerL_Edition) : les marques que RIG v2 posait dans ses parametres d'edition jusqu'en 2008, ses noms a lui compris (« &amp;eaigu; »), dans son ordre.</summary>
    private static readonly (string De, string En)[] MarquesAnciennes =
    [
        ("&crlf;", "\r\n"), ("&cedille;", "ç"), ("&itrema;", "ï"), ("&etrema;", "ë"), ("&eaigu;", "é"), ("&eacute;", "é"), ("&egrave;", "è"), ("&icirconflexe;", "î"), ("&ecirconflexe;", "ê"), ("&agrave;", "à"),
        ("&acirconflexe;", "â"), ("&ugrave;", "ù"), ("&micro;", "µ"), ("&livre;", "£"), ("&pourcent;", "%"), ("&degre;", "°"), ("&nbsp;", " "), ("&tab;", "\t"), ("&cr;", "\r"), ("&lf;", "\n"),
        ("&quot;", "\""), ("&aquot;", "\""), ("&apos;", "'"), ("&lt;", "<"), ("&gt;", ">"), ("&amp;", "&"),
    ];

    /// <summary>Un parametre d'edition tel que l'agent le lit : les marques des demandes d'avant 2009 rendues a leur lettre.</summary>
    public static string TexteDeParametre(string valeur)
        => valeur.Contains('&', StringComparison.Ordinal) ? MarquesAnciennes.Aggregate(valeur, (t, m) => t.Replace(m.De, m.En, StringComparison.Ordinal)) : valeur;

    /// <summary>
    /// Le DOCUMENT de l'edition <paramref name="id"/> fabrique par la V3 depuis sa base : son modele (v2.MAQUETTE), ses donnees (le XML que
    /// <see cref="FluxModelesHtml"/> extrait pour son processus), le greffe. Null : ce n'est pas une FUSION_RIG, ou la V3 ne sait pas encore en extraire
    /// les donnees (processus non repris), ou son modele n'est pas un .ht2 qu'elle refait (<see cref="NonRepris"/>). Le document est date de
    /// <paramref name="maintenant"/>, l'heure du greffe recue de la route (SED-015 CA05), jamais de l'horloge du serveur.
    /// </summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int id, DateTime maintenant, CancellationToken ct)
    {
        if (await EditionAsync(cn, id, ct) is not { } e) return null;
        return await DocumentAsync(cn, e, maintenant, ct);
    }

    /// <param name="word">L'imprime 3801_JLRAR avec sa maquette .docx ou .html ; null : celle que le greffe a choisie (MQTT_USE_DOCX). Les bancs qui
    /// refont un imprime d'avant ce choix demandent le .html.</param>
    internal static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, Edition e, DateTime date, CancellationToken ct, bool? word = null)
    {
        if (!FluxModelesHtml.SaitExtraire(e.Processus, e.Maquette)) return null;
        if (await ModeleAsync(cn, e.Maquette, ct) is not { } m || NonRepris(m) is not null) return null;
        if (await FluxModelesHtml.FluxAsync(cn, e, ct, date) is not { } flux) return null;
        var nom = NomFichier(e.Libelle.Length > 0 ? e.Libelle : e.Maquette);
        if (e.Maquette == "3801_JLRAR" && (word ?? m.Souple) && await FluxLrar.DocumentWordAsync(cn, e, flux, date, ct) is { } imprime)
            return new DocumentEdition(nom, null, imprime);
        if (m is { Souple: true, Change: false } && ModelesWord.Repris.Contains(e.Maquette) && await ModelesWord.DocumentAsync(cn, e, flux, date, ct) is { } docx)
            return new DocumentEdition(Path.ChangeExtension(nom, ".docx"), null, docx);
        var c = await ContexteAsync(cn, e, date, ct);
        var d = Fabriquer(m, flux, c);
        // fix-ok: la fusion web ouverte directement par Word rendait 590 glyphes sur 701.
        // PlugIn_G_FUSION_RIG.cs:110-135 passe par le convertisseur DOC du poste.
        var contenu = e.Maquette is "3801_JLRAR" or CourrierLrar.Maquette
            ? await CourrierLrar.ConvertirDocAsync(d.Octets, ct) : d.Octets;
        return new DocumentEdition(nom, null, contenu);
    }

    /// <summary>Parmi <paramref name="ids"/>, les editions FUSION_RIG non produites dont la V3 extrait les donnees (<see cref="FluxModelesHtml.SaitExtraire"/>).</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT Id, ISNULL(CodeProcessus, ''), ISNULL(CodeMaquette, '') FROM edi.Edition
            WHERE Id IN ({string.Join(", ", marques)}) AND NumeroDocument IS NULL
              AND TypeGeneration IN ('{TypeGeneration}', 'INFOGREFFE')
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            if (FluxModelesHtml.SaitExtraire(r.GetString(1), r.GetString(2))) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }

    /// <summary>Le contexte de fusion d'une edition : greffe, parametres, images, DMND_INTERROMPU de sa demande, maximum d'occurrences.</summary>
    /// <param name="commun">Un contexte du meme greffe deja lu : ses parametres et ses images resservent (plusieurs editions a la suite).</param>
    public static async Task<Contexte> ContexteAsync(SqlConnection cn, Edition e, DateTime maintenant, CancellationToken ct, Contexte? commun = null)
    {
        string? interrompu = null;
        var avecDemande = false;
        // Ces deux modèles tirent leurs données des tables V3. Ne pas relire le
        // XML d'une ancienne saisie, même si la demande migrée en contient un.
        if (e.Maquette is "3801_JLRAR" or CourrierLrar.Maquette)
            avecDemande = e.IdDemande.HasValue;
        else if (e.IdDemande is { } dmnd)
        {
            await using var cmd = new SqlCommand("SELECT CONVERT(nvarchar(max), SaisieInterrompue) FROM rcs.Demande WHERE Id = @d", cn);
            cmd.Parameters.AddWithValue("@d", dmnd);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) (avecDemande, interrompu) = (true, r.IsDBNull(0) ? null : r.GetString(0));
        }
        var max = 100;
        await using (var cmd = new SqlCommand("""
            IF OBJECT_ID(N'v2.RIG_PARAMETRE') IS NOT NULL
                SELECT TOP (1) PARAM_VALEUR_INT FROM v2.RIG_PARAMETRE WHERE PARAM_NOM = @n AND PARAM_VALEUR_INT IS NOT NULL
            """, cn))
        {
            cmd.Parameters.AddWithValue("@n", "NB_MAX_OPE_ET_ETP_" + e.Processus);
            if (await cmd.ExecuteScalarAsync(ct) is int n) max = n;
        }
        return new Contexte(commun?.Greffe ?? await GreffeAsync(cn, ct), e.Parametres, commun?.Elements ?? await ElementsAsync(cn, ct), interrompu, avecDemande,
                            maintenant, max);
    }

    /// <summary>Le libelle d'un document tel que l'agent le lit. RIG v2 nomme l'etat d'endettement par son geste (« Editer un état d'inscriptions -
    /// nouvelle génération », EcritureCommandesWeb.LibelleEtat) : la base garde ce libelle, que RIG v2 relit ; l'ecran et le fichier disent son titre.</summary>
    public static string NomClair(string libelle) => libelle == EcransMain.EcritureCommandesWeb.LibelleEtat ? "État certifié d'inscriptions" : libelle;

    /// <summary>Le nom du document : son libelle, en nom de fichier, « .doc » (une archive web que Word ouvre comme RIG v2 ouvrait son HTML).</summary>
    public static string NomFichier(string libelle)
    {
        var propre = new string([.. NomClair(libelle).Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || char.IsControl(ch) ? ' ' : ch)]).Trim();
        return (propre.Length > 80 ? propre[..80].Trim() : propre.Length == 0 ? "document" : propre) + ".doc";
    }
}
