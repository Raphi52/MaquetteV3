using System.IO;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using RigV3.Contrats.EcransGeneres;

namespace RigV3Desktop.Pont;

// LA MINUTE D'UNE DECISION ASSEMBLEE PAR LE WORD DU POSTE (lot 4 du plan-e9308773, 19/12/2026 ; decision de Raphael Vilain, conv-2904 :
// « reprendre les gabarits REDA en base et assembler avec le Word du poste »). Le serveur V3 n'appelle jamais Word (Microsoft ne prend pas en
// charge Office pilote sans utilisateur, KB 257757) : il envoie un PaquetMinuteReda (Serveur\Socle\Editions\MinutesAudience.cs) et ce
// fichier en fait la minute, dans l'ordre de RIG v2 (RigEditionLot2\REDA\TemplateDocumentREDA.cs:117-156, GenererEditionREDA) :
//   1. l'en-tete de page (_CreerEnTeteDocument) : en-tetes et pieds effaces, le texte du reglage aligne a droite, un mot entre % devenu un
//      champ Word, puis un paragraphe vide ;
//   2. le tableau de tete (_InsererDebutFinDocument) : ses deux lignes recoivent celles du tableau du gabarit d'en-tete ; sans tableau en tete
//      du jugement, un tableau de 2 x 2 (1re ligne fusionnee) est cree ; un tableau qui n'a pas 2 lignes, ou pas 2 cellules en 2e ligne, est
//      refuse avec le message de RIG v2 (Ecriture Word\GenerationReda.cs:1180-1205) ; puis les mesures (FormaterTableauPremierePage) ;
//      le gabarit de fin ajoute en fin de document ;
//   3. le DataMatrix de debut (_InsererDataMatrixDebut) : dans la 1re cellule, a droite, devant le texte, suivi de deux paragraphes ;
//   4. les sections d'edition (SectionREDA.cs) : une section repetee (occurrence au-dessus de 1) recopiee une fois par ligne ; chaque champ
//      DOCVARIABLE renomme « nom(#)rang » et sa valeur posee si elle n'est pas blanche (la ligne de son rang dans sa section, sinon une section
//      englobante) ; puis une section sans ligne (persistance 0) videe ;
//   5. le DataMatrix de fin (_InsererDataMatrixFin) : en fin de document, a droite, texte autour.
// Sans presse-papiers (RIG v2 copie-colle par la Selection, GenerationReda.cs:1186-1230 : le presse-papiers de l'agent serait ecrase) : le
// contenu passe par Range.FormattedText et InsertFile. Les macros du jugement (son projet VBA) ne s'executent jamais : AutomationSecurity force
// leur desactivation. Une instance de Word a soi, sans fenetre, quittee a la fin ; jamais une fenetre Word de l'agent. Une minute a la fois.
// Ce fichier est aussi compile dans le banc tests\EditionsCheck (lien dans son .csproj) : il ne depend que de Contrats.

/// <summary>Une minute que Word n'assemble pas : le motif se montre a la place du document.</summary>
public sealed class RefusMinuteReda(string motif) : Exception(motif);

public static class AssemblageMinuteReda
{
    /// <summary>Au-dela, l'assemblage est abandonne (Word bloque sur un document) : le motif le dit.</summary>
    public static readonly TimeSpan Delai = TimeSpan.FromSeconds(90);

    public const string SansWord = "Word n'est pas installé sur ce poste : la minute ne peut pas s'assembler ici.";

    /// <summary>Le message de RIG v2 pour un tableau de tete deforme (GenerationReda.cs:1180-1187).</summary>
    public static string MessageTableauDeforme(string numRole) =>
        "ATTENTION " + Environment.NewLine + "Instance n° : " + numRole + Environment.NewLine +
        "Une mauvaise manipulation a modifié le tableau en entête de votre décision." + Environment.NewLine +
        "L'impression légale ne sera pas générée." + Environment.NewLine +
        "Vous devez corriger la décision en (au choix) : " + Environment.NewLine +
        " - supprimant le tableau afin qu'il soit regénéré correctement" + Environment.NewLine +
        " - remettant le tableau au bon format si il est en votre possession (recommandé).";

    public const string SansTableauEntete = "Impossible de trouver un tableau dans le document entête";

    public const string Illisible = "La minute reçue du serveur est illisible.";

    /// <summary>Le document d'une edition tel que le poste le montre : une minute REDA non produite (<see cref="PaquetMinuteReda.Type"/>) est
    /// assemblee ici par Word ; un paquet illisible, ou une minute que Word refuse, rend un document sans contenu avec son motif ; tout autre
    /// document passe tel quel. Les DEUX entrees de « Visualiser » y passent (conv-2904 : le tableau des editions d'un geste montrait le paquet
    /// comme un PDF) : l'apercu (Pont\ApercuEditionPlan.cs) et le tableau des editions (Pont\EcranGenereEditions.cs, EcranGenere.OuvrirEdition).</summary>
    public static async Task<DocumentEdition> DocumentAssembleAsync(DocumentEdition document, CancellationToken ct = default)
    {
        if (document.Type != PaquetMinuteReda.Type) return document;
        if (document.Contenu is not { } json || PaquetMinuteReda.DepuisJson(json) is not { } paquet)
            return new DocumentEdition("", null, null, Illisible);
        try
        {
            var contenu = await AssemblerAsync(paquet, ct);
            return paquet.Annexes is null
                ? new DocumentEdition(paquet.NomDocument, null, contenu)
                : new DocumentEdition(Path.ChangeExtension(paquet.NomDocument, ".pdf"), "application/pdf", contenu);
        }
        catch (RefusMinuteReda e) { return new DocumentEdition("", null, null, e.Message); }
        catch (InvalidDataException e) { return new DocumentEdition("", null, null, e.Message); }
    }

    private static readonly SemaphoreSlim UneALaFois = new(1, 1);

    private const double PointsParCm = 28.3464567;

    /// <summary>La minute (Word 97 seul, PDF avec pièces) assemblée depuis <paramref name="paquet"/> ; leve <see cref="RefusMinuteReda"/> sans Word, sur un
    /// document que Word refuse, sur un tableau de tete deforme, ou apres <see cref="Delai"/>.</summary>
    public static async Task<byte[]> AssemblerAsync(PaquetMinuteReda paquet, CancellationToken ct = default)
    {
        if (Type.GetTypeFromProgID("Word.Application") is not { } word) throw new RefusMinuteReda(SansWord);
        var dossier = Path.Combine(Path.GetTempPath(), "RigV3", "Minutes", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossier);
        try
        {
            var f = new Fichiers(Path.Combine(dossier, "jugement.doc"), Path.Combine(dossier, "$edi_Entete_Minute.doc"),
                                 Path.Combine(dossier, "$edi_Fin_Minute.doc"), Path.Combine(dossier, paquet.Annexes is null ? "minute.doc" : "minute.pdf"),
                                 paquet.DataMatrixDebut is null ? null : Path.Combine(dossier, "datamatrix-debut.png"),
                                 paquet.DataMatrixFin is null ? null : Path.Combine(dossier, "datamatrix-fin.png"));
            await File.WriteAllBytesAsync(f.Jugement, paquet.Jugement, ct);
            await File.WriteAllBytesAsync(f.Entete, paquet.Entete, ct);
            await File.WriteAllBytesAsync(f.Fin, paquet.Fin, ct);
            if (f.DataMatrixDebut is { } pngDebut && paquet.DataMatrixDebut is { } imageDebut) await File.WriteAllBytesAsync(pngDebut, imageDebut, ct);
            if (f.DataMatrixFin is { } pngFin && paquet.DataMatrixFin is { } imageFin) await File.WriteAllBytesAsync(pngFin, imageFin, ct);
            if (!await UneALaFois.WaitAsync(Delai, ct)) throw new RefusMinuteReda("Word est occupé par une autre minute : réessayez dans un instant.");
            var fin = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            // Word est un serveur COM a appartement unique : il est pilote depuis un fil STA a lui.
            var fil = new Thread(() =>
            {
                try { Assembler(word, f, paquet); fin.SetResult(); }
                catch (Exception e) { fin.SetException(e); }
                finally { UneALaFois.Release(); }
            }) { IsBackground = true, Name = "RigV3 minute Word" };
            fil.SetApartmentState(ApartmentState.STA);
            fil.Start();
            try
            {
                await fin.Task.WaitAsync(Delai, ct);
                var minute = await File.ReadAllBytesAsync(f.Sortie, ct);
                return paquet.Annexes is { } annexes ? PdfMinuteReda.Assembler(minute, annexes) : minute;
            }
            catch (TimeoutException)
            {
                throw new RefusMinuteReda($"Word n'a pas assemblé la minute en {Delai.TotalSeconds:0} secondes.");
            }
            catch (Exception e) when (e is COMException or RuntimeBinderException or InvalidCastException or IOException or UnauthorizedAccessException)
            {
                throw new RefusMinuteReda($"Word n'a pas assemblé la minute ({e.Message.Trim()}).");
            }
        }
        finally
        {
            // Un Word abandonne apres le delai tient encore les fichiers : le dossier reste alors dans le dossier temporaire.
            try { Directory.Delete(dossier, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private sealed record Fichiers(string Jugement, string Entete, string Fin, string Sortie, string? DataMatrixDebut, string? DataMatrixFin);

    private static void Assembler(Type type, Fichiers f, PaquetMinuteReda p)
    {
        dynamic word = WordProtege.Creer(type);
        dynamic? doc = null, entete = null;
        try
        {
            doc = WordProtege.Ouvrir((object)word, f.Jugement);
            entete = WordProtege.Ouvrir((object)word, f.Entete);
            EntetePage(doc, p.TexteEntetePage);
            var tete = TableauDeTete(doc, entete, p);
            entete.Close(0);
            Marshal.FinalReleaseComObject(entete);
            entete = null;
            dynamic finDocument = doc.Content;
            finDocument.Collapse(0);                                    // wdCollapseEnd
            finDocument.InsertFile(f.Fin, "", false, false, false);
            if (f.DataMatrixDebut is not null) DataMatrixDebut(doc, tete, f.DataMatrixDebut);
            Sections(doc, p);
            if (f.DataMatrixFin is not null) DataMatrixFin(doc, f.DataMatrixFin);
            NombreDePages(doc);
            if (p.Annexes is null) doc.SaveAs2(f.Sortie, 0, AddToRecentFiles: false);
            else doc.ExportAsFixedFormat(f.Sortie, 17);                  // wdExportFormatPDF, dans ce même Word
        }
        finally
        {
            if (entete is not null) { try { entete.Close(0); } catch (COMException) { } Marshal.FinalReleaseComObject(entete); }
            if (doc is not null) { try { doc.Close(0); } catch (COMException) { } Marshal.FinalReleaseComObject(doc); }
            word.Quit(0);
            Marshal.FinalReleaseComObject(word);
        }
    }

    /// <summary>« EXPÉDITION sur N pages » : le gabarit de fin porte un champ NUMPAGES dont le resultat garde est celui du gabarit (1). RIG v2 le recalcule sur
    /// le document entier (macro UpdateDocumentFieldsEx, GenerationReda.cs:410 et :591) ; ici aussi, une fois tout en place.</summary>
    private static void NombreDePages(dynamic doc)
    {
        doc.Repaginate();
        foreach (dynamic champ in doc.Fields)
            if ((int)champ.Type == 26) champ.Update();                  // wdFieldNumPages
    }

    // ------------------------------------------------------------------------------------------------------------- 1. EN-TETE DE PAGE

    /// <summary>_CreerEnTeteDocument et _EcrireTexteEntete : la 1re section, sans en-tete de 1re page distinct, ses en-tetes et pieds effaces ;
    /// l'en-tete principal recoit le texte (un mot entre % : un champ Word) puis un paragraphe vide, aligne a droite.</summary>
    private static void EntetePage(dynamic doc, string texte)
    {
        dynamic section = doc.Sections[1];
        section.PageSetup.DifferentFirstPageHeaderFooter = 0;
        for (var i = 1; i <= 3; i++)
        {
            if ((bool)section.Headers[i].Exists) section.Headers[i].Range.Text = "";
            if ((bool)section.Footers[i].Exists) section.Footers[i].Range.Text = "";
        }
        var (ecrit, champs) = Morceaux(texte);
        dynamic h = section.Headers[1].Range;
        h.Text = ecrit + "\r";
        h = section.Headers[1].Range;
        h.ParagraphFormat.Alignment = 2;                                // wdAlignParagraphRight
        int debut = h.Start;
        for (var i = champs.Count - 1; i >= 0; i--)
        {
            dynamic ou = h.Duplicate;
            ou.SetRange(debut + champs[i].Position, debut + champs[i].Position);
            dynamic champ = ou.Fields.Add(ou, -1, champs[i].Code, false);   // wdFieldEmpty + son code : { PAGE }
            // Word entoure le code d'espaces (« [19] PAGE [21] ») ; RIG v2 l'ecrit tel quel (builder.InsertField(champ),
            // TemplateDocumentREDA.cs:498 : « [19]PAGE[21] »), mesure sur les cinq minutes de l'audience 29028 rouvertes dans Word.
            champ.Code.Text = champs[i].Code;
        }
    }

    /// <summary>Le texte d'en-tete decoupe comme _EcrireTexteEntete : le texte ecrit, et chaque champ (« %PAGE% ») a sa position dans ce texte.</summary>
    internal static (string Texte, List<(int Position, string Code)> Champs) Morceaux(string texte)
    {
        var ecrit = new System.Text.StringBuilder();
        var champs = new List<(int, string)>();
        var index = 0;
        while (index < texte.Length)
        {
            var debutChamp = texte.IndexOf('%', index);
            var finChamp = debutChamp == -1 ? -1 : texte.IndexOf('%', debutChamp + 1);
            if (finChamp == -1) { ecrit.Append(texte, index, texte.Length - index); break; }
            if (debutChamp > index) ecrit.Append(texte, index, debutChamp - index);
            var champ = texte.Substring(debutChamp + 1, finChamp - debutChamp - 1);
            if (champ.Length > 0) champs.Add((ecrit.Length, champ));
            index = finChamp + 1;
        }
        return (ecrit.ToString(), champs);
    }

    // ------------------------------------------------------------------------------------------------------------- 2. TABLEAU DE TETE

    private static dynamic TableauDeTete(dynamic doc, dynamic entete, PaquetMinuteReda p)
    {
        if ((int)entete.Tables.Count == 0) throw new RefusMinuteReda(SansTableauEntete);
        dynamic source = entete.Tables[1];
        if ((int)source.Rows.Count < 2) throw new RefusMinuteReda(SansTableauEntete);
        dynamic? tete = (int)doc.Tables.Count > 0 && (int)doc.Tables[1].Range.Start == 0 ? doc.Tables[1] : null;
        if (tete is null)
        {
            // Le tableau qui simule l'emplacement de l'en-tete (_InsererTableauPremierPage) : 2 x 2, la 1re ligne fusionnee, sans bordure.
            tete = doc.Tables.Add(doc.Range(0, 0), 2, 2);
            tete.Borders.Enable = 0;
            tete.Rows.LeftIndent = (float)(0.12 * PointsParCm);
            tete.Cell(1, 1).Merge(tete.Cell(1, 2));
        }
        else if ((int)tete.Rows.Count != 2 || CellulesLigne(tete, 2) != 2)
            throw new RefusMinuteReda(MessageTableauDeforme(p.NumRole));
        Remplacer(doc, tete.Cell(1, 1), source.Cell(1, 1));
        Remplacer(doc, tete.Cell(2, 1), source.Cell(2, 1));
        if (CellulesLigne(source, 2) >= 2) Remplacer(doc, tete.Cell(2, 2), source.Cell(2, 2));
        // FormaterTableauPremierePage : hauteurs des deux lignes, largeur de la 1re cellule de la 2e.
        var cm = p.TableauDeTeteCm;
        tete.Rows[1].HeightRule = 2;                                    // wdRowHeightExactly
        tete.Rows[1].Height = (float)(cm[0] * PointsParCm);
        tete.Rows[2].HeightRule = 2;
        tete.Rows[2].Height = (float)(cm[1] * PointsParCm);
        tete.Cell(2, 1).Width = (float)(cm[2] * PointsParCm);
        return tete;
    }

    private static int CellulesLigne(dynamic tableau, int ligne)
    {
        try { return (int)tableau.Rows[ligne].Cells.Count; }
        catch (COMException) { return -1; }                            // cellules fusionnees verticalement : la ligne ne se lit pas
    }

    /// <summary>Le contenu d'une cellule du jugement remplace par celui de la cellule du gabarit (texte, mise en forme, champs), sans la marque de
    /// fin de cellule.</summary>
    private static void Remplacer(dynamic doc, dynamic cible, dynamic source)
    {
        dynamic s = source.Range;
        dynamic contenu = s.Document.Range((int)s.Start, (int)s.End - 1);
        dynamic c = cible.Range;
        dynamic ou = doc.Range((int)c.Start, (int)c.End - 1);
        ou.FormattedText = contenu.FormattedText;
    }

    // ------------------------------------------------------------------------------------------------------------- 3 et 5. DATAMATRIX

    /// <summary>Le DataMatrix de debut : en tete de la 1re cellule, suivi de deux paragraphes, a droite, devant le texte (21 x 21 points).</summary>
    private static void DataMatrixDebut(dynamic doc, dynamic tete, string png)
    {
        dynamic cellule = tete.Cell(1, 1).Range;
        int debut = cellule.Start;
        doc.Range(debut, debut).InsertBefore("\r\r");
        Image(doc, png, doc.Range(debut, debut), 3);                   // wdWrapFront
    }

    /// <summary>Le DataMatrix de fin : au dernier paragraphe, a droite, le texte autour.</summary>
    private static void DataMatrixFin(dynamic doc, string png)
    {
        int fin = doc.Content.End;
        Image(doc, png, doc.Range(fin - 1, fin - 1), 0);               // wdWrapSquare
    }

    private static void Image(dynamic doc, string png, dynamic ancre, int habillage)
    {
        dynamic forme = doc.Shapes.AddPicture(png, false, true, 0, 0, 21, 21, ancre);
        forme.WrapFormat.Type = habillage;
        forme.RelativeHorizontalPosition = 2;                           // wdRelativeHorizontalPositionColumn
        forme.Left = -999996;                                           // wdShapeRight
        forme.RelativeVerticalPosition = 2;                             // wdRelativeVerticalPositionParagraph
        forme.Top = 0;
    }

    // ------------------------------------------------------------------------------------------------------------- 4. SECTIONS D'EDITION

    // fix-ok: causes mesurees le 19/12/2026 -- (1) Balises retirait les ouvrantes sans fermeture APRES avoir note le rang de la section englobante
    // dans la liste non filtree : chaque Parent visait la section suivante et la 1re section se designait elle-meme (cas 21 du banc, rouge sur
    // l'ancien code) ; ValeurParente pouvait alors boucler sans fin sur un champ sans valeur dans sa section (deduit du code, non joue). RIG v2,
    // lui, garde une telle section, qui englobe tout ce qui la suit (SectionREDA.cs:62-79).
    // (2) Vider avalait le second refus de Word : « Impossible de supprimer la plage. » (controle de contenu verrouille, essai du 19/12/2026),
    // et la minute sortait avec une section qui devait etre videe.

    /// <summary>Une section balisee dans le document : « &lt;SECTION CODE&gt; » ... « &lt;/SECTION CODE&gt; ». Ouverture, Fermeture : les rangs de
    /// ses balises dans doc.Fields ; Parent : l'indice de la section englobante dans la meme liste, -1 sinon. Fermee faux : une ouvrante sans
    /// fermeture, qui englobe tout ce qui la suit (Fermeture = le nombre de champs + 1, Fin = la fin du document).</summary>
    internal sealed record Balise(string Code, int Debut, int Fin, int Ouverture, int Fermeture, int Parent, bool Fermee);

    /// <summary>Un noeud de l'arbre des sections : les rangs de ses balises (Fermeture 0 : aucune) et l'indice de sa section englobante.</summary>
    internal readonly record struct Noeud(string Code, int Ouverture, int Fermeture, int Parent);

    /// <summary>L'arbre des sections comme RIG v2 le batit (SectionREDA.ChargerSectionDocument, SectionREDA.cs:62-79), depuis les balises dans
    /// l'ordre des champs : une ouvrante ouvre une section dans la section courante ; une fermante ferme la section courante, quel que soit son
    /// nom, et hors de toute section elle est ignoree (l.76 : la racine n'a pas de debut) ; une ouvrante sans fermeture reste une section, qui
    /// englobe tout ce qui la suit. Dans l'ordre des ouvrantes ; un Parent est un indice de CETTE liste, toujours plus petit que le sien.</summary>
    internal static List<Noeud> Arbre(IEnumerable<(int Rang, string Code, bool Ouvrante)> balises)
    {
        var noeuds = new List<Noeud>();
        var ouvertes = new Stack<int>();
        foreach (var (rang, code, ouvrante) in balises)
        {
            if (ouvrante)
            {
                noeuds.Add(new Noeud(code, rang, 0, ouvertes.Count > 0 ? ouvertes.Peek() : -1));
                ouvertes.Push(noeuds.Count - 1);
            }
            else if (ouvertes.TryPop(out var courante))
                noeuds[courante] = noeuds[courante] with { Fermeture = rang };
        }
        return noeuds;
    }

    /// <summary>Le refus d'une section ouverte sans fermeture qu'il faut repeter ou vider : RIG v2 echoue aussi sur elle (son champ de fin est
    /// nul : CheckIntegrityFields, DeleteContent).</summary>
    public static string SectionSansFin(string code, string geste) =>
        $"La section « {code} » du jugement s'ouvre sans se fermer (balise </SECTION {code}> absente) : elle ne peut pas être {geste}. Corrigez la décision.";

    private static string? CodeBalise(dynamic champ, out bool ouvrante)
    {
        ouvrante = false;
        string code = ((string)champ.Code.Text).Trim();
        if (code.StartsWith("</SECTION", StringComparison.OrdinalIgnoreCase) && code.EndsWith('>')) return code[9..^1].Trim().Replace("*", "", StringComparison.Ordinal);
        if (code.StartsWith("<SECTION", StringComparison.OrdinalIgnoreCase) && code.EndsWith('>')) { ouvrante = true; return code[8..^1].Trim().Replace("*", "", StringComparison.Ordinal); }
        return null;
    }

    /// <summary>La position qui suit un champ : sa marque de fin (19-20-21 : debut, separateur, fin). Une balise de section n'a pas de separateur,
    /// sa fin suit son code ; un champ a resultat finit apres son resultat.</summary>
    private static int ApresChamp(dynamic doc, dynamic champ)
    {
        int finCode = champ.Code.End;
        dynamic c = doc.Range(finCode, finCode + 1);
        c.TextRetrievalMode.IncludeFieldCodes = true;
        string t = c.Text ?? "";
        return t.Length > 0 && t[0] == '\u0015' ? finCode + 1 : (int)champ.Result.End + 1;
    }

    /// <summary>Les sections balisees du document (<see cref="Arbre"/>), dans l'ordre de leurs balises ouvrantes, avec leurs positions.</summary>
    internal static List<Balise> Balises(dynamic doc)
    {
        int n = doc.Fields.Count;
        var lues = new List<(int Rang, string Code, bool Ouvrante)>();
        var positions = new Dictionary<int, int>();                     // rang d'une ouvrante : la position qui la suit ; d'une fermante : celle qui la precede
        for (var i = 1; i <= n; i++)
        {
            dynamic champ = doc.Fields[i];
            if (CodeBalise(champ, out bool ouvrante) is not string code) continue;
            lues.Add((i, code, ouvrante));
            positions[i] = ouvrante ? ApresChamp(doc, champ) : (int)champ.Code.Start - 1;
        }
        int finDocument = doc.Content.End;
        return [.. Arbre(lues).Select(s => s.Fermeture > 0
            ? new Balise(s.Code, positions[s.Ouverture], positions[s.Fermeture], s.Ouverture, s.Fermeture, s.Parent, Fermee: true)
            : new Balise(s.Code, positions[s.Ouverture], finDocument, s.Ouverture, n + 1, s.Parent, Fermee: false))];
    }

    private static void Sections(dynamic doc, PaquetMinuteReda p)
    {
        var parCode = p.Sections.GroupBy(s => s.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        // a. Les sections repetees (ChargerRequeteEtDupliquerSections) : de la derniere a la premiere, pour garder les positions des precedentes.
        List<Balise> avant = Balises(doc);
        foreach (var b in avant.AsEnumerable().Reverse())
        {
            if (!parCode.TryGetValue(b.Code, out var s) || s.Occurrence <= 1 || s.Lignes.Count <= 1) continue;
            if (!b.Fermee) throw new RefusMinuteReda(SectionSansFin(b.Code, "répétée une fois par ligne"));
            if (b.Fin <= b.Debut) continue;
            var longueur = b.Fin - b.Debut;
            for (var k = 1; k < s.Lignes.Count; k++)
            {
                dynamic ou = doc.Range(b.Debut + k * longueur, b.Debut + k * longueur);
                ou.FormattedText = doc.Range(b.Debut, b.Debut + longueur).FormattedText;
            }
        }

        // b. Les champs (LoadFieldDocVariable, MergeField) : rang = place du champ dans le document ; il appartient a la section ouverte la plus
        // proche, lue dans l'ordre des champs comme RIG v2 (pas aux positions : renommer un champ allonge le texte et decale tout ce qui suit).
        List<Balise> balises = Balises(doc);
        var section = new Dictionary<int, int>();                       // rang du champ -> indice de sa section dans balises
        foreach (var (b, j) in balises.Select((b, j) => (b, j)))
            for (var k = b.Ouverture + 1; k < b.Fermeture; k++) section[k] = j;   // les sections internes, plus loin dans la liste, ecrasent
        var vus = new Dictionary<(int Section, string Nom), int>();
        int n = doc.Fields.Count;
        var aMettreAJour = new List<int>();
        for (var i = 1; i <= n; i++)
        {
            dynamic champ = doc.Fields[i];
            if ((int)champ.Type != 64) continue;                        // wdFieldDocVariable
            if (!section.TryGetValue(i, out var proche) || !parCode.TryGetValue(balises[proche].Code, out var sienne)) continue;
            string code = ((string)champ.Code.Text).Trim();
            var nom = code.Length > 11 && code.StartsWith("DOCVARIABLE", StringComparison.OrdinalIgnoreCase) ? code[11..].Trim().Trim('"') : "";
            var espace = nom.IndexOf(' ', StringComparison.Ordinal);
            if (espace > 0) nom = nom[..espace];
            if (nom.Length == 0) continue;
            var court = nom.IndexOf("(#)", StringComparison.Ordinal) is var x and > -1 ? nom[..x] : nom;
            var rang = vus.GetValueOrDefault((proche, court.ToUpperInvariant()));
            vus[(proche, court.ToUpperInvariant())] = rang + 1;
            string? valeur = Valeur(sienne.Lignes, rang, court, out var trouvee);
            if (!trouvee) valeur = ValeurParente(balises, proche, court, parCode);
            var nouveau = $"{nom}(#){i}";
            // Le code tel que RIG v2 le reecrit (field.VariableName, SectionREDA.cs:258 : « DOCVARIABLE nom(#)rang », sans espace autour).
            champ.Code.Text = $"DOCVARIABLE {nouveau}";
            // Une valeur blanche : ni variable ni mise a jour, le champ garde son resultat (MergeField de RIG v2).
            if (string.IsNullOrWhiteSpace(valeur)) continue;
            try { doc.Variables[nouveau].Delete(); } catch (COMException) { }
            doc.Variables.Add(nouveau, valeur);
            aMettreAJour.Add(i);
        }
        foreach (var i in aMettreAJour) doc.Fields[i].Update();

        // c. Les sections sans ligne (NettoyerSectionVide, persistance 0) : leur contenu retire, les balises restent.
        List<Balise> apresValeurs = Balises(doc);
        foreach (var b in apresValeurs.AsEnumerable().Reverse())
        {
            if (!parCode.TryGetValue(b.Code, out var s) || s.Lignes.Count > 0 || s.Persistance != 0) continue;
            if (!b.Fermee) throw new RefusMinuteReda(SectionSansFin(b.Code, "vidée"));
            if (b.Fin <= b.Debut) continue;
            Vider(doc, b);
        }
    }

    /// <summary>La valeur de <paramref name="nom"/> a la ligne <paramref name="rang"/> ; trouvee : la ligne existe et porte la colonne (meme vide).</summary>
    private static string? Valeur(IReadOnlyList<IReadOnlyDictionary<string, string>> lignes, int rang, string nom, out bool trouvee)
    {
        trouvee = false;
        if (rang >= lignes.Count) return null;
        foreach (var (cle, v) in lignes[rang])
            if (cle.Equals(nom, StringComparison.OrdinalIgnoreCase)) { trouvee = true; return v; }
        return null;
    }

    /// <summary>GetValeurVariableParent : la premiere ligne d'une section englobante qui porte la colonne ; une valeur blanche fait chercher plus haut.</summary>
    private static string? ValeurParente(List<Balise> balises, int indice, string nom, Dictionary<string, SectionMinuteReda> parCode)
    {
        for (var j = balises[indice].Parent; j >= 0; j = balises[j].Parent)
        {
            if (!parCode.TryGetValue(balises[j].Code, out var s)) continue;
            foreach (var ligne in s.Lignes)
                foreach (var (cle, v) in ligne)
                    if (cle.Equals(nom, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(v)) return v;
        }
        return null;
    }

    // fix-ok: cause mesuree le 20/12/2026 (lot 15 du plan-5c192605) -- Range.Delete() suit l'option « couper-coller intelligent » du Word du poste
    // (Options.SmartCutPaste, active par defaut) : sur le contenu « [13][13] » de la section ANNOTATION videe, il n'efface qu'un des deux retours
    // de paragraphe et rend 1, sans erreur (rejoue sur le jugement de la decision 449921 ; avec l'option coupee, les deux partent). Les cinq minutes
    // de l'audience 29028 sortaient avec ce retour de plus avant le saut de page ; RIG v2 (Aspose, NettoyerSectionVide) n'en laisse aucun.
    // Range.Text = "" efface la plage entiere quelle que soit l'option, que la V3 ne change pas : c'est un reglage de l'agent.

    /// <summary>Le contenu d'une section retire : ses champs d'abord (Word refuse d'effacer d'un bloc une plage qui commence par un champ), puis
    /// le texte qui reste, retours de paragraphe compris ; une marque de fin de cellule ne s'efface pas, Word la garde. Leve
    /// <see cref="RefusMinuteReda"/> si Word n'efface pas, ou laisse un caractere : une minute ne sort jamais avec une section qui devait etre videe.</summary>
    internal static void Vider(dynamic doc, Balise b)
    {
        dynamic contenu = doc.Range(b.Debut, b.Fin);
        for (var i = (int)contenu.Fields.Count; i >= 1; i--) contenu.Fields[i].Delete();
        Balise apres = Section(doc, b);
        if (apres.Fin <= apres.Debut) return;
        try { doc.Range(apres.Debut, apres.Fin).Text = ""; }
        catch (COMException)
        {
            // La plage finit par une marque de fin de cellule : sans elle.
            try { doc.Range(apres.Debut, apres.Fin - 1).Text = ""; }
            catch (COMException e) { throw new RefusMinuteReda($"Word n'a pas vidé la section « {b.Code} » du jugement ({e.Message.Trim()})."); }
        }
        // Ce qui reste entre les balises, marques de fin de cellule (« \r\a ») exceptees : rien.
        Balise videe = Section(doc, b);
        if (videe.Fin <= videe.Debut) return;
        dynamic r = doc.Range(videe.Debut, videe.Fin);
        r.TextRetrievalMode.IncludeFieldCodes = true;
        var reste = ((string)(r.Text ?? "")).Replace("\r\a", "", StringComparison.Ordinal).Length;
        if (reste > 0)
            throw new RefusMinuteReda($"Word n'a pas vidé la section « {b.Code} » du jugement ({reste} caractère(s) restent entre ses balises).");
    }

    /// <summary>La section <paramref name="b"/> relue dans le document (ses positions ont bouge) ; leve <see cref="RefusMinuteReda"/> si ses
    /// balises ont disparu.</summary>
    private static Balise Section(dynamic doc, Balise b)
    {
        List<Balise> maintenant = Balises(doc);
        return maintenant.FirstOrDefault(x => x.Ouverture == b.Ouverture)
               ?? throw new RefusMinuteReda($"Word n'a pas vidé la section « {b.Code} » du jugement : ses balises ont disparu.");
    }
}
