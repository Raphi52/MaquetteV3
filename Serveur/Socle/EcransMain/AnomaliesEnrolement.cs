using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// LES ANOMALIES D'UN ENROLEMENT RPJC (« Consultation judiciaire », champ Anomalies) : RIG v2 les calcule en lisant le XML de la demande
/// d'enrolement (RPJCE_FLUX) pour en creer l'instance, et les affiche telles quelles. Plan « RIG v3 complet », lot 17, 28/11/2026 :
/// l'ecran disait « Non lu par RIG v3 : la V2 les calcule en lisant le XML ». Lecture seule : rien n'est cree ni ecrit.
///
/// SOURCE (ancien RIG, version commitee de D:\RigApplication) : PROC_CJUD.cs:443-479 (XmlDocument.Load, puis
/// Instance.CreateInstanceFromXmlRPJCEnr, la premiere fin de ligne retiree) ; RigMetier\JUDICIAIRE\Instance.cs:3568-3756, qui appelle,
/// dans cet ordre et avec le meme texte « anomalies » passe par reference :
///   - TableRef.RecupInfoGreffe (JUDICIAIRE\TableRef.cs:13-65) pour le code affaire (codeTypeAssignation), la delivrance du premier
///     defendeur (codeModeSignification), et dans les parties, adresses et notes : civilite, forme juridique, type de voie, indice de
///     repetition, pays. La valeur cherchee dans R_<table>_INFOGREFFE (« ;code; ») ; absente : « La valeur n'est pas paramétrée sous
///     RIG ... ( - <libelle EXPERIAN_CORRESP_EDI>) » (ExperianCorrespEdi.cs:44-60 : sans libelle, il est vide) ; plusieurs : « On a
///     plusieurs valeurs RIG possibles ... : <la premiere valeur RIG> » ; une erreur : « Erreur de récupération ... » ;
///   - NATURE_AFFAIRE.GetNatureAffaireByISO et InformationDoublon (TableRef\NATURE_AFFAIRE.cs:111-116, :148-161) ;
///   - Partie.CreatePartieFromXmlRPJCEnr (JUDICIAIRE\Partie.cs:493-560) : Personne (:853-885), Avocat (:887-985 : les mandataires actifs
///     et abreges du numero CNBF, Mandataire.cs:375-399, le plus recent d'abord), l'adresse (GetouCreateAdresseFromXMLRPJC, :640-695 et
///     FormatAdresseNonRecupereree, :987-997) ;
///   - NoteProcedure.CreateNoteProcedureFromXmlRPJCEnr (JUDICIAIRE\NoteProcedure.cs:184-469) : les adresses des paiements -- avec ses
///     deux « out anomalies » (:319, :412) qui REMPLACENT le texte deja calcule, reproduits tels quels ;
///   - AppelAffaire.CreateAppelAffaireFromXmlRPJC et AudienceCabinet.GetAudienceFromXmlRPJC (AppelAffaire.cs:708-730,
///     AudienceCabinet.cs:965-1030) : l'audience du XML, par son numero ou sa date et son heure.
/// Les memes erreurs que la V2 : un noeud que la V2 lit sans le tester (dateHeureDemande, referenceDemande, assignation...) manque, ou
/// le document n'a pas de racine « demandeEnrolement », tout se resume a « ERREUR CHARGEMENT »
/// (Instance.cs:3750-3752) ; une partie, une personne, un avocat, une note ou une audience illisibles se taisent, comme leurs try/catch.
/// « ERREUR CHARGEMENT » n'est pourtant JAMAIS affiche par la V2 : CreateInstanceFromXmlRPJCEnr rend alors une instance nulle, que
/// PROC_CJUD.cs:462 lit aussitot (_precInstance.ListePartiesFromXmlRPJCEnrDef), hors de tout try : la saisie ne s'ouvre pas. La V3
/// le dit (SaisieNonOuverte), comme pour un XML illisible (PROC_CJUD.cs:450).
/// Un texte vide vaut « absent », comme le DBString de la V2 (RigTools\SQL\DBObject.cs:158-171).
///
/// CE QUE LA V3 NE PEUT PAS REFAIRE, NOMME :
///   - « Adresse non récupérée » : la V2 l'ecrit quand l'adresse n'a pas pu etre creee (AdresseBase.CreateAndInsertAdresseBase,
///     ADRESSE\AdresseBase.cs:202-323). La V3 en rejoue les regles de forme (pays FRA par defaut, ville nettoyee par TraiterVille,
///     :1147-1212, code postal reduit a ses chiffres, et les quatre refus de :257-260) ; elle ne rejoue PAS la verification du code
///     postal et de la ville dans FIC_HEXCOM (:290-298), table de la base MEDIA_POSTE, hors de la base du greffe et de la V3 : une
///     adresse bien formee mais inconnue de La Poste n'y est pas signalee ;
///   - deux avocats sans un postulant et un plaidant : la V2 ajoute l'adresse COMPLETE de l'avocat qu'elle vient de creer en base
///     (Partie.cs:940-946) ; la V3, qui ne cree rien, y ecrit l'adresse du XML.
/// Les lignes sans ORDER BY de la V2 (RecupInfoGreffe, NATURE_AFFAIRE) sont prises dans l'ordre de leur valeur. Le separateur « ; »
/// passe en parametre : la porte des lectures V2 refuse tout point-virgule dans une requete (Greffes\LectureV2.cs, ExigerLecture).
/// </summary>
// fix-ok: mesure le 28/11/2026 (EcransMainBaseCheck, 1640005 : « ERREUR CHARGEMENT » au lieu des anomalies) -- ExigerLecture levait sur
// les « ';' » de la requete de RecupInfoGreffe, que le calcul prenait pour une erreur de lecture du XML.
// fix-ok: mesure le 28/11/2026 (serveur de dev 5417, GET .../consultation-jud/{1,50,100,150,201}/xml : « ERREUR CHARGEMENT » sur des XML
// sans racine demandeEnrolement) -- RIG v2 ne montre jamais ce texte : PROC_CJUD.cs:462 lit l'instance nulle rendue avec lui (git show HEAD, D:\RigApplication).
// fix-ok: mesure le 29/11/2026 (SocleSupervisionCheck, SOC-017 CA03 : 7 « catch (Exception) when (e is not OperationCanceledException) »
// sans trace, lignes 88, 286, 312, 365, 427, 544, 606) -- chaque catch ne prend plus que ce que le XML lu comme la V2 leve (noeud absent,
// date illisible, lecture SQL que la V2 attrape aussi) ; un defaut de la V3 remonte a la route et va au journal technique.
public static class AnomaliesEnrolement
{
    /// <summary>Ce que RIG v2 ecrit quand le XML ne se lit pas en instance (Instance.cs:3752).</summary>
    public const string ErreurChargement = "ERREUR CHARGEMENT";

    /// <summary>Ce que l'ecran montre a sa place : le texte de la V2, et pourquoi la V2 ne l'affiche pas (en tete du fichier).</summary>
    public const string SaisieNonOuverte = ErreurChargement + " : RIG v2 n'ouvre pas la saisie de cet enrôlement, son XML ne se lit pas en "
                                           + "demande d'enrôlement (instance nulle, PROC_CJUD.cs:461-462).";

    /// <summary>Environment.NewLine de RIG v2 (un poste Windows).</summary>
    private const string NL = "\r\n";

    /// <summary>La culture des postes de RIG v2 : ses dates (ToShortDateString, DateTime.Parse).</summary>
    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Les anomalies du flux <paramref name="flux"/> (RPJCE_FLUX) : une par ligne, vide s'il n'y en a pas.</summary>
    public static async Task<string> CalculerAsync(SqlConnection baseGreffe, byte[] flux, CancellationToken ct)
    {
        var doc = new XmlDocument { XmlResolver = null };
        try
        {
            using var lecture = new MemoryStream(flux);
            doc.Load(lecture);
        }
        catch (XmlException e)
        {
            // La V2 charge le XML avant de le lire (PROC_CJUD.cs:450), hors de tout try : la saisie ne s'ouvre pas.
            return $"Le XML de l'enrôlement est illisible ({e.Message}) : RIG v2 n'ouvre pas sa saisie (PROC_CJUD.cs:450).";
        }
        if (Echanges.EnrolementsSiteWeb.EstDuSite(doc)) return await Echanges.EnrolementsSiteWeb.AnomaliesAsync(baseGreffe, doc, ct);
        var calcul = new Calcul(baseGreffe, ct);
        string? anomalies;
        try
        {
            await calcul.InstanceAsync(doc);
            anomalies = calcul.A;
        }
        catch (Exception e) when (e is NullReferenceException or SqlException)
        {
            // Un noeud que la V2 lit sans le tester manque (le « ! » du calcul, en tete du fichier), ou la lecture des natures d'affaire,
            // faite dans le meme try par la V2, echoue : Instance.cs:3750-3755 attrape tout, ecrit ErreurChargement et rend null ;
            // PROC_CJUD.cs:462 s'arrete sur ce null. Toute autre erreur est un defaut de la V3 : elle remonte a la route, qui la met au
            // journal technique (SOC-017 CA03).
            return SaisieNonOuverte;
        }
        // PROC_CJUD.cs:478 : la premiere fin de ligne est retiree.
        if (anomalies is not null && anomalies.StartsWith(NL, StringComparison.Ordinal)) anomalies = anomalies[NL.Length..];
        return anomalies ?? "";
    }

    /// <summary>Une partie en cours de lecture : sa designation (PRT_DESIGNATION), lue par les notes et le message des avocats.</summary>
    private sealed class Partie
    {
        public string Designation = "";
    }

    /// <summary>AdresseBase.TraiterVille (AdresseBase.cs:1147-1212) : la ville sans « CEDEX », numeros ni arrondissement « Xeme » ;
    /// pour Paris, Lyon ou Marseille suivis d'un arrondissement, son code postal. Le CEDEX : son numéro, « . » s'il n'en a pas.</summary>
    internal static (string Ville, string? CodePostal, string Cedex) TraiterVille(string ville, string? codePostal)
    {
        if (ville.StartsWith("ST ", StringComparison.Ordinal)) ville = "SAINT " + ville[3..];
        if (ville.StartsWith("STE ", StringComparison.Ordinal)) ville = "SAINTE " + ville[4..];
        if (ville.StartsWith("ST-", StringComparison.Ordinal)) ville = "SAINT-" + ville[3..];
        if (ville.StartsWith("STE-", StringComparison.Ordinal)) ville = "SAINTE-" + ville[4..];
        var (cedex, numeroCedex) = (false, "");
        var numero = 0;
        var texte = "";
        foreach (var brut in ville.Split(' '))
        {
            var mot = brut;
            if (mot.ToUpperInvariant() is "CEDEX" or "CDX" or "CX") { cedex = true; mot = ""; }
            if (int.TryParse(mot, out numero))
            {
                if (texte.Length > 0) numeroCedex = mot;
                mot = "";
            }
            else if (mot.Length is > 2 and <= 5 && mot.ToUpperInvariant().Contains("EME", StringComparison.Ordinal)
                     && (int.TryParse(mot[..1], out numero) || int.TryParse(mot[..2], out numero)))
                mot = "";
            texte += " " + mot.Trim();
        }
        if (cedex && numero == 0) numeroCedex = ".";
        ville = texte.Trim();
        if (!cedex && numero > 0 && ville.ToUpperInvariant() is "LYON" or "PARIS" or "MARSEILLE")
        {
            var (debut, max) = ville.ToUpperInvariant() switch { "LYON" => ("69", 9), "PARIS" => ("75", 20), _ => ("13", 16) };
            if (numero <= max) (codePostal, numeroCedex) = (debut + (numero < 10 ? "00" : "0") + numero.ToString(CultureInfo.InvariantCulture), "");
        }
        return (ville, codePostal, numeroCedex);
    }

    private sealed class Calcul(SqlConnection cn, CancellationToken ct)
    {
        /// <summary>Le texte « anomalies » que la V2 passe par reference d'une methode a l'autre.</summary>
        public string? A;

        /// <summary>Instance.CreateInstanceFromXmlRPJCEnr (Instance.cs:3568-3756) : ses anomalies, dans son ordre.</summary>
        public async Task InstanceAsync(XmlDocument doc)
        {
            var racine = doc.SelectSingleNode("demandeEnrolement");
            var representants = racine!.SelectNodes("RepresentantLegal")!;
            // L'en-tete (:3592-3606), lu sans test : un noeud manquant arrete tout (ERREUR CHARGEMENT).
            _ = racine.SelectSingleNode("dateHeureDemande")!.InnerXml;
            _ = racine.SelectSingleNode("referenceDemande")!.InnerXml;
            if (racine.SelectSingleNode("cnbfCabinetAvocatDemande") != null) _ = racine.SelectSingleNode("cnbfAvocatDemande")!.InnerXml;

            var assignation = racine.SelectSingleNode("assignation")!;
            if (assignation.SelectSingleNode("codeTypeAssignation") is { } typeAssignation)
            {
                var (_, chaine) = await InfoGreffeAsync("CODE_AFFAIRE", typeAssignation.InnerXml);
                if (chaine != null) A += NL + chaine;
            }
            if (assignation.SelectSingleNode("codeNatureContentieux") is { } contentieux)
            {
                var iso = contentieux.InnerXml;
                var natures = await NaturesAsync(iso);
                if (natures.Count == 0) A += NL + "Pas de valeur trouvée pour la nature d'affaire infogreffe : " + iso;
                else if (Doublon(natures) is { Length: > 0 } doublon) A += NL + doublon;
            }

            foreach (XmlNode demandeur in racine.SelectNodes("demandeur")!)
            {
                var partie = await PartieAsync(demandeur);
                if (demandeur.SelectSingleNode("demandeurPersonneMorale")?.SelectSingleNode("representantLegal") != null)
                    await NoteAsync(demandeur.SelectSingleNode("demandeurPersonneMorale")!.SelectSingleNode("representantLegal"), "Demandeur : " + partie!.Designation);
                // :3643-3646 : la V2 y lit le representant de la personne MORALE (absente) : l'erreur arrete tout.
                if (demandeur.SelectSingleNode("demandeurPersonnePhysique")?.SelectSingleNode("representantLegal") != null)
                    await NoteAsync(demandeur.SelectSingleNode("demandeurPersonneMorale")!.SelectSingleNode("representantLegal"), "Demandeur : " + partie!.Designation);
            }
            foreach (XmlNode defendeur in racine.SelectNodes("defendeur")!)
            {
                var partie = await PartieAsync(defendeur);
                if (defendeur.SelectSingleNode("defendeurPersonneMorale")?.SelectSingleNode("representantLegal") != null)
                    await NoteAsync(defendeur.SelectSingleNode("defendeurPersonneMorale")!.SelectSingleNode("representantLegal"), "Défendeur : " + partie!.Designation);
                if (defendeur.SelectSingleNode("defendeurPersonnePhysique")?.SelectSingleNode("representantLegal") != null)
                    await NoteAsync(defendeur.SelectSingleNode("defendeurPersonneMorale")!.SelectSingleNode("representantLegal"), "Défendeur : " + partie!.Designation);
            }
            if (racine.SelectSingleNode("defendeur")?.SelectSingleNode("codeModeSignification") is { } signification)
            {
                var (_, chaine) = await InfoGreffeAsync("DELIVRANCE", signification.InnerXml);
                if (chaine != null) A += NL + chaine;
            }

            await AppelAffaireAsync(racine.SelectSingleNode("audience"));
            // Les pieces jointes ne donnent pas d'anomalie (:3684-3702). Les tarifs (:3704-3730) : un montant TVA sans montant TTC
            // arrete tout (:3724-3726).
            foreach (XmlNode tarif in racine.SelectNodes("tarif")!)
                if (tarif.SelectSingleNode("montantTVA") != null) _ = tarif.SelectSingleNode("montantTTC")!.InnerXml;
            await NoteAsync(racine.SelectSingleNode("paiement"), null);
            // :3743-3745 : « RepresentantLegal » (majuscule) n'est ni « representantLegal » ni « paiement » pour la note : rien.
            foreach (XmlNode representant in representants) await NoteAsync(representant, null);
        }

        // ------------------------------------------------------------------ TableRef.RecupInfoGreffe et l'EXPERIAN

        /// <summary>L'indice de repetition d'une adresse (« 12 B »). La liste V2 tient ses 26 lettres, chacune egale a son code Infogreffe (lu dans RIG_DEV le
        /// 22/12/2026) : la regle est ici, la liste n'est pas reprise (modele-cible.md § 6).</summary>
        private const string ComplementVoie = "TYPE_COMPLEMENT_VOIE";

        /// <summary>TableRef.RecupInfoGreffe (TableRef.cs:13-65) : la valeur RIG du code Infogreffe <paramref name="code"/> dans
        /// <paramref name="table"/>, et son anomalie (null s'il n'y en a pas).</summary>
        public async Task<(string? Valeur, string? Anomalie)> InfoGreffeAsync(string table, string? code)
        {
            string? anomalie = null;
            if (table == ComplementVoie && code is [>= 'A' and <= 'Z' or >= 'a' and <= 'z']) return (code.ToUpperInvariant(), null);
            var colonnes = table.Replace("_", "", StringComparison.Ordinal);
            var prefixe = "R_" + colonnes[..Math.Min(colonnes.Length, 10)] + "_";
            // Une liste du modele cible (CIVILITE, PAYS, TYPE_VOIE, FORME_JURIDIQUE_UTI) se lit dans sa table neuve ; les autres (DELIVRANCE)
            // restent dans v2.* jusqu'a leur domaine.
            var (source, valeurCol, infogreffeCol) = ListeDeCodes.Neuves.TryGetValue(table, out var neuve) ? (neuve, "Code", table == "CODE_AFFAIRE" ? "CodesInfogreffe" : "CodeInfogreffe")
                : ($"v2.{table}", prefixe + "VALEUR", prefixe + "INFOGREFFE");
            try
            {
                var valeurs = new List<string>();
                await using (var r = await LectureV2.LireAsync(cn, $"""
                    SELECT TOP (2) {valeurCol} AS Valeur FROM {source}
                    WHERE @pv + {infogreffeCol} + @pv LIKE @motif ORDER BY {valeurCol}
                    """, ct, new SqlParameter("@motif", "%;" + code + ";%"), new SqlParameter("@pv", ";")))
                    while (await r.ReadAsync(ct)) valeurs.Add(r["Valeur"] is string v ? v : "");
                var valeur = code;
                if (valeurs.Count > 0) valeur = valeurs[0];
                else
                {
                    var libelle = code is null ? null : await ExperianAsync(table, code);
                    if (libelle != "") anomalie += "La valeur n'est pas paramétrée sous RIG pour la table " + table + " et pour ce code " + code + " ( - " + libelle + ")";
                }
                // La V2 nomme alors la valeur RIG deja retenue, pas le code Infogreffe (:26, :53).
                if (valeurs.Count > 1) anomalie += "On a plusieurs valeurs RIG possibles pour la table " + table + " Infogreffe : " + valeur;
                return (valeur, anomalie);
            }
            catch (SqlException)
            {
                anomalie += "Erreur de récupération pour la table " + table + " Infogreffe : " + code;
                return (null, anomalie);
            }
        }

        /// <summary>ExperianCorrespEdi.RecupLibelleExperian (ExperianCorrespEdi.cs:44-60) : null sans ligne ou en erreur.</summary>
        private async Task<string?> ExperianAsync(string type, string code)
        {
            try
            {
                await using var r = await LectureV2.LireAsync(cn,
                    "SELECT TOP (1) EXPCE_LIBELLE FROM v2.EXPERIAN_CORRESP_EDI WHERE EXPCE_TYPE = @t AND EXPCE_CODE = @c", ct,
                    new SqlParameter("@t", type), new SqlParameter("@c", code));
                return await r.ReadAsync(ct) ? r["EXPCE_LIBELLE"] as string ?? "" : null;
            }
            catch (SqlException)
            {
                return null;
            }
        }

        // ------------------------------------------------------------------ NATURE_AFFAIRE

        private sealed record Nature(bool Saisie, string Synonyme, string Libelle);

        /// <summary>GetNatureAffaireByISO (NATURE_AFFAIRE.cs:111-116) : les natures dont l'ISO porte <paramref name="iso"/>, les
        /// utilisables en saisie d'abord ; aucune pour un ISO vide.</summary>
        private async Task<List<Nature>> NaturesAsync(string iso)
        {
            var natures = new List<Nature>();
            if (iso.Length == 0) return natures;
            await using var r = await LectureV2.LireAsync(cn, """
                SELECT EstActif AS R_NATUREAFFA_UTILISABLE_SAISIE, Synonyme AS R_NATUREAFFA_SYNONYME, Libelle AS R_NATUREAFFA_LIBELLE_ECRAN FROM pcol.NatureAffaire
                WHERE CHARINDEX(@pv + @iso + @pv, @pv + ISNULL(CodeIso, '') + @pv) > 0
                ORDER BY EstActif DESC, Code
                """, ct, new SqlParameter("@iso", iso), new SqlParameter("@pv", ";"));
            while (await r.ReadAsync(ct))
                natures.Add(new Nature(r["R_NATUREAFFA_UTILISABLE_SAISIE"] is true, r["R_NATUREAFFA_SYNONYME"] as string ?? "", r["R_NATUREAFFA_LIBELLE_ECRAN"] as string ?? ""));
            return natures;
        }

        /// <summary>InformationDoublon (NATURE_AFFAIRE.cs:148-161), au mot pres.</summary>
        private static string Doublon(List<Nature> natures)
        {
            string Liste(IEnumerable<Nature> n) => string.Join(", ", n.Select(x => x.Synonyme + "-" + x.Libelle));
            var saisie = natures.Where(n => n.Saisie).ToList();
            if (saisie.Count == 1) return "";
            if (saisie.Count > 1) return "Il y a plusieurs natures d'affaires possibles : " + Liste(saisie);
            var autres = natures.Where(n => !n.Saisie).ToList();
            return autres.Count > 1 ? "Il y a plusieurs natures d'affaires possibles non utilisables en saisies : " + Liste(autres) : "";
        }

        // ------------------------------------------------------------------ LES PARTIES

        /// <summary>Partie.CreatePartieFromXmlRPJCEnr (Partie.cs:493-560) : null si elle s'arrete en erreur (son catch).</summary>
        private async Task<Partie?> PartieAsync(XmlNode noeud)
        {
            try
            {
                var partie = new Partie();
                if (noeud.SelectSingleNode("demandeurPersonnePhysique") is { } pp)
                {
                    await PersonneAsync(pp, partie);
                    await AvocatsAsync(noeud.SelectNodes("avocatDemandeur")!, partie);
                    if (noeud.SelectSingleNode("adresseDemandeur") is { } adresse && await AdresseAsync(adresse) is (<= 0, var motif))
                        A += NL + "Demandeur : " + pp.SelectSingleNode("nom")!.InnerXml + " Adresse non récupérée. " + motif;
                }
                if (noeud.SelectSingleNode("demandeurPersonneMorale") is { } pm)
                {
                    await PersonneAsync(pm, partie);
                    await AvocatsAsync(noeud.SelectNodes("avocatDemandeur")!, partie);
                    if (noeud.SelectSingleNode("adresseDemandeur") is { } adresse && await AdresseAsync(adresse) is (<= 0, var motif))
                        A += NL + "Demandeur : " + pm.SelectSingleNode("denomination")!.InnerXml + " Adresse non récupérée. " + motif;
                }
                foreach (var (personne, nom) in new[] { ("defendeurPersonnePhysique", "nom"), ("defendeurPersonneMorale", "denomination") })
                {
                    if (noeud.SelectSingleNode(personne) is not { } p) continue;
                    await PersonneAsync(p, partie);
                    if (noeud.SelectSingleNode("adresseDefendeur") is { } adresse && await AdresseAsync(adresse) is (<= 0, var motif))
                        A += NL + "Defendeur : " + p.SelectSingleNode(nom)!.InnerXml + " Adresse non récupérée. " + motif;
                    if (noeud.SelectSingleNode("dateAssignation") is { } date) _ = DateTime.Parse(date.InnerXml, Francais);
                    if (noeud.SelectSingleNode("codeModeSignification") is { } signification)
                    {
                        // GetModeSignificationFromXMLRPJC (:627-638).
                        var (_, chaine) = await InfoGreffeAsync("DELIVRANCE", signification.InnerXml);
                        if (!string.IsNullOrEmpty(chaine)) A += NL + chaine;
                    }
                }
                return partie;
            }
            catch (Exception e) when (e is NullReferenceException or FormatException)
            {
                // Le nom (ou la denomination) lu sans test, la date d'assignation illisible (DateTime.Parse) : Partie.cs:557-560 rend
                // null. Les erreurs SQL de RecupInfoGreffe et des mandataires sont rendues par leurs propres catch, comme dans la V2.
                return null;
            }
        }

        /// <summary>Partie.Personne (Partie.cs:853-885) : la civilite et la forme juridique ; son catch se tait.</summary>
        private async Task PersonneAsync(XmlNode noeud, Partie partie)
        {
            try
            {
                if (noeud.SelectSingleNode("nom") != null)
                    partie.Designation = noeud.SelectSingleNode("nom")!.InnerXml + ' ' + noeud.SelectSingleNode("prenom")!.InnerXml;
                if (noeud.SelectSingleNode("civilite") is { } civilite)
                {
                    var (_, chaine) = await InfoGreffeAsync("CIVILITE", civilite.InnerXml);
                    if (chaine != null) A += NL + chaine;
                }
                if (noeud.SelectSingleNode("dateDeNaissance") is { } naissance) _ = DateTime.Parse(naissance.InnerXml, Francais);
                if (noeud.SelectSingleNode("denomination") is { } denomination) partie.Designation = denomination.InnerXml;
                if (noeud.SelectSingleNode("formeJuridique") is { } forme)
                {
                    var (_, chaine) = await InfoGreffeAsync("FORME_JURIDIQUE_UTI", forme.InnerXml);
                    if (chaine != null) A += NL + chaine;
                }
            }
            catch (Exception e) when (e is NullReferenceException or FormatException)
            {
                // Le prenom lu sans test, la date de naissance illisible : Partie.Personne (Partie.cs:882-884) rend faux, sans rien dire.
            }
        }

        /// <summary>Partie.Avocat (Partie.cs:887-985) : les avocats d'un demandeur et leurs mandataires RIG ; son catch se tait.</summary>
        private async Task AvocatsAsync(XmlNodeList avocats, Partie partie)
        {
            try
            {
                bool postulant = false, plaidant = false;
                var enCours = 0;
                XmlNode? noeud = null;
                foreach (XmlNode avocat in avocats)
                {
                    enCours++;
                    if (avocat.SelectSingleNode("avocatPersonnePhysique") != null) noeud = avocat.SelectSingleNode("avocatPersonnePhysique");
                    if (avocat.SelectSingleNode("avocatPersonneMorale") != null) noeud = avocat.SelectSingleNode("avocatPersonneMorale");
                    if (noeud?.SelectSingleNode("numeroCnbf") is not { } cnbf) continue;
                    var (nombre, nomRig) = await MandatairesAsync(cnbf.InnerXml);
                    if (nombre == 0)
                    {
                        A += NL + "L'avocat de numero CNBF n°" + cnbf.InnerXml + " n'a pas pu être récupéré. ";
                        if (noeud.SelectSingleNode("nom") is { } nomAbsent) A += " - Nom : " + nomAbsent.InnerXml;
                        continue;
                    }
                    if (nombre > 1)
                        A += NL + "Attention, il y a plusieurs mandataires renvoyés pour le même numéro CNBF : " + cnbf.InnerXml
                             + ". Le mandataire pré saisi est le dernier mandataire saisi sous RIG.";
                    if (noeud.SelectSingleNode("nom") is { } nom && !nomRig.Contains(nom.InnerXml, StringComparison.Ordinal))
                    {
                        A += NL + "L'avocat de numero CNBF n°" + cnbf.InnerXml + " n'a pas les mêmes données que dans RIG : ";
                        A += "-  Nom dans fichier INFOGREFFE: " + nom.InnerXml + " - Nom dans RIG : " + nomRig;
                    }
                    if (avocat.SelectSingleNode("qualiteAvocat") is { } qualite)
                    {
                        if (qualite.InnerXml == "1") plaidant = true;
                        if (qualite.InnerXml == "2") postulant = true;
                        if (avocats.Count == 2 && enCours == 2 && (!plaidant || !postulant))
                        {
                            // L'identifiant et la qualite de la partie ne sont pas encore poses : vides (DBObject.cs:158-159).
                            A += NL + "Il y a 2 avocats idPartie" + " et il n'y a pas un postulant et un plaidant. ";
                            var second = avocats[1]!.SelectSingleNode("avocatPersonnePhysique")!;
                            A += NL + "Partie concernée : " + " - " + partie.Designation + " / Avocat : " + second.SelectSingleNode("nom")!.InnerText + " "
                                 + second.SelectSingleNode("prenom")!.InnerText + " CNBF:" + second.SelectSingleNode("numeroCnbf")!.InnerText;
                            if (avocat.SelectSingleNode("adresseAvocat") is { } adresseAvocat && await AdresseAsync(adresseAvocat, anomalies: false) is (> 0, _))
                                A += " - Adresse : " + Adresse(adresseAvocat);
                        }
                    }
                    if (avocat.SelectSingleNode("adresseAvocat") is { } adresse) await AdresseAsync(adresse);
                }
            }
            catch (NullReferenceException)
            {
                // Le second avocat lu sans test (personne physique, nom, prenom, CNBF) : Partie.Avocat (Partie.cs:982-984) rend faux,
                // sans rien dire.
            }
        }

        /// <summary>Mandataire.GetListMandataireAbregeActifByCNBF (Mandataire.cs:375-399) : combien de mandataires actifs et abreges
        /// portent ce CNBF, et le nom du plus recent ; 0 sans mandataire ou en erreur.</summary>
        private async Task<(int Nombre, string Nom)> MandatairesAsync(string cnbf)
        {
            try
            {
                var noms = new List<string>();
                await using var r = await LectureV2.LireAsync(cn, """
                    SELECT MNDTR_NOM FROM v2.MANDATAIRE WHERE MNDTR_ABREGE IS NOT NULL AND MNDTR_ACTIF = 1 AND MNDTR_NUMERO_CNBF = @cnbf
                    ORDER BY MNDTR_ID_MNDTR DESC
                    """, ct, new SqlParameter("@cnbf", cnbf));
                while (await r.ReadAsync(ct)) noms.Add(r["MNDTR_NOM"] as string ?? "");
                return noms.Count == 0 ? (0, "") : (noms.Count, noms[0]);
            }
            catch (SqlException)
            {
                return (0, "");
            }
        }

        // ------------------------------------------------------------------ LES ADRESSES

        /// <summary>GetouCreateAdresseFromXMLRPJC (Partie.cs:640-695) sans rien creer : 1 si l'adresse passe les regles de forme de
        /// CreateAdresseBase, -1 sinon, avec FormatAdresseNonRecupereree ; ses anomalies (indice, type de voie, pays) vont au texte
        /// quand <paramref name="anomalies"/> (le second avocat de la V2 les ecrit ailleurs, :940-942).
        /// Sans le try de la V2 (Partie.cs:641, :775-778 : -1 sur toute erreur) : il couvre la connexion et la CREATION de l'adresse
        /// en base, que la V3 ne fait pas ; ici chaque noeud est lu avec son test (Lu) et RecupInfoGreffe rend sa propre anomalie sur
        /// une erreur SQL (InfoGreffeAsync). Rien de ce que la V2 attrapait ne leve : une erreur est un defaut de la V3, la route la
        /// met au journal technique (SOC-017 CA03).</summary>
        private async Task<(int Id, string? Motif)> AdresseAsync(XmlNode noeud, bool anomalies = true)
        {
            string? Lu(string nom) => noeud.SelectSingleNode(nom) is { } n ? n.InnerXml : null;
            var numero = Lu("numeroDeVoie");
            string? indice = null, typeVoie = null, chaine;
            if (noeud.SelectSingleNode("indiceDeRepetition") is { } i)
            {
                (indice, chaine) = await InfoGreffeAsync("TYPE_COMPLEMENT_VOIE", i.InnerXml);
                if (chaine != null && anomalies) A += NL + chaine;
            }
            if (noeud.SelectSingleNode("typeDeVoie") is { } t)
            {
                (typeVoie, chaine) = await InfoGreffeAsync("TYPE_VOIE", t.InnerXml);
                if (chaine != null && anomalies) A += NL + chaine;
            }
            var libelle = Lu("libelleDeVoie");
            var localite = Lu("localite");
            var complement = Lu("complementDeLocalisation");
            var codePostal = Lu("codePostal");
            var bureau = Lu("bureauDistributeur");
            if (localite == null && bureau != null) localite = bureau;
            var (pays, chainePays) = await InfoGreffeAsync("PAYS", Lu("codePays"));
            var id = Valide(numero, indice, typeVoie, libelle, codePostal, localite, pays) ? 1 : -1;
            if (chainePays != null && anomalies) A += NL + chainePays;
            string? motif = null;
            if (id == -1 && (numero != null || indice != null || typeVoie != null || libelle != null || complement != null || codePostal != null || localite != null))
                motif += NonRecuperee(numero, indice, typeVoie, libelle, complement, codePostal, localite);
            return (id, motif);
        }

        /// <summary>Les regles de forme de CreateAdresseBase (AdresseBase.cs:223-260, Forcer faux), un texte vide valant absent.</summary>
        private static bool Valide(string? numero, string? complement, string? typeVoie, string? nomVoie, string? codePostal, string? ville, string? pays)
        {
            static bool Vide(string? s) => string.IsNullOrEmpty(s);
            if (Vide(pays)) pays = "FRA";
            if (pays == "FRA")
            {
                (ville, codePostal, _) = TraiterVille(ville ?? "", codePostal);
                if (!Vide(codePostal)) codePostal = string.Concat(codePostal!.TakeWhile(char.IsDigit));
            }
            return !(Vide(ville) || (Vide(codePostal) && pays == "FRA")
                     || (Vide(numero) && Vide(complement) && Vide(typeVoie) && Vide(nomVoie) && Vide(codePostal) && Vide(ville))
                     || ((!Vide(numero) || !Vide(complement)) && Vide(nomVoie)));
        }

        /// <summary>FormatAdresseNonRecupereree (Partie.cs:987-997), au caractere pres.</summary>
        private static string? NonRecuperee(string? numero, string? indice, string? typeVoie, string? libelle, string? complement, string? codePostal, string? localite)
        {
            string? retour = null;
            if (numero != null) retour = numero;
            if (indice != null) retour += " " + indice;
            if (typeVoie != null) retour += " " + typeVoie;
            if (libelle != null) retour += " " + libelle;
            if (complement != null) retour += " " + complement;
            if (codePostal != null) retour += " " + codePostal;
            if (localite != null) retour += " " + localite;
            return retour;
        }

        /// <summary>L'adresse d'un noeud du XML, a la place de l'adresse creee par la V2 (en tete du fichier).</summary>
        private static string? Adresse(XmlNode noeud)
        {
            string? Lu(string nom) => noeud.SelectSingleNode(nom)?.InnerXml;
            return NonRecuperee(Lu("numeroDeVoie"), Lu("indiceDeRepetition"), Lu("typeDeVoie"), Lu("libelleDeVoie"), Lu("complementDeLocalisation"),
                                Lu("codePostal"), Lu("localite") ?? Lu("bureauDistributeur"));
        }

        // ------------------------------------------------------------------ LES NOTES (les paiements)

        /// <summary>NoteProcedure.CreateNoteProcedureFromXmlRPJCEnr (NoteProcedure.cs:184-469) : seules les adresses des paiements
        /// donnent des anomalies ; son catch se tait. <paramref name="info"/> ne sert qu'au texte de la note.</summary>
        private async Task NoteAsync(XmlNode? noeud, string? info)
        {
            _ = info;
            try
            {
                if (noeud!.Name == "representantLegal")
                {
                    // :233-250 : le texte de la note, sans anomalie ; le noeud lu ensuite est celui de la personne.
                    if (noeud.SelectSingleNode("representantLegalPersonnePhysique") is { } physique) noeud = physique;
                    if (noeud.SelectSingleNode("representantLegalPersonneMoral") is { } morale) noeud = morale;
                }
                if (noeud.Name != "paiement") return;
                string? chaine = null;   // le chaineAnomalies de la note (:194), qui garde sa derniere valeur
                async Task Voie(XmlNode adresse, bool remplaceIndice, bool remplaceType)
                {
                    if (adresse.SelectSingleNode("indiceDeRepetition") is { } i)
                    {
                        string? lue;
                        (_, lue) = await InfoGreffeAsync("TYPE_COMPLEMENT_VOIE", i.InnerXml);
                        if (remplaceIndice) A = lue; else chaine = lue;   // :319 « out anomalies »
                        if (chaine != null) A += NL + chaine;
                    }
                    if (adresse.SelectSingleNode("typeDeVoie") is { } t)
                    {
                        string? lue;
                        (_, lue) = await InfoGreffeAsync("TYPE_VOIE", t.InnerXml);
                        if (remplaceType) A = lue; else chaine = lue;     // :412 « out anomalies »
                        if (chaine != null) A += NL + chaine;
                    }
                }
                if (noeud.SelectSingleNode("paiementCarteBleue")?.SelectSingleNode("adressePayeur") is { } payeur) await Voie(payeur, false, false);
                if (noeud.SelectSingleNode("paiementCarteBleueDiffere") is { } differe && differe.SelectSingleNode("adresse") is { } adresseDiffere)
                {
                    // :314-337 puis :349-372 : la meme « adresse » lue deux fois.
                    await Voie(adresseDiffere, true, false);
                    await Voie(adresseDiffere, false, false);
                }
                if (noeud.SelectSingleNode("paiementCompteAbonne")?.SelectSingleNode("paiementValide")?.SelectSingleNode("adressePayeur") is { } abonne)
                    await Voie(abonne, false, true);
            }
            catch (NullReferenceException)
            {
                // Le noeud lu sans test (un « paiement » absent du XML) : CreateNoteProcedureFromXmlRPJCEnr (NoteProcedure.cs:465-468)
                // rend null. Les erreurs SQL de RecupInfoGreffe sont rendues par son propre catch, comme dans la V2.
            }
        }

        // ------------------------------------------------------------------ L'AUDIENCE

        /// <summary>AppelAffaire.CreateAppelAffaireFromXmlRPJC (AppelAffaire.cs:708-730) : l'anomalie de l'audience.</summary>
        private async Task AppelAffaireAsync(XmlNode? noeud)
        {
            var chaine = await AudienceAsync(noeud);
            if (chaine != null) A += NL + chaine;
        }

        /// <summary>AudienceCabinet.GetAudienceFromXmlRPJC (AudienceCabinet.cs:965-1030) : par son numero, sinon par sa date et son
        /// heure parmi les audiences (pas les cabinets) ; null sans anomalie ou en erreur.</summary>
        private async Task<string?> AudienceAsync(XmlNode? noeud)
        {
            try
            {
                DateTime? date = null;
                string? heure = null, chambre = null, section = null;
                if (noeud!.SelectSingleNode("dateAudience") is { } d) date = DateTime.Parse(d.InnerXml, Francais);
                if (noeud.SelectSingleNode("heureAudience") is { } h && h.InnerXml.Length > 0) heure = h.InnerXml;
                if (noeud.SelectSingleNode("chambreAudience") is { } c && c.InnerXml.Length > 0) chambre = c.InnerXml;
                if (noeud.SelectSingleNode("sectionAudience") is { } s && s.InnerXml.Length > 0) section = s.InnerXml;
                var parametres = new List<SqlParameter>();
                string filtre;
                var parNumero = false;
                if (noeud.SelectSingleNode("numeroAudience") is { } numero && int.TryParse(numero.InnerXml, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                {
                    parNumero = true;
                    filtre = "Id = @id";
                    parametres.Add(new SqlParameter("@id", id));
                }
                else
                {
                    filtre = (date is null ? "DateAudience IS NULL" : "DateAudience = @date") + (heure is null ? " AND Heure IS NULL" : " AND Heure = @heure")
                             + " AND EstAudience = 1";
                    if (date is { } jour) parametres.Add(new SqlParameter("@date", jour));
                    if (heure is not null) parametres.Add(new SqlParameter("@heure", heure));
                }
                var lues = new List<(DateTime? Date, string Heure)>();
                await using (var r = await LectureV2.LireAsync(cn, $"SELECT TOP (2) DateAudience, Heure FROM pcol.Audience WHERE {filtre}", ct, [.. parametres]))
                    while (await r.ReadAsync(ct)) lues.Add((r["DateAudience"] as DateTime?, r["Heure"] as string ?? ""));
                var criteres = "\r\n Date Audience : " + (date ?? DateTime.MinValue).ToString("d", Francais) + " Heure audience : " + heure
                               + " Chambre : " + chambre + " Section : " + section;
                if (lues.Count > 1) return "Plusieurs audiences correspondent au(x) critère(s)." + criteres;
                if (lues.Count == 0) return "Aucune audience ne correspond au(x) critère(s)." + criteres;
                string? anomalies = null;
                if (parNumero)
                {
                    var (dateLue, heureLue) = lues[0];
                    if (dateLue != date)
                        anomalies += NL + "La date de l'audience saisie par identifiant (" + (dateLue ?? DateTime.MinValue).ToString(Francais)
                                     + ") ne correspond pas à la date saisie dans les critères (" + date?.ToString(Francais) + ")";
                    if (heureLue != (heure ?? ""))
                        anomalies += NL + "L'heure de l'audience saisie par identifiant (" + heureLue + ") ne correspond pas à l'heure saisie dans les critères (" + heure + ")";
                }
                return anomalies;
            }
            catch (Exception e) when (e is NullReferenceException or FormatException or System.Data.SqlTypes.SqlTypeException or SqlException)
            {
                // Le noeud « audience » absent (lu sans test), sa date illisible (DateTime.Parse) ou hors des bornes d'un datetime SQL
                // (SqlTypeException a l'envoi du parametre), la lecture d'AUDIENCE_CABINET en echec : GetAudienceFromXmlRPJC
                // (AudienceCabinet.cs:1026-1029) rend null, sans anomalie.
                return null;
            }
        }
    }
}
