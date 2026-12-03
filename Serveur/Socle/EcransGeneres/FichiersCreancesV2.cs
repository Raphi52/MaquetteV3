using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA LECTURE D'UN FICHIER DE CREANCES DES MANDATAIRES COMME RIG v2 (« Importer un nouveau fichier » de « Intégrer des créances »,
/// PROC_INTEGCREANCE) : le fichier en octets -> ses creances, chacune dans l'etat ou RIG v2 la sauve en creance transitoire. Aucune
/// base ici : l'ecriture est EcrivainIntegrationCreances (ImporterAsync). Lot 8 du plan-0b5d53ce (03/12/2026).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_INTEGCREANCE\INTCREA\0 Integration des fichiers\IntegrationFichier\) :
///   - IntegrationFichierCreances.cs : TraiterFichier (:24-70), le format lu sur la 1re ligne (IdentifierTypeFichier, :72-100), puis
///     Walzack (:102-224), OGMI (:226-293), Billioud (:295-418), Realisme (:420-474), Cip (:476-520) ; les caracteres remplaces
///     (:610-700) ; le format XML EDIBEL n'est pas lu par RIG v2 (:58-60 et :91-97 en commentaire) : « Format de fichier non reconnu ».
///   - CreanceFromFile.cs : le remplissage de chaque format (:115-345, :434-568), la nature admise (:570-644), les montants
///     (CalculMontantsType*, :646-845) et le passage en creance transitoire (ToCreanceTransitoire, :847-1091, ses longueurs).
/// LECTURE DU TEXTE : RIG v2 lit avec Encoding.Default et la detection du BOM (StreamReader(fichier, Encoding.Default, true)) : un
/// poste francais = Windows-1252 ; un BOM UTF-8 ou UTF-16 l'emporte. Les lignes : celles de StreamReader.ReadLine (\r\n, \n ou \r).
/// ERREURS : une <see cref="FormatNonReconnu"/> est l'ApplicationException de RIG v2 (un avertissement, :28-41) ; une
/// <see cref="FichierIllisible"/> son Exception (l'echec d'interpretation, que RIG v2 signale aussi par courriel a la hotline,
/// OPE_INTEGRER_INTEGCREANCE.cs:239-252) ; leurs messages sont ceux de RIG v2, au mot pres -- le chemin du fichier y est son nom
/// (l'ecran envoie le fichier, pas son chemin sur le poste).
/// </summary>
internal static class FichiersCreancesV2
{
    static FichiersCreancesV2() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>L'ApplicationException de RIG v2 : un fichier refuse avant toute lecture (un avertissement, pas de courriel).</summary>
    internal sealed class FormatNonReconnu(string message) : Exception(message);

    /// <summary>L'Exception de RIG v2 pendant la lecture : tout le fichier est annule (RollbackTransaction, :66-69).</summary>
    internal sealed class FichierIllisible(string message) : Exception(message);

    /// <summary>Le type garde dans CRTRA_TYPE_FICHIER (InsertionCreance(type, …), :716).</summary>
    internal const string Walzack = "Walzack", Ogmi = "OGMI", Billioud = "Billioud", Realisme = "Realisme", Cip = "Cip";

    /// <summary>Une creance lue (CreanceFromFile), ses champs aux noms de RIG v2. Null = jamais rempli par le format.</summary>
    internal sealed class CreanceLue(string nomFichier)
    {
        public string NomFichier { get; } = nomFichier;
        public string? NumPC, CiviCreancier, NomCreancier, Adr1Creancier, Adr2Creancier, CpCreancier, VilleCreancier, PaysCreancier, RefCreancier,
            ObservationCreancier, CiviMandataire, NomMandataire, Adr1Mandataire, Adr2Mandataire, CpMandataire, VilleMandataire, PaysMandataire,
            RefMandataire, ObservationMandataire, NaturePrivDeclare, NatureChiroAdmis, NaturePriviAdmis, NatureProviAdmis, NatureNonEchu,
            NatureContestation, EtatCreance, Article, DateConvocJuge, HeureConvocJuge, NomDebiteur, Privilegie, TotalProduit, Chirographaire,
            Provisionnel, Echoir, Conteste, StrPrivEchuDeclare, StrPrivNonEchuDeclare, StrChiroEchuDeclare, StrChiroNonEchuDeclare,
            StrChiroNonEchuAdmis, StrSuperPrivi, StrPriviEchuAdmis, StrPriviNonEchuAdmis, StrPriviProviAdmis, StrChiroEchuAdmis, StrChiroProviAdmis,
            NatureCreanceAdmiseVisibleDansEditionRIG;
        public double PriviEchuAdmis, PriviNonEchuAdmis, PriviProviAdmis, ChiroEchuAdmis, ChiroNonEchuAdmis, ChiroProviAdmis, SuperPrivi, Rejete,
            PrivEchuDeclare, PrivNonEchuDeclare, ChiroEchuDeclare, ChiroNonEchuDeclare, TotalDeclare;
        public bool IsOkForInsert, IsContestation, AllowZeroAmounts, IsDefautReponse;
    }

    /// <summary>Le fichier lu : son format (CRTRA_TYPE_FICHIER) et ses creances a sauver, dans l'ordre du fichier.</summary>
    internal sealed record FichierLu(string Type, IReadOnlyList<CreanceLue> Creances);

    /// <summary>
    /// Lit <paramref name="octets"/> (le fichier <paramref name="nomFichier"/>) comme TraiterFichier : le format de sa 1re ligne, puis ses
    /// creances. <paramref name="codeGreffe"/> : les regles propres a Macon (7106) et Toulouse (3102) de Walzack (:186-207).
    /// </summary>
    internal static FichierLu Lire(string nomFichier, byte[] octets, string? codeGreffe)
    {
        if (string.IsNullOrWhiteSpace(nomFichier)) throw new FormatNonReconnu("Le nom de fichier est vide.");
        var lignes = Lignes(Texte(octets));
        var type = Format(lignes.FirstOrDefault());
        if (type is null) throw new FormatNonReconnu("Format de fichier non reconnu.");
        var creances = new List<CreanceLue>();
        switch (type)
        {
            case Walzack: LireWalzack(nomFichier, lignes, codeGreffe, creances); break;
            case Ogmi: LireOgmi(nomFichier, lignes, creances); break;
            case Billioud: LireBillioud(nomFichier, lignes, creances); break;
            case Realisme: LireRealisme(nomFichier, lignes, creances); break;
            case Cip: LireCip(nomFichier, lignes, creances); break;
        }
        return new FichierLu(type, creances);
    }

    /// <summary>Le texte du fichier comme le StreamReader de RIG v2 : un BOM decide, sinon Windows-1252 (Encoding.Default d'un poste francais).</summary>
    internal static string Texte(byte[] o)
    {
        if (o.Length >= 3 && o[0] == 0xEF && o[1] == 0xBB && o[2] == 0xBF) return new UTF8Encoding(false).GetString(o, 3, o.Length - 3);
        if (o.Length >= 2 && o[0] == 0xFF && o[1] == 0xFE) return Encoding.Unicode.GetString(o, 2, o.Length - 2);
        if (o.Length >= 2 && o[0] == 0xFE && o[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(o, 2, o.Length - 2);
        return Encoding.GetEncoding(1252).GetString(o);
    }

    /// <summary>Les lignes de StreamReader.ReadLine : coupees sur \r\n, \n ou \r ; pas de ligne vide apres le dernier saut.</summary>
    internal static List<string> Lignes(string texte)
    {
        var lignes = new List<string>();
        var debut = 0;
        for (var i = 0; i < texte.Length; i++)
        {
            if (texte[i] is not ('\r' or '\n')) continue;
            lignes.Add(texte[debut..i]);
            if (texte[i] == '\r' && i + 1 < texte.Length && texte[i + 1] == '\n') i++;
            debut = i + 1;
        }
        if (debut < texte.Length) lignes.Add(texte[debut..]);
        return lignes;
    }

    /// <summary>IdentifierTypeFichier (:72-100) ; null = « Format de fichier non reconnu. » (XML EDIBEL compris, non lu par RIG v2).</summary>
    internal static string? Format(string? premiere)
    {
        if (premiere is null) return null;
        var l = premiere.ToUpper(CultureInfo.GetCultureInfo("fr-FR"));
        if (l.StartsWith("<NUM_GREFFE>", StringComparison.Ordinal)) return Walzack;
        if (l.StartsWith("\"NUM_GREFFE\"", StringComparison.Ordinal)) return Ogmi;
        if (l.StartsWith("FORMAT BILLIOUD-VIENNE", StringComparison.Ordinal)) return Billioud;
        if (l.StartsWith("REALISME", StringComparison.Ordinal)) return Realisme;
        if (l.StartsWith("CIP", StringComparison.Ordinal)) return Cip;
        return null;
    }

    private static readonly int[] JetonsWalzack = [32, 34, 35];
    private static readonly Regex ChevronSeul = new(@"(.)(>)([^<\r\n])", RegexOptions.CultureInvariant);

    // TraiterFichierTypeWalzack (:102-224).
    private static void LireWalzack(string fichier, List<string> lignes, string? codeGreffe, List<CreanceLue> creances)
    {
        var incomplete = string.Empty;
        int numero = 0, jetons = 0, ouvrants = 0, fermants = 0;
        foreach (var line in lignes)
        {
            numero++;
            if (string.IsNullOrWhiteSpace(line.Trim())) continue;
            if (jetons == 0)
            {
                Compter(line, ref ouvrants, ref fermants);
                var haut = line.ToUpper(CultureInfo.GetCultureInfo("fr-FR"));
                if (haut.Contains("<CRE_CIVILITE>", StringComparison.Ordinal)) { ouvrants--; fermants--; }
                if (haut.Contains("<MAN_CIVILITE>", StringComparison.Ordinal)) { ouvrants--; fermants--; }
                if (ouvrants != fermants || !JetonsWalzack.Contains(ouvrants))
                    throw new FichierIllisible($"L'entête du fichier {fichier} ne contient pas {string.Join(" ou ", JetonsWalzack)} éléments : Ligne n°{numero} - {line}");
                jetons = ouvrants;
                ouvrants = 0;
                fermants = 0;
                continue;
            }
            var formatee = ChevronSeul.Replace(RemplacerWalzack(line), "$1$3");
            Compter(formatee, ref ouvrants, ref fermants);
            if (ouvrants != fermants) { incomplete += formatee; continue; }
            ouvrants = 0;
            fermants = 0;
            if (incomplete.Length > 0) { formatee = incomplete + formatee; incomplete = string.Empty; }
            var data = formatee.Replace("<", "").Split('>');
            if (data.Length < jetons)
                throw new FichierIllisible($"La ligne suivante du fichier {fichier} ne contient pas {jetons} éléments : Ligne n°{numero} - {formatee}");
            var c = new CreanceLue(fichier);
            RemplirWalzackOuOgmi(c, data);
            if (data.Length > 33) { c.PaysCreancier = data[32]; c.PaysMandataire = data[33]; }
            if (!string.IsNullOrEmpty(c.Article) && !string.IsNullOrEmpty(c.Conteste))
            {
                var article = c.Article.ToUpperInvariant();
                if ((!article.EndsWith('D') || article.Contains("624-1D") || article.Contains("624-2D") || article.Contains("624-3D")) && !article.Contains("72"))
                {
                    if (article == "L 624-3") c.IsDefautReponse = true;
                    else
                    {
                        if (!string.IsNullOrEmpty(c.ObservationCreancier))
                        {
                            var obs = c.ObservationCreancier.ToUpperInvariant();
                            if (obs.Contains("CONTESTATION") || obs.Contains("CONTESTE")) c.IsContestation = true;
                        }
                        if (article.Contains("104") || article.Contains("624-1") || article.Contains("624-2") || article.Contains("624-3")
                            || article.Contains("621-104")) c.IsContestation = true;
                    }
                }
            }
            if (!c.IsOkForInsert) continue;
            CalculThiebaud(c);
            // Macon convoque les provisionnelles comme les contestees (:186-190).
            if ((c.PriviProviAdmis > 0 || c.ChiroProviAdmis > 0) && codeGreffe == "7106") { c.IsContestation = true; c.IsDefautReponse = false; }
            if (c.Rejete == 0) c.EtatCreance = "1";
            else if (c.Article is not null)
            {
                var article = c.Article.ToUpperInvariant();
                if (article.EndsWith('D') || article.Contains("72")) c.EtatCreance = "3";
                else
                {
                    c.EtatCreance = "2";
                    // Toulouse : une contestation (:201-205).
                    if (codeGreffe == "3102" && article != "L 624-3") { c.IsContestation = true; c.IsDefautReponse = false; }
                }
            }
            creances.Add(c);
        }
    }

    // TraiterFichierTypeOGMI (:226-293).
    private static void LireOgmi(string fichier, List<string> lignes, List<CreanceLue> creances)
    {
        const int jetons = 37;
        var numero = 0;
        foreach (var line in lignes)
        {
            numero++;
            if (numero <= 1 || string.IsNullOrWhiteSpace(line.Trim())) continue;
            var formatee = RemplacerWalzack(line);
            var data = formatee.Split("\",\"");
            if (data.Length < jetons)
                throw new FichierIllisible($"La ligne suivante du fichier {fichier} ne contient pas {jetons} éléments : Ligne n°{numero} - {formatee}");
            if (data[0].Length > 0) data[0] = data[0][1..];
            if (data[^1].Length > 0) data[^1] = data[^1][..^1];
            var c = new CreanceLue(fichier);
            RemplirWalzackOuOgmi(c, data);
            var observations = (data[33] + " " + data[34] + " " + data[35] + " " + data[36]).Trim();
            if (!string.IsNullOrEmpty(observations)) c.ObservationCreancier = observations;
            if (!string.IsNullOrEmpty(c.Article) && !string.IsNullOrEmpty(c.Conteste))
            {
                var article = c.Article.ToUpperInvariant();
                if (article == "72") c.IsContestation = true;
                else if (article.StartsWith('C'))
                {
                    if (article.StartsWith("C3", StringComparison.Ordinal)) c.IsDefautReponse = true;
                    else c.IsContestation = true;
                }
                else if (!article.EndsWith('D') && !article.StartsWith("72", StringComparison.Ordinal)) c.IsContestation = true;
            }
            if (!c.IsOkForInsert) continue;
            CalculThiebaud(c);
            if (c.Rejete == 0) c.EtatCreance = "1";
            else if (!string.IsNullOrEmpty(c.Article))
            {
                var article = c.Article.ToUpperInvariant();
                c.EtatCreance = article == "72" ? "2" : article.EndsWith('D') || article.StartsWith("72", StringComparison.Ordinal) ? "3" : "2";
            }
            creances.Add(c);
        }
    }

    // TraiterFichierTypeBillioud (:295-418) : un en-tete « FORMAT BILLIOUD-VIENNE » de 8 lignes par PC, puis « @ » + 23 lignes par creance.
    private static void LireBillioud(string fichier, List<string> lignes, List<CreanceLue> creances)
    {
        const int taille = 23;
        bool privilegieVerifie = false, chiroVerifie = false, entete = false;
        string numPc = string.Empty, debiteur = string.Empty;
        var numero = 0;
        var i = 0;
        string Suivante()
        {
            if (i >= lignes.Count) throw new InvalidOperationException();
            numero++;
            return RemplacerBillioud(lignes[i++]).Trim();
        }
        while (i < lignes.Count)
        {
            var line = lignes[i++];
            numero++;
            if (string.IsNullOrWhiteSpace(line.Trim())) continue;
            var formatee = RemplacerBillioud(line);
            if (formatee.Trim().StartsWith("FORMAT BILLIOUD-VIENNE", StringComparison.Ordinal))
            {
                entete = true;
                privilegieVerifie = false;
                chiroVerifie = false;
                try
                {
                    privilegieVerifie = Suivante() == "PRIVILEGIE VERIFIE : OUI";
                    chiroVerifie = Suivante() == "CHIRO VERIFIE : OUI";
                    debiteur = Suivante();
                    Suivante(); Suivante(); Suivante();
                    numPc = Suivante();
                }
                catch (InvalidOperationException)
                {
                    throw new FichierIllisible($"Entête \"FORMAT BILLIOUD-VIENNE\" incomplet dans le fichier {fichier} : Ligne n°{numero}{Environment.NewLine}L'entête doit comporter 8 lignes.");
                }
                continue;
            }
            if (!entete) throw new FichierIllisible($"Entête \"FORMAT BILLIOUD-VIENNE\" non trouvé dans le fichier {fichier} : Ligne n°{numero}");
            if (!formatee.StartsWith('@')) throw new FichierIllisible($"@ non trouvé dans le fichier {fichier} pour la PC \"{numPc}\" - ligne n°{numero}");
            var data = new string[taille];
            try
            {
                for (var k = 0; k < taille; k++) data[k] = Suivante();
            }
            catch (InvalidOperationException)
            {
                throw new FichierIllisible($"Créance incomplète dans le fichier {fichier} : Ligne n°{numero}{Environment.NewLine}Une créance doit comporter {taille} lignes.");
            }
            if (!(privilegieVerifie || chiroVerifie) || data[22] == "1") continue;
            var c = new CreanceLue(fichier);
            RemplirBillioud(c, numPc, debiteur, data);
            CalculBillioud(c);
            var rienPrivi = true;
            if (privilegieVerifie)
            {
                if (c.PrivEchuDeclare == 0 && c.PrivNonEchuDeclare == 0 && c.PriviEchuAdmis == 0 && c.PriviNonEchuAdmis == 0 && c.PriviProviAdmis == 0 && c.SuperPrivi == 0)
                    rienPrivi = true;
                else
                {
                    rienPrivi = false;
                    // Un declare sans admis : « une ordonnance d'admission pour 0 » (Me Calmon, :366-370).
                    if (c.PriviEchuAdmis == 0 && c.PriviNonEchuAdmis == 0 && c.PriviProviAdmis == 0 && c.SuperPrivi == 0) c.AllowZeroAmounts = true;
                }
            }
            var rienChiro = true;
            if (chiroVerifie)
            {
                if (c.ChiroEchuDeclare == 0 && c.ChiroNonEchuDeclare == 0 && c.ChiroEchuAdmis == 0 && c.ChiroNonEchuAdmis == 0 && c.ChiroProviAdmis == 0)
                    rienChiro = true;
                else
                {
                    rienChiro = false;
                    if (c.ChiroEchuAdmis == 0 && c.ChiroNonEchuAdmis == 0 && c.ChiroProviAdmis == 0) c.AllowZeroAmounts = true;
                }
            }
            if (!rienPrivi || !rienChiro) creances.Add(c);
        }
    }

    // TraiterFichierTypeRealisme (:420-474) : des enregistrements de 729 caracteres, la ligne « REALISME » ignoree.
    private static void LireRealisme(string fichier, List<string> lignes, List<CreanceLue> creances)
    {
        const int taille = 729;
        var tout = new StringBuilder();
        foreach (var line in lignes)
            if (!string.Equals(line.Trim().ToUpperInvariant(), "REALISME", StringComparison.Ordinal)) tout.Append(line);
        var texte = tout.ToString();
        if (texte.Length % taille != 0) throw new FichierIllisible($"Longueur incorrecte du fichier {fichier}");
        texte = texte.Replace("¨", " ");
        for (var p = 0; texte.Length >= p + taille; p += taille)
        {
            var c = new CreanceLue(fichier);
            RemplirRealisme(c, texte.Substring(p, taille));
            c.StrPrivNonEchuDeclare = string.Empty;
            c.StrChiroEchuDeclare = string.Empty;
            CalculRealisme(c);
            c.EtatCreance = c.Rejete == 0 ? "1"
                : c.PriviEchuAdmis + c.PriviNonEchuAdmis + c.PriviProviAdmis + c.ChiroEchuAdmis + c.ChiroNonEchuAdmis + c.ChiroProviAdmis + c.SuperPrivi == 0 ? "3" : "1";
            creances.Add(c);
        }
    }

    // TraiterFichierTypeCip (:476-520) : le n° de PC sur la ligne « CIP » (caracteres 21 a 28), puis des enregistrements de 729 caracteres.
    private static void LireCip(string fichier, List<string> lignes, List<CreanceLue> creances)
    {
        const int taille = 729;
        var numPc = string.Empty;
        var tout = new StringBuilder();
        foreach (var line in lignes)
        {
            var formatee = RemplacerCipLigne(line)!;
            if (formatee.ToUpperInvariant().StartsWith("CIP", StringComparison.Ordinal)) { if (formatee.Length > 27) numPc = formatee.Substring(20, 8); }
            else if (formatee.Trim().Length > 0) tout.Append(formatee);
        }
        var texte = tout.ToString();
        if (texte.Length % taille != 0) throw new FichierIllisible($"Longueur incorrecte du fichier {fichier}");
        texte = texte.Replace("¨", "");
        for (var p = 0; texte.Length >= p + taille; p += taille)
        {
            var c = new CreanceLue(fichier);
            RemplirRealisme(c, texte.Substring(p, taille));
            c.NumPC = numPc;
            CalculCip(c);
            creances.Add(c);
        }
    }

    // _FillFromWalzackOrOGMI (CreanceFromFile.cs:115-172).
    private static void RemplirWalzackOuOgmi(CreanceLue c, string[] d)
    {
        c.NumPC = d[0].Replace(" ", "");
        c.NomDebiteur = d[1];
        c.CiviCreancier = string.Empty;
        c.NomCreancier = d[3]; c.Adr1Creancier = d[4]; c.Adr2Creancier = d[5]; c.CpCreancier = d[6]; c.VilleCreancier = d[7]; c.RefCreancier = d[8];
        c.ObservationCreancier = d[9] + " " + d[28];
        c.CiviMandataire = string.Empty;
        c.NomMandataire = d[10]; c.Adr1Mandataire = d[11]; c.Adr2Mandataire = d[12]; c.CpMandataire = d[13]; c.VilleMandataire = d[14]; c.RefMandataire = d[15];
        c.ObservationMandataire = d[16] + " " + d[32];
        c.NaturePrivDeclare = string.Empty;
        c.NatureChiroAdmis = d[21]; c.NaturePriviAdmis = d[19]; c.NatureProviAdmis = d[23]; c.NatureNonEchu = d[25]; c.NatureContestation = d[27];
        c.Article = d[29]; c.DateConvocJuge = d[30]; c.HeureConvocJuge = d[31];
        c.Privilegie = d[18]; c.TotalProduit = d[17]; c.Chirographaire = d[20]; c.Provisionnel = d[22]; c.Echoir = d[24]; c.Conteste = d[26];
        c.StrPrivEchuDeclare = c.StrPrivNonEchuDeclare = c.StrChiroEchuDeclare = c.StrChiroNonEchuDeclare = c.StrChiroNonEchuAdmis = string.Empty;
        c.StrSuperPrivi = c.StrPriviEchuAdmis = c.StrPriviNonEchuAdmis = c.StrPriviProviAdmis = c.StrChiroEchuAdmis = c.StrChiroProviAdmis = string.Empty;
        c.IsOkForInsert = true;
        c.IsContestation = false;
        c.IsDefautReponse = false;
        c.NatureCreanceAdmiseVisibleDansEditionRIG = NatureWalzack(c);
    }

    // FillFromBillioud (CreanceFromFile.cs:191-344) : l'adresse peut porter le code postal sur l'une des trois lignes.
    private static void RemplirBillioud(CreanceLue c, string numPc, string debiteur, string[] d)
    {
        c.NumPC = numPc;
        c.NomDebiteur = debiteur;
        c.CiviCreancier = string.Empty;
        c.NomCreancier = d[0];
        c.Adr1Creancier = d[1];
        (c.Adr2Creancier, c.CpCreancier, c.VilleCreancier, c.RefCreancier) = (string.Empty, string.Empty, string.Empty, string.Empty);
        if (d[2].Length > 5 && d[2].Substring(5, 1) == " ")
        {
            (c.CpCreancier, c.VilleCreancier) = CodePostalVille(d[2]);
            c.Adr2Creancier = string.Empty;
            c.RefCreancier = d[3];
        }
        else if (d[2].Length == 0 && d[1].Length > 5 && d[1].Substring(5, 1) == " ")
        {
            (c.CpCreancier, c.VilleCreancier) = CodePostalVille(d[1]);
            c.Adr1Creancier = string.Empty;
            c.Adr2Creancier = string.Empty;
            c.RefCreancier = d[3];
        }
        if (c.CpCreancier.Length == 0 && d[1].Length > 0 && d[2].Length > 0 && d[3].Length > 0 && d[3].Length > 5 && d[3].Substring(5, 1) == " ")
        {
            (c.CpCreancier, c.VilleCreancier) = CodePostalVille(d[3]);
            c.Adr2Creancier = d[2];
            c.RefCreancier = string.Empty;
        }
        if (c.CpCreancier.Length == 0)
        {
            c.VilleCreancier = d[2];
            c.Adr2Creancier = string.Empty;
            c.RefCreancier = d[3];
        }
        c.CiviMandataire = string.Empty;
        c.NomMandataire = d[4];
        c.Adr1Mandataire = d[5];
        (c.Adr2Mandataire, c.CpMandataire, c.VilleMandataire, c.RefMandataire) = (string.Empty, string.Empty, string.Empty, string.Empty);
        if (d[6].Length > 5 && d[6].Substring(5, 1) == " ")
        {
            (c.CpMandataire, c.VilleMandataire) = CodePostalVille(d[6]);
            c.Adr2Mandataire = string.Empty;
            c.RefMandataire = d[7];
        }
        if (c.CpMandataire.Length == 0 && d[7].Length > 5 && d[7].Substring(5, 1) == " ")
        {
            (c.CpMandataire, c.VilleMandataire) = CodePostalVille(d[7]);
            c.Adr2Mandataire = d[6];
            c.RefMandataire = string.Empty;
        }
        if (c.CpMandataire.Length == 0)
        {
            c.VilleMandataire = d[6];
            c.Adr2Mandataire = string.Empty;
            c.RefMandataire = d[7];
        }
        c.ObservationCreancier = (d[18] + " " + d[19] + " " + d[20] + " " + d[21]).Trim();
        c.ObservationMandataire = string.Empty;
        c.NaturePrivDeclare = d[10];
        c.NatureChiroAdmis = string.Empty;
        c.NaturePriviAdmis = d[15];
        c.NatureProviAdmis = c.NatureNonEchu = c.NatureContestation = string.Empty;
        c.EtatCreance = "1";
        c.Article = c.DateConvocJuge = c.HeureConvocJuge = string.Empty;
        c.Privilegie = d[13];
        c.StrPrivEchuDeclare = d[8]; c.StrPrivNonEchuDeclare = d[9]; c.StrChiroEchuDeclare = d[11]; c.StrChiroNonEchuDeclare = d[12];
        c.StrChiroNonEchuAdmis = d[17]; c.Chirographaire = d[16]; c.Echoir = d[14];
        c.TotalProduit = c.Provisionnel = c.Conteste = string.Empty;
        c.StrSuperPrivi = c.StrPriviEchuAdmis = c.StrPriviNonEchuAdmis = c.StrPriviProviAdmis = c.StrChiroEchuAdmis = c.StrChiroProviAdmis = string.Empty;
        c.IsOkForInsert = true;
        c.IsContestation = d[22] == "1";
        c.NatureCreanceAdmiseVisibleDansEditionRIG = NatureBillioud(c.NaturePriviAdmis);
    }

    /// <summary>« 75001 PARIS » -> (75001, PARIS) ; un code postal non numerique : la ligne entiere en ville (:210-219).</summary>
    private static (string Cp, string Ville) CodePostalVille(string ligne)
        => int.TryParse(ligne[..5], NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ? (ligne[..5], ligne[6..]) : (string.Empty, ligne);

    // FillRealismeData (CreanceFromFile.cs:451-568) : des zones de largeur fixe.
    private static void RemplirRealisme(CreanceLue c, string d)
    {
        var p = 0;
        string Zone(int n) { var z = d.Substring(p, n).Trim(); p += n; return z; }
        c.NumPC = Zone(8); c.NomDebiteur = Zone(30);
        c.CiviCreancier = string.Empty;
        c.NomCreancier = Zone(30); c.Adr1Creancier = Zone(30); c.Adr2Creancier = Zone(30); c.CpCreancier = Zone(5); c.VilleCreancier = Zone(30); c.RefCreancier = Zone(30);
        c.CiviMandataire = string.Empty;
        c.NomMandataire = Zone(30); c.Adr1Mandataire = Zone(30); c.Adr2Mandataire = Zone(30); c.CpMandataire = Zone(5); c.VilleMandataire = Zone(30); c.RefMandataire = Zone(30);
        p += 12;
        c.StrSuperPrivi = Zone(12);
        p += 20;
        c.StrPrivNonEchuDeclare = Zone(12); c.StrPriviEchuAdmis = Zone(12); c.StrPriviNonEchuAdmis = Zone(12); c.StrPriviProviAdmis = Zone(12);
        p += 20;
        c.StrChiroEchuDeclare = Zone(12); c.StrChiroEchuAdmis = Zone(12); c.StrChiroNonEchuAdmis = Zone(12); c.StrChiroProviAdmis = Zone(12);
        p += 20;
        c.Conteste = Zone(12);
        p += 6;
        c.ObservationCreancier = Zone(90);
        c.ObservationMandataire = c.ObservationCreancier;
        c.NatureCreanceAdmiseVisibleDansEditionRIG = Zone(90);
        c.IsOkForInsert = true;
        c.IsContestation = d.Substring(p, 1) == "O";
        c.NaturePrivDeclare = c.NatureChiroAdmis = c.NaturePriviAdmis = c.NatureProviAdmis = c.NatureNonEchu = c.NatureContestation = string.Empty;
        c.Article = c.DateConvocJuge = c.HeureConvocJuge = string.Empty;
    }

    // ComputeNatureCreanceFromWalzack (:570-595).
    private static string NatureWalzack(CreanceLue c)
    {
        var provi = c.NatureProviAdmis!.Trim().ToUpperInvariant();
        var nonEchu = c.NatureNonEchu!.Trim().ToUpperInvariant();
        var s1 = nonEchu is "CHIROGRAPHAIRE" or "CHIROGRAPHAIRES" || nonEchu.Length == 0 ? string.Empty : " / " + c.NatureNonEchu;
        var s2 = provi is "CHIROGRAPHAIRE" or "CHIROGRAPHAIRES" || provi.Length == 0 ? string.Empty : " / " + c.NatureProviAdmis;
        return c.NaturePriviAdmis + s1 + s2;
    }

    // ComputeNatureCreanceFromBillioud (:597-644), libelles au caractere pres.
    private static string NatureBillioud(string? code) => code?.Trim() switch
    {
        "1" => "Bailleur", "2" => "Crédit -bail", "3" => "Droits d 'auteurs", "4" => "Droit de rétention", "5" => "Droits de Douanes",
        "6" => "Droits pétroliers", "7" => "Droits sur alcools", "8" => "Frais de conservatio", "9" => "Frais de justice", "10" => "Gage",
        "11" => "Hypothèque", "12" => "Nantissement", "13" => "P.N.O.M.", "14" => "Priv.de vendeur", "15" => "Privilège fiscal",
        "16" => "Privilège social", "17" => "Réserve de propriété", "18" => "Subsides", "19" => "Super -Privilège", "20" => "Warrants",
        "21" => "Copropriété", _ => string.Empty,
    };

    // CalculMontantsTypeThiebaud (:646-702).
    private static void CalculThiebaud(CreanceLue c)
    {
        if (Nombre(c.Privilegie, out var d))
        {
            var nature = c.NaturePriviAdmis!.ToUpperInvariant();
            if (nature.Contains("CHIROGRAPHAIRE")) c.ChiroEchuAdmis = d;
            else if (nature.Contains("SUPERPRIVILEGE") || nature.Contains("SPSA ")) c.SuperPrivi = d;
            else c.PriviEchuAdmis = d;
        }
        if (Nombre(c.TotalProduit, out d)) c.TotalDeclare = d;
        if (Nombre(c.Chirographaire, out d)) c.ChiroEchuAdmis += d;
        if (Nombre(c.Provisionnel, out d))
        {
            if (c.NatureProviAdmis!.ToUpperInvariant().Contains("CHIROGRAPHAIRE")) c.ChiroProviAdmis = d;
            else c.PriviProviAdmis = d;
        }
        if (Nombre(c.Echoir, out d))
        {
            if (c.NatureNonEchu!.ToUpperInvariant().Contains("CHIROGRAPHAIRE")) c.ChiroNonEchuAdmis = d;
            else c.PriviNonEchuAdmis = d;
        }
        if (Nombre(c.Conteste, out d)) c.Rejete = d;
        // Villefranche (:697-700).
        if (!string.IsNullOrWhiteSpace(c.ObservationCreancier) && c.ObservationCreancier.Contains("SUPERPRIVILEGIE"))
            c.SuperPrivi = c.TotalDeclare - c.PriviEchuAdmis - c.PriviNonEchuAdmis - c.PriviProviAdmis - c.ChiroEchuAdmis - c.ChiroNonEchuAdmis
                           - c.ChiroProviAdmis - c.Rejete - c.PrivEchuDeclare - c.PrivNonEchuDeclare - c.ChiroEchuDeclare - c.ChiroNonEchuDeclare;
    }

    // CalculMontantsTypeBillioud (:704-753).
    private static void CalculBillioud(CreanceLue c)
    {
        if (Nombre(c.Privilegie, out var d))
        {
            if (c.NaturePriviAdmis!.ToUpperInvariant() == "19") c.SuperPrivi = d;
            else c.PriviEchuAdmis = d;
        }
        if (Nombre(c.StrPrivEchuDeclare, out d)) c.PrivEchuDeclare = d;
        if (Nombre(c.StrPrivNonEchuDeclare, out d)) c.PrivNonEchuDeclare = d;
        if (Nombre(c.StrChiroEchuDeclare, out d)) c.ChiroEchuDeclare = d;
        if (Nombre(c.StrChiroNonEchuDeclare, out d)) c.ChiroNonEchuDeclare = d;
        c.TotalDeclare = c.PrivEchuDeclare + c.PrivNonEchuDeclare + c.ChiroEchuDeclare + c.ChiroNonEchuDeclare;
        if (Nombre(c.Echoir, out d)) c.PriviNonEchuAdmis = d;
        if (Nombre(c.Chirographaire, out d)) c.ChiroEchuAdmis = d;
        if (Nombre(c.StrChiroNonEchuAdmis, out d)) c.ChiroNonEchuAdmis = d;
    }

    // CalculMontantsTypeRealisme (:755-798).
    private static void CalculRealisme(CreanceLue c)
    {
        if (Nombre(c.StrSuperPrivi, out var d)) c.SuperPrivi = d;
        if (Nombre(c.StrPriviEchuAdmis, out d)) c.PriviEchuAdmis = d;
        if (Nombre(c.StrPriviNonEchuAdmis, out d)) c.PriviNonEchuAdmis = d;
        if (Nombre(c.StrPriviProviAdmis, out d)) c.PriviProviAdmis = d;
        if (Nombre(c.StrChiroEchuAdmis, out d)) c.ChiroEchuAdmis = d;
        if (Nombre(c.StrChiroNonEchuAdmis, out d)) c.ChiroNonEchuAdmis = d;
        if (Nombre(c.StrChiroProviAdmis, out d)) c.ChiroProviAdmis = d;
        if (Nombre(c.StrPrivNonEchuDeclare, out d)) c.PrivNonEchuDeclare = d;
        if (Nombre(c.StrChiroEchuDeclare, out d)) c.ChiroEchuDeclare = d;
        if (Nombre(c.Conteste, out d)) c.Rejete = d;
    }

    // CalculMontantsTypeCip (:800-845) : des centimes ; un provisionnel efface les autres admis (mail Prayer du 28/11/2005).
    private static void CalculCip(CreanceLue c)
    {
        CalculRealisme(c);
        c.PriviProviAdmis /= 100;
        c.ChiroProviAdmis /= 100;
        if (c.PriviProviAdmis != 0 || c.ChiroProviAdmis != 0)
        {
            c.SuperPrivi = c.PriviEchuAdmis = c.PriviNonEchuAdmis = c.ChiroEchuAdmis = c.ChiroNonEchuAdmis = 0;
        }
        else
        {
            c.SuperPrivi /= 100; c.PriviEchuAdmis /= 100; c.PriviNonEchuAdmis /= 100; c.ChiroEchuAdmis /= 100; c.ChiroNonEchuAdmis /= 100;
        }
        c.PrivNonEchuDeclare /= 100;
        c.ChiroEchuDeclare /= 100;
        c.Rejete /= 100;
        c.EtatCreance = c.Rejete == 0 ? "1"
            : c.PriviEchuAdmis + c.PriviNonEchuAdmis + c.PriviProviAdmis + c.ChiroEchuAdmis + c.ChiroNonEchuAdmis + c.ChiroProviAdmis + c.SuperPrivi == 0 ? "3" : "1";
        c.TotalDeclare = c.PrivEchuDeclare + c.PrivNonEchuDeclare + c.ChiroEchuDeclare + c.ChiroNonEchuDeclare;
        if (c.IsContestation) c.Rejete = c.PrivEchuDeclare + c.PrivNonEchuDeclare + c.ChiroEchuDeclare + c.ChiroNonEchuDeclare;
    }

    /// <summary>_TryStringToDouble (:1100-1105) : espaces retires, la virgule en point.</summary>
    private static bool Nombre(string? s, out double d)
    {
        d = double.NaN;
        return !string.IsNullOrWhiteSpace(s)
               && double.TryParse(s.Replace(" ", "").Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out d);
    }

    private static void Compter(string s, ref int ouvrants, ref int fermants)
    {
        foreach (var c in s)
        {
            if (c == '<') ouvrants++;
            else if (c == '>') fermants++;
        }
    }

    // ReplaceSpecialCharactersForWalzack (:610-628) : les caracteres d'un fichier ecrit en page de code DOS, lus en Windows-1252.
    private static string RemplacerWalzack(string s) => s.Replace("Ž", "é").Replace("ˆ", "à").Replace("”", "î").Replace("™", "ô").Replace("ƒ", "É")
        .Replace("¨", "").Replace("Ÿ", "ü").Replace("Û", "€").Replace("¡", "°").Replace("\u0090", "ê").Replace("\u008F", "è");

    private static string RemplacerBillioud(string s) => s.Replace("¨", "");

    // ReplaceSpecialCharactersForCip (:673-689), par ligne.
    private static string? RemplacerCipLigne(string? s) => s?.Replace("Ž", "é").Replace("\u008F", "è").Replace("”", "î").Replace("™", "ô")
        .Replace("ƒ", "É").Replace("Š", "è").Replace("\r", "").Replace("\n", "").Replace("\u001a", "");
}
