using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// L'AVIS BODACC RÉDIGÉ DEPUIS LES DONNÉES DE L'ANNONCE (lot 28 du plan-9ec7f16d, 24/12/2026) : annonce, rectificatif ou annulation, tels que RIG v2 les écrit.
///
///   Registre (<see cref="RegistreAsync"/>) : VB6\Bin Ult\ULT_CPETIOT\modFctBodaccXML.bas -- GenererFluxXMLBodaccA, B et C, CollecterDonneesBodacc, AdressePourXML ; GenerateurFluxBodaccRcs.cs:507 (CBC). L'avis dit ce que
///     l'annonce a figé (BODACC_RCS_XML) et les personnes qu'elle cite (BODACC_RCS_XML_DET) : dirigeant, précédent propriétaire (PPRO), précédent exploitant (PE), second acquéreur (ACQ).
///   Judiciaire (<see cref="JudiciaireAsync"/>) : GenerationXml.cs et LignePersonne.cs (Outils\DLL\RigMetier\JUDICIAIRE\GenerationXML IPubliciteJudiciaire). L'avis dit le débiteur
///     tel qu'il est le jour de l'envoi, puis chaque débiteur à qui la procédure est étendue ; son jugement est déjà écrit dans l'annonce.
///
/// Une donnée qui manque refuse l'avis en nommant ce qui manque ; le schéma de la DILA contrôle le reste (BodaccBordereau.PreparerAsync).
/// </summary>
internal static class BodaccRedaction
{
    internal sealed record Avis(int Id, string Identifiant, XElement Xml, DateTime Date);

    public static Task<Avis> ComposerAsync(GesteEnCours geste, int id, string greffe, FamilleBodacc f, CancellationToken ct)
        => f.ParBordereau ? JudiciaireAsync(geste, id, greffe, f, ct) : RegistreAsync(geste, id, greffe, f, ct);

    // ------------------------------------------------------------------------------------------------ CE QUE LES DEUX PARTAGENT

    /// <summary>L'annonce, le greffe qui la publie et la parution de l'annonce qu'elle rectifie ou annule.</summary>
    private const string Commun = """
        SELECT b.BDCCR_TYPE_ANNONCE, b.BDCCR_IDENTIFIANT_CLIENT, b.BDCCR_IDENTIFIANT_REEMISSION, b.BDCCR_COUT_BODACC, b.BDCCR_MONNAIE,
            g.CodeGreffeBodacc AS Numero, g.Ville AS Ville, t.TypeTribunalBodacc AS Tribunal,
            prec.BDCCR_NUM_PARUTION AS Parution, prec.BDCCR_DATE_PUBLICITE AS Publiee, prec.BDCCR_NUMERO_ANNONCE AS NumeroAnnonce,
        """;
    private const string DuGreffe = """

        LEFT JOIN v2.BODACC prec ON prec.BDCCR_ID_BDCRC=b.BDCCR_ID_PREC_BOD
        JOIN ref.Greffe g ON g.Code=@g
        JOIN ref.TypeGreffe t ON t.Code=g.TypeGreffe
        WHERE b.BDCCR_ID_BDCRC=@id
        """;

    private sealed class Ligne(Dictionary<string, object> valeurs)
    {
        public object this[string cle] => valeurs[cle];
        public string Texte(string cle) => Brut(cle).Trim();

        /// <summary>La valeur telle quelle : RIG v2 publie l'espace que l'agent a laisse en fin de saisie (en judiciaire), ou en fait un point (Nettoyer, au registre).</summary>
        public string Brut(string cle) => valeurs[cle].ToString()!;

        /// <summary>Un texte du judiciaire : les retours a la ligne n'arrivent pas dans le bordereau de RIG v2 (vu sur toutes ses annonces qui en saisissent un).</summary>
        public string SansRetour(string cle) => Brut(cle).Replace("\r", "").Replace("\n", "");
        public bool Oui(string cle) => valeurs[cle] is true;
        public int? Cle(string cle) => valeurs[cle] as int?;
        public string? Jour(string cle) => Date(valeurs[cle]);
    }

    private static async Task<List<Ligne>> LignesAsync(GesteEnCours geste, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] p)
    {
        var lignes = new List<Ligne>();
        await using var r = await geste.LireAsync(sql, ct, [.. p.Select(x => new SqlParameter(x.Nom, x.Valeur ?? DBNull.Value))]);
        while (await r.ReadAsync(ct)) lignes.Add(new(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, r.GetValue)));
        return lignes;
    }

    private static async Task<Ligne> UneAsync(GesteEnCours geste, string sql, string absente, CancellationToken ct, params (string Nom, object? Valeur)[] p)
        => await LignesAsync(geste, sql, ct, p) switch
        {
            [var seule] => seule,
            [] => throw new InvalidDataException(absente),
            _ => throw new InvalidDataException("Plusieurs dossiers pour une même annonce."),
        };

    private static XElement? Champ(string nom, string? texte) => string.IsNullOrWhiteSpace(texte) ? null : new XElement(nom, texte.Trim());
    private static XElement? ChampBrut(string nom, string texte) => string.IsNullOrWhiteSpace(texte) ? null : new XElement(nom, texte);
    private static string? Date(object valeur) => (valeur as DateTime?)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Mots(string texte, bool premier = false, bool uneLettre = false) => MentionsOfficeV2.MajusculePremiereLettreMots(texte, uneLettre, premier);
    private static string Limite(string s, int max) => s[..Math.Min(max, s.Length)];

    private static (string Racine, bool Annule, bool Corrige) Genre(Ligne a) => a.Texte("BDCCR_TYPE_ANNONCE") switch
    {
        "C" => ("annonce", false, false),
        "M" => ("rectificatif", false, true),
        "S" => ("annulation", true, true),
        var autre => throw new InvalidDataException($"Type d'annonce « {autre} » inconnu."),
    };

    /// <summary>La racine et le dossier, jusqu'au tribunal. <paramref name="ville"/> et <paramref name="tribunal"/> : ceux du greffe, ou de la juridiction extérieure d'une procédure.</summary>
    private static (XElement Racine, XElement Dossier) Tete(Ligne a, string racine, string identifiant, string greffe, FamilleBodacc f, string tribunal, string ville)
    {
        if (identifiant.Length == 0 || ville.Length == 0) throw new InvalidDataException("Identifiant client ou ville du greffe manquant.");
        var departement = a.Texte("Numero") switch
        {
            "2001" => "2A", "2002" or "2097" or "2098" or "2099" or "2088" => "2B",
            _ => greffe.StartsWith("97", StringComparison.Ordinal) || f.EstPolynesie ? greffe[..3] : greffe[..2]
        };
        var nom = f.ParBordereau && ville.StartsWith("Le ", StringComparison.OrdinalIgnoreCase) ? "du " + ville[3..]
            : ("AEIOUY".Contains(char.ToUpperInvariant(ville[0])) ? "d'" : "de ") + ville;
        var dossier = new XElement("dossier", Champ("numeroGreffe", a.Texte("Numero")), Champ("numeroDepartement", departement),
            new XElement("tribunal", Champ("typeTribunal", tribunal), Champ("nomTribunal", f.ParBordereau ? Mots(nom) : nom)));
        return (new XElement(racine, Champ("identifiantClient", identifiant), Champ("identifiantReemission", a.Texte("BDCCR_IDENTIFIANT_REEMISSION")), dossier), dossier);
    }

    /// <summary>AjouterElementAvisPrecedent, GenererParutionAvisPrecedentline : où l'annonce corrigée a paru. Tant qu'elle n'a pas paru, rien ne peut la désigner.</summary>
    private static XElement Precedent(Ligne a, FamilleBodacc f)
    {
        if (a.Texte("Parution").Length == 0 || a.Jour("Publiee") is not { } jour || a.Texte("NumeroAnnonce").Length == 0)
            throw new InvalidDataException("L'annonce à rectifier ou à annuler n'a ni numéro de parution, ni date, ni numéro d'annonce : attendre sa parution au BODACC.");
        var publication = f.ParBordereau ? f.EstPolynesie ? "BOPF Procedure" : "BODACC A"
            : f.EstPolynesie ? "JOAM" : f.TypesBordereau == AnnoncesBodacc.A.TypesBordereau ? "BODACC A" : f.TypesBordereau == AnnoncesBodacc.B.TypesBordereau ? "BODACC B" : "BODACC C";
        return new("parutionAvisPrecedent", Champ("nomPublication", publication), Champ("numeroParution", a.Texte("Parution")), Champ("dateParution", jour), Champ("numeroAnnonce", a.Texte("NumeroAnnonce")));
    }

    /// <summary>NumeroFormatePapeete (ULT_CPETIOT\modFctGenerales.bas:805 ; NonInscrit.cs:210) : « 2025A02449 » devient « 25 2449 A », « 2025NI00024 » « 25 24 NI » ; null hors format.</summary>
    internal static string? NumeroPolynesie(string gestion)
    {
        if (gestion.Length != 10 && !(gestion.Length == 11 && gestion.Contains("NI", StringComparison.Ordinal))) return null;
        gestion = gestion.Replace("NI", "F");
        var chrono = gestion[5..].TrimStart('0');
        return $"{gestion[2..4]} {chrono} {(gestion[4] == 'F' ? "NI" : gestion[4])}";
    }

    /// <summary>« 123456789 » devient « 123 456 789 » ; null si ce n'est pas un SIREN.</summary>
    private static string? Siren(string brut)
    {
        var siren = brut.Replace(" ", "");
        return siren.Length == 9 && siren.All(char.IsAsciiDigit) ? $"{siren[..3]} {siren[3..6]} {siren[6..]}" : null;
    }

    private static XElement Immatriculation(string? numero, string registre, string? greffe, string? statut) => new("inscriptionRCS",
        new XElement("numeroImmatriculation", Champ("numeroIdentification", numero), Champ("codeRCS", registre), Champ("nomGreffeImmat", greffe), Champ("statutRCS", statut)));

    private static XElement NonInscrit() => new("inscriptionRCS", new XElement("nonInscrit", "N"));

    // ------------------------------------------------------------------------------------------------ LE REGISTRE

    // ConstruireRequeteBordereau (modFctBodaccXML.bas:1548-1703). Un avis préalable peut porter sur un non-inscrit : l'action vise alors IdNonInscrit, un dossier comme un autre.
    private const string Registre = Commun + """

            b.BDCCR_AP_SUR_NI, d.Siren, d.NumeroGestion, d.EstAutoEntrepreneur,
            x.*, a.DateArrivee, i.DateFormalite AS Formalite, p.DateDepot AS Depot,
            c.R_BODACCCATE_EXHAUSTIF_EDIT AS Categorie, c.R_BODACCCATE_TYPE_CATEGORIE AS Nature,
            fj.LibelleExhaustif AS Forme, gi.Ville AS Immat
        FROM v2.BODACC b
        JOIN v2.BODACC_RCS_XML x ON x.BDCRCX_ID_BDCRC=b.BDCCR_ID_BDCRC
        JOIN rcs.Action a ON a.IdAnnonceBodacc=b.BDCCR_ID_BDCRC
        JOIN rcs.Dossier d ON d.Id=ISNULL(a.IdDossier,a.IdNonInscrit)
        LEFT JOIN rcs.InscriptionRegistre i ON i.Id=a.IdInscriptionRegistre
        LEFT JOIN rcs.Depot p ON p.Id=a.IdDepot
        LEFT JOIN v2.BODACC_CATEGORIE c ON c.R_BODACCCATE_VALEUR=x.BDCRCX_BODACC_CATEGORIE
        LEFT JOIN ref.FormeJuridique fj ON fj.Code=x.BDCRCX_FORME_JURIDIQUE_UTI
        LEFT JOIN ref.Greffe gi ON gi.Code=x.BDCRCX_CODE_GREFFE
        """ + DuGreffe;

    private const string Citees = """
        SELECT x.BDCRCXD_TYPE_DETAIL, x.BDCRCXD_ADMINISTRATION, x.BDCRCXD_SIREN, x.BDCRCXD_NUM_GESTION, x.BDCRCXD_NON_INSCRIT, x.BDCRCXD_PM, x.BDCRCXD_STATUT_RCS,
            x.BDCRCXD_DENOMINATION_USAGE, x.BDCRCXD_PATRONYME, x.BDCRCXD_PRENOMS, x.BDCRCXD_NOM_USAGE, g.Ville
        FROM v2.BODACC_RCS_XML_DET x LEFT JOIN ref.Greffe g ON g.Code=x.BDCRCXD_CODE_GREFFE
        WHERE x.BDCRCXD_ID_BDCRCX=@id ORDER BY x.BDCRCXD_ID_BDCRCXD
        """;

    /// <summary>Bodacc.NettoyageTexteBodacc (RigMetier\Bodacc\Bodacc.cs:359-436), que RIG v2 passe sur chaque texte du registre sauf la dénomination et la catégorie : tabulations, retours à la
    /// ligne et ponctuations répétées réduits, ponctuation de tête retirée, de queue réduite à un point, première lettre en majuscule.</summary>
    internal static string Nettoyer(string texte)
    {
        texte = Regex.Replace(texte, "[\t\r\n]", " ");
        foreach (var signe in " ,;:'?!") texte = Regex.Replace(texte, $"[{signe}]{{2,}}", signe.ToString());
        texte = Regex.Replace(texte, @"[\.]{4,}", ".");
        texte = Regex.Replace(texte, @"([^\.])([\.]{2})([^\.])", "$1.$3");
        texte = Regex.Replace(texte, @"([^\.])([\.]{2}$)", "$1.");
        texte = Regex.Replace(texte, @"(^[^\w*]+)(.*)", "$2");
        texte = Regex.Replace(texte, @"([^\.])([^\w*]+$)", "$1.").Trim();
        return Regex.IsMatch(texte, @"\w+") ? char.ToUpper(texte[0], CultureInfo.CurrentCulture) + texte[1..] : "";
    }

    private static string Montant(object valeur) => Convert.ToDecimal(valeur, CultureInfo.InvariantCulture).ToString("00.00", CultureInfo.InvariantCulture);

    private static IEnumerable<XElement> Prenoms(string prenoms) => Nettoyer(prenoms).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => new XElement("prenom", p));

    /// <summary>AjouterElementEntourage : une personne que l'annonce cite, société ou personne physique, avec son immatriculation.</summary>
    private static XElement Citee(Ligne p, FamilleBodacc f)
    {
        string X(string cle) => Nettoyer(p.Brut("BDCRCXD_" + cle));
        var numero = Siren(p.Texte("BDCRCXD_SIREN")) ?? (f.EstPolynesie ? NumeroPolynesie(p.Texte("BDCRCXD_NUM_GESTION")) : null);
        var inscription = p.Oui("BDCRCXD_NON_INSCRIT") ? NonInscrit() : Immatriculation(numero, "RCS", p.Texte("Ville"), p.Texte("BDCRCXD_STATUT_RCS"));
        return p.Oui("BDCRCXD_PM") ? new("personneMorale", Champ("denomination", X("DENOMINATION_USAGE")), inscription)
            : new("personnePhysique", Champ("nom", X("PATRONYME")), Prenoms(p.Brut("BDCRCXD_PRENOMS")), Champ("nomUsage", X("NOM_USAGE")), inscription);
    }

    private static async Task<Avis> RegistreAsync(GesteEnCours geste, int id, string greffe, FamilleBodacc f, CancellationToken ct)
    {
        var a = f.TypesBordereau == AnnoncesBodacc.A.TypesBordereau;
        var c = f == AnnoncesBodacc.C || f == AnnoncesBodacc.Cbc;
        var r = await UneAsync(geste, Registre, "Dossier ou référence du greffe absent.", ct, ("@id", id), ("@g", greffe));
        string X(string cle) => Nettoyer(r.Brut("BDCRCX_" + cle));
        string? Jour(string cle) => r.Jour("BDCRCX_" + cle);
        var (racine, annule, corrige) = Genre(r);
        var identifiant = r.Texte("BDCCR_IDENTIFIANT_CLIENT") is { Length: > 0 } donne ? donne : BodaccV2.IdentifiantClient(greffe, id);
        var ville = r.Texte("Ville");
        var (xml, dossier) = Tete(r, racine, identifiant, greffe, f, r.Texte("Tribunal"), ville);

        var statut = r.Texte("BDCRCX_STATUT_RCS");
        XElement inscription;
        if (r.Oui("BDCCR_AP_SUR_NI")) inscription = NonInscrit();
        else
        {
            // BODACC_SIREN_FACULTATIF (« pour Papeete notamment ») : sans SIREN, le numero de gestion fait l'identification (NumeroFormatePapeete).
            var numero = Siren(r.Texte("Siren")) ?? (f.EstPolynesie && r.Texte("Siren").Length == 0 ? NumeroPolynesie(r.Texte("NumeroGestion")) : null);
            inscription = Immatriculation(numero ?? throw new InvalidDataException("SIREN manquant ou incomplet."), "RCS", r.Texte("Immat") is { Length: > 0 } v ? v : ville, statut);
        }
        var date = (c ? r["Depot"] : a && r["DateArrivee"] is DateTime ? r["DateArrivee"] : r["Formalite"]) as DateTime?;
        if (date is null || r["BDCCR_COUT_BODACC"] is DBNull) throw new InvalidDataException("Date de dépôt ou tarif manquant.");
        var facture = new XElement("facturation", Champ("dateDepotAvis", Date(date.Value)), Champ("montantTarif", Montant(r["BDCCR_COUT_BODACC"])), Champ("devise", r.Texte("BDCCR_MONNAIE")));
        var precedent = corrige ? Precedent(r, f) : null;

        var denomination = Champ("denomination", r.Texte("BDCRCX_DENOMINATION_USAGE"));
        var siege = annule ? null : await AdresseDuRegistreAsync(geste, r.Cle("BDCRCX_ID_ADRBS_SP"), "adresseFrance", ct);
        var forme = Champ("formeJuridique", Nettoyer(r.Brut("Forme")));
        var sigle = Champ("sigle", X("SIGLE"));
        var descriptif = Champ("descriptif", X("DESCRIPTIF"));
        if (c)
        {
            dossier.Add(inscription, denomination);
            if (!annule)
            {
                dossier.Add(sigle, forme, siege);
                xml.Add(new XElement("depot", Champ("dateCloture", Jour("DATE_CLOTURE")), f == AnnoncesBodacc.Cbc ? null : Champ("typeDepot", r.Texte("Categorie")), descriptif));
            }
            xml.Add(facture, precedent);
            return new(id, identifiant, xml, date.Value);
        }

        var citees = await LignesAsync(geste, Citees, ct, ("@id", r["BDCRCX_ID_BDCRCX"]));
        List<XElement> De(string type) => [.. citees.Where(p => p.Texte("BDCRCXD_TYPE_DETAIL") == type).Select(p => Citee(p, f))];
        XElement? Groupe(string nom, string type) => De(type) is { Count: > 0 } personnes ? new XElement(nom, personnes) : null;
        var ep = annule ? null : await AdresseDuRegistreAsync(geste, r.Cle("BDCRCX_ID_ADRBS_EP"), a ? "adresse" : "adresseFrance", ct);
        var activite = Champ("activite", X("ACTIVITE_DECLAREE"));
        var commercial = Champ("nomCommercial", X("NOM_COMMERCIAL"));
        var pp = statut == "A";
        if (pp)
        {
            var personne = new XElement("personnePhysique", Champ("nom", X("PATRONYME")), Prenoms(r.Brut("BDCRCX_PRENOMS_ETAT_CIVIL")),
                r.Oui("EstAutoEntrepreneur") ? Champ("StatutQualite", "autoentrepreneur") : null, Champ("nomUsage", X("NOM_USAGE")));
            if (!a || !annule) personne.Add(Champ("pseudonyme", X("PSEUDONYME")));
            personne.Add(annule ? null : commercial, inscription);
            if (!a && !annule) personne.Add(activite, ep);
            dossier.Add(personne);
        }
        else if (annule) dossier.Add(new XElement("personneMorale", denomination, inscription));
        else
        {
            XElement? capital = null;
            if (r["BDCRCX_MONTANT"] is not DBNull)
            {
                var (montant, monnaie) = (Montant(r["BDCRCX_MONTANT"]), r.Texte("BDCRCX_MONNAIE"));
                capital = r.Oui("BDCRCX_VARIABLE") ? new("capital", Champ("capitalVariable", montant + " " + monnaie)) : new("capital", Champ("montantcapital", montant), Champ("devise", monnaie));
            }
            var administration = citees.Where(p => p.Texte("BDCRCXD_TYPE_DETAIL") == "DIRI").Select(p => Champ("administration", Nettoyer(p.Brut("BDCRCXD_ADMINISTRATION")))).ToList();
            dossier.Add(a
                ? new XElement("personneMorale", denomination, forme, commercial, sigle, administration, inscription, capital, siege)
                : new XElement("personneMorale", denomination, forme, capital, commercial, administration, sigle, inscription, activite,
                    siege is null ? null : new XElement("siegeSocial", siege), ep is null ? null : new XElement("etablissementPrincipal", ep)));
        }
        var effet = Champ("dateEffet", Jour("DATE_EFFET"));
        var debut = Champ("dateCommencementActivite", Jour("DATE_DEBUT_ACTIVITE"));
        if (a)
        {
            dossier.Add(De("ACQ"));
            var genre = r.Texte("Nature") switch { "C" => "creation", "I" => "immatriculation", "V" => "vente", _ => throw new InvalidDataException("Catégorie RCI inconnue.") };
            var acte = new XElement(genre);
            if (annule) acte.Value = "O";
            else
            {
                acte.Add(Champ("categorie" + char.ToUpperInvariant(genre[0]) + genre[1..], r.Texte("Categorie")), genre == "creation" ? null : effet, debut);
                if (genre == "vente")
                {
                    if (X("JOURNAL_TITRE").Length > 0 || Jour("JOURNAL_DATE") is not null)
                        acte.Add(new XElement("journal", Champ("titre", X("JOURNAL_TITRE")), Champ("date", Jour("JOURNAL_DATE"))));
                    acte.Add(Champ("oppositions", X("OPPOSITIONS")), Champ("declarationCreances", X("DECLARATION_CREANCES")));
                }
                acte.Add(descriptif);
            }
            xml.Add(facture, new XElement("acte", acte));
            if (!annule)
            {
                var etablissement = new XElement("etablissement", Champ("origineFonds", X("ORIGINE_FONDS")), Champ("qualiteEtablissement", X("TYPE_ADRESSE")), activite, ep);
                xml.Add(etablissement.HasElements ? etablissement : null, Groupe("precedentProprietaire", "PPRO"), Groupe("precedentExploitant", "PE"));
            }
            xml.Add(precedent);
        }
        else
        {
            var radiation = r.Oui("BDCRCX_RADIATION") || r.Texte("BDCRCX_TYPE_FORMALITE") == "RAD";
            xml.Add(new XElement("acte", annule ? new XElement(radiation ? "radiationAuRCS" : "modificationsGenerales", "O")
                : !radiation ? new XElement("modificationsGenerales", Groupe("precedentExploitant", "PE"), descriptif, effet, debut)
                : new XElement("radiationAuRCS", pp ? new XElement("radiationPP", Champ("dateCessationActivitePP", Jour("DATE_CESSATION_ACTIVITE"))) : Champ("radiationPM", "O"))), facture, precedent);
        }
        return new(id, identifiant, xml, date.Value);
    }

    // ------------------------------------------------------------------------------------------------ LES PROCÉDURES COLLECTIVES

    // ILigneGenXML_IPubliciteJudiciaire.ListePersonnes : la procédure (ou la prévention) de l'évènement, son débiteur, sa juridiction quand elle est extérieure.
    private const string Judiciaire = Commun + """

            b.BDCCR_DATE_ENVOI AS Envoi, b.BDCCR_FLUX_XML AS Jugement, ev.IdProcedure AS Procedure_, ev.IdPrevention AS Prevention, ev.DateEvenement AS DateEvenement,
            ty.R_TYPEBODACC_NATURE_JUGEMENT AS Nature, j.Ville AS VilleExterieure, j.NomTribunal AS TribunalExterieur, pc.JuridictionExterieure AS Exterieure
        FROM v2.BODACC b
        JOIN pcol.Evenement ev ON ev.Id=b.BDCCR_ID_EVNPR
        LEFT JOIN v2.TYPE_BODACC ty ON ty.R_TYPEBODACC_VALEUR=b.BDCCR_TYPE_BODACC
        LEFT JOIN pcol.ProcedureCollective pc ON pc.Id=ev.IdProcedure
        LEFT JOIN ref.Juridiction j ON j.Code=pc.JuridictionExterieure
        """ + DuGreffe;

    /// <summary>Le débiteur de la procédure d'abord, puis chaque débiteur à qui elle est étendue (d'un jugement d'extension : ceux de ce jour-là). Un non-inscrit l'emporte sur un dossier (LignePersonne).</summary>
    private const string Debiteurs = """
        SELECT s.IdDebiteur, s.InscritRm, s.DepartementRm, s.IdAdresse, d.Id AS IdDossier, CONVERT(bit, CASE WHEN d.Genre=N'NonInscrit' THEN 1 ELSE 0 END) AS EstNonInscrit,
            d.TypeRcs, d.NumeroGestion, d.EstEirl, d.CodeGreffe, d.DateRadiation, gr.Ville AS VilleRcs, COALESCE(d.Siren, pe.Siren, e.SirenDeclare) AS Siren,
            CONVERT(bit, CASE WHEN m.IdDossier IS NULL THEN 0 ELSE 1 END) AS EstMorale, i.Denomination, i.Sigle, i.Patronyme, i.Prenoms, i.NomUsage,
            fj.LibelleExhaustif AS Forme, fj.FileNumeroGestion AS File_
        FROM (
            SELECT 0 AS Ordre, CONVERT(int,NULL) AS IdDebiteur, (SELECT dos.Id FROM rcs.Dossier AS dos WHERE dos.Id = pcol.ProcedureCollective.IdDossier AND dos.Genre = N'Rcs') AS IdRcs, (SELECT dos.NumeroNonInscrit FROM rcs.Dossier AS dos WHERE dos.Id = pcol.ProcedureCollective.IdDossier) AS IdNonInscrit, pcol.ProcedureCollective.EstInscriteMetiers AS InscritRm, pcol.ProcedureCollective.DepartementMetiers AS DepartementRm, CONVERT(int,NULL) AS IdAdresse
            FROM pcol.ProcedureCollective WHERE pcol.ProcedureCollective.Id=@pc
            UNION ALL SELECT x.Ordre+1, x.Id, (SELECT dos.Id FROM rcs.Dossier AS dos WHERE dos.Id = x.IdDossier AND dos.Genre = N'Rcs'), (SELECT dos.NumeroNonInscrit FROM rcs.Dossier AS dos WHERE dos.Id = x.IdDossier), x.EstInscritMetiers, x.DepartementMetiers, NULL
            FROM pcol.DebiteurEtendu AS x WHERE x.IdProcedure=@pc AND x.IdDossier IS NOT NULL AND (@extension IS NULL OR x.DateExtension=@extension)
            UNION ALL SELECT 0, NULL, (SELECT dos.Id FROM rcs.Dossier AS dos WHERE dos.Id = v.IdDossier AND dos.Genre = N'Rcs'), (SELECT dos.NumeroNonInscrit FROM rcs.Dossier AS dos WHERE dos.Id = v.IdDossier), v.EstInscriteMetiers, v.DepartementMetiers, v.IdAdresse
            FROM pcol.Prevention AS v WHERE v.Id=@prevention AND @pc IS NULL
        ) AS s
        LEFT JOIN rcs.Dossier n ON n.NumeroNonInscrit=s.IdNonInscrit
        LEFT JOIN rcs.Dossier d ON d.Id=ISNULL(n.Id,s.IdRcs)
        LEFT JOIN rcs.DossierMorale m ON m.IdDossier=d.Id
        LEFT JOIN rcs.DossierPhysique p ON p.IdDossier=d.Id
        LEFT JOIN rcs.Identite i ON i.Id=COALESCE(m.IdIdentite,p.IdIdentite)
        LEFT JOIN rcs.Identite e ON e.Id=d.IdIdentite
        LEFT JOIN rcs.Personne pe ON pe.Id=e.IdPersonne
        LEFT JOIN ref.FormeJuridique fj ON fj.Code=i.FormeJuridique
        LEFT JOIN ref.Greffe gr ON gr.Code=d.CodeGreffe
        ORDER BY s.Ordre, s.IdDebiteur
        """;

    // ProcedureCollective.ListeEtablissementsPC, Prevention.ListeEtablissementsPC : un établissement sans type d'adresse ne compte pas.
    private const string Etablissements = """
        SELECT e.IdDebiteurEtendu AS IdDebiteur, e.Ordre AS Ordre, e.IdAdresse AS IdAdresse, e.Enseigne AS Enseigne, e.Activite AS Activite, g.Ville
        FROM pcol.EtablissementProcedure e LEFT JOIN ref.Greffe g ON g.Code=e.CodeGreffe
        WHERE (e.IdProcedure=@pc OR (@pc IS NULL AND e.IdPrevention=@prevention)) AND e.TypeAdresse IS NOT NULL ORDER BY e.Ordre
        """;

    private static async Task<Avis> JudiciaireAsync(GesteEnCours geste, int id, string greffe, FamilleBodacc f, CancellationToken ct)
    {
        var r = await UneAsync(geste, Judiciaire, "Évènement de procédure ou référence du greffe absent.", ct, ("@id", id), ("@g", greffe));
        var (racine, annule, corrige) = Genre(r);
        var identifiant = r.Texte("BDCCR_IDENTIFIANT_CLIENT");
        var (pc, prevention) = (r.Cle("Procedure_"), r.Cle("Prevention"));
        var exterieure = r.Texte("Exterieure").Length > 0;
        var (xml, dossier) = Tete(r, racine, identifiant, greffe, f, exterieure ? TribunalExterieur(r.Texte("TribunalExterieur")) : r.Texte("Tribunal"), r.Texte(exterieure ? "VilleExterieure" : "Ville"));
        if (r["Envoi"] is not DateTime envoi || r["BDCCR_COUT_BODACC"] is DBNull) throw new InvalidDataException("Date de dépôt ou tarif manquant.");

        var extension = r.Texte("Nature").StartsWith("JGT_EXT", StringComparison.Ordinal) ? r["DateEvenement"] : null;
        var debiteurs = await LignesAsync(geste, Debiteurs, ct, ("@pc", pc), ("@prevention", prevention), ("@extension", extension));
        var etablissements = await LignesAsync(geste, Etablissements, ct, ("@pc", pc), ("@prevention", prevention));
        if (debiteurs.Count == 0 || debiteurs.Any(d => d.Cle("IdDossier") is null)) throw new InvalidDataException("Débiteur de la procédure introuvable.");
        foreach (var d in debiteurs) dossier.Add(await DebiteurAsync(geste, r, d, etablissements, f, exterieure, annule, pc is not null, ct));

        var jugement = XElement.Parse(r.SansRetour("Jugement").Trim().Replace("  ", " "));
        if (jugement.Name != (annule ? "jugementAnnule" : "jugement")) throw new InvalidDataException("Jugement manquant.");
        xml.Add(new XElement("facturation", Champ("dateDepotAvis", Date(envoi)), Champ("montantTarif", Convert.ToString(r["BDCCR_COUT_BODACC"], CultureInfo.InvariantCulture)),
            Champ("devise", r.Texte("BDCCR_MONNAIE"))), jugement, corrige ? Precedent(r, f) : null);
        return new(id, identifiant, xml, envoi);
    }

    /// <summary>GenererPersonneMorale et GenererPersonnePhysique : la même suite pour un dossier du registre et pour un non-inscrit ; seule l'immatriculation diffère.</summary>
    private static async Task<XElement> DebiteurAsync(GesteEnCours geste, Ligne r, Ligne d, List<Ligne> etablissements, FamilleBodacc f, bool exterieure, bool annule, bool procedure, CancellationToken ct)
    {
        var morale = d.Oui("EstMorale");
        var personne = new XElement(morale ? "personneMorale" : "personnePhysique");
        var registre = "RCS";
        if (morale)
        {
            personne.Add(ChampBrut("denomination", d.Brut("Denomination")));
            if (!annule) personne.Add(ChampBrut("formeJuridique", d.Brut("Forme")), ChampBrut("sigle", d.Brut("Sigle")));
        }
        else
        {
            var patrimoines = d.Oui("EstEirl") ? await LignesAsync(geste, "SELECT Denomination, Registre FROM rcs.PatrimoineAffecte WHERE IdDossier=@d", ct, ("@d", d["IdDossier"])) : [];
            if (patrimoines.Count > 1) throw new InvalidDataException("Plusieurs patrimoines affectés (EIRL) : l'agent doit dire lequel la procédure concerne.");
            if (patrimoines is [var eirl])
            {
                registre = eirl.Texte("Registre");
                personne.Add(ChampBrut("denominationEIRL", SansAccents(eirl.Brut("Denomination"))));
            }
            else
            {
                // Une procédure collective publie toujours un nom d'usage, avec la mention « (EI) » (_AjoutMentionEI) ; une prévention, seulement celui de la personne.
                var usage = d.Brut("NomUsage");
                if (procedure) usage = MentionEi(usage.Trim().Length > 0 ? usage : d.Brut("Patronyme"));
                personne.Add(ChampBrut("nom", SansAccents(d.Brut("Patronyme"))),
                    d.Texte("Prenoms").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => Champ("prenom", Mots(p))), ChampBrut("nomUsage", SansAccents(usage)));
            }
        }
        personne.Add(InscriptionDebiteur(r, d, etablissements, f, exterieure, registre));
        if (d.Oui("InscritRm")) personne.Add(InscriptionRm(d));
        if (annule) return personne;

        var lies = d.Cle("IdDebiteur") is { } debiteur ? etablissements.Where(e => e.Cle("IdDebiteur") == debiteur).ToList() : [];
        if ((lies.FirstOrDefault() ?? etablissements.FirstOrDefault()) is not { } premier) throw new InvalidDataException("Pas d'établissement pour le débiteur : son activité et son adresse manquent.");
        var adresse = procedure ? (lies.FirstOrDefault() ?? etablissements.FirstOrDefault(e => Convert.ToInt32(e["Ordre"], CultureInfo.InvariantCulture) == 1) ?? premier).Cle("IdAdresse") : d.Cle("IdAdresse");
        var enseigne = Mots(premier.Texte("Enseigne"));
        personne.Add(Champ("enseigne", enseigne.Length == 0 ? null : char.ToUpper(enseigne[0], CultureInfo.CurrentCulture) + enseigne[1..]),
            ChampBrut("activite", premier.SansRetour("Activite").Replace('/', ',').Replace('\\', ',').ToLowerInvariant()), await AdresseJudiciaireAsync(geste, adresse, ct));
        return personne;
    }

    /// <summary>GenererInscriptionRCS : un dossier est immatriculé ici ; un non-inscrit dont on connaît le greffe et le SIREN est immatriculé là-bas ; les autres sont « non inscrits ».</summary>
    private static XElement InscriptionDebiteur(Ligne r, Ligne d, List<Ligne> etablissements, FamilleBodacc f, bool exterieure, string registre)
    {
        var siren = Siren(d.Texte("Siren"));
        var ailleurs = d.Oui("EstNonInscrit") && d.Texte("CodeGreffe").Length > 0 && d.Texte("Siren").Length > 0;
        if (d.Oui("EstNonInscrit") && !ailleurs) return NonInscrit();
        var numero = f.EstPolynesie ? NumeroPolynesie(d.Texte("NumeroGestion")) : siren;
        if (numero is null) throw new InvalidDataException("SIREN du débiteur manquant ou incomplet.");
        // GetVille : dans une procédure ouverte ailleurs, le greffe d'un dossier d'ici est celui de son premier établissement, sauf un dossier principal encore vivant.
        var ici = !exterieure || ailleurs || (d.Texte("TypeRcs").EndsWith('1') && d["DateRadiation"] is DBNull);
        var ville = ailleurs ? d.Texte("VilleRcs") : ici ? r.Texte("Ville") : etablissements.FirstOrDefault()?.Texte("Ville") is { Length: > 0 } v ? v : r.Texte("VilleExterieure");
        var statut = ailleurs ? !d.Oui("EstMorale") ? "A" : d.Texte("File_") is { Length: > 0 } file ? file : "B"
            : d.Texte("TypeRcs") switch
            {
                "A1" or "A2" => "A", "B1" or "B2" => "B", "C1" or "C2" => "C", "D1" or "D2" => "D", "I1" or "I2" => "F", "AC" => "AC",
                _ => throw new InvalidDataException("Statut du débiteur non traité.")
            };
        return Immatriculation(numero, registre, Mots(ville), statut);
    }

    /// <summary>GenererInscriptionRM : un artisan.</summary>
    private static XElement InscriptionRm(Ligne d)
    {
        var departement = d.Texte("DepartementRm");
        if (departement.Length == 3 && departement is not ("971" or "972" or "973" or "974" or "975" or "976" or "986" or "987" or "989") || departement.Length is not (2 or 3))
            throw new InvalidDataException("Registre des métiers : le département de l'inscription manque ou n'est pas un département.");
        return new("inscriptionRM", Champ("numeroIdentificationRM", Siren(d.Texte("Siren")) ?? throw new InvalidDataException("Registre des métiers : SIREN du débiteur manquant ou incomplet.")),
            Champ("codeRM", "RM"), Champ("numeroDepartement", departement));
    }

    private static string MentionEi(string nom) => nom.Contains(" EI ", StringComparison.Ordinal) || nom.Contains("(EI)", StringComparison.Ordinal) || nom.StartsWith("EI ", StringComparison.Ordinal)
        || nom.EndsWith(" EI", StringComparison.Ordinal) ? nom : nom + " (EI)";

    /// <summary>AmiString.SansAccents (AmiString.cs:487), puis les majuscules.</summary>
    private static string SansAccents(string texte) => string.Concat(texte.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
        .Normalize(NormalizationForm.FormC).ToUpper(CultureInfo.CurrentCulture);

    /// <summary>GetNomTribunal : le type de tribunal que publie la juridiction extérieure d'une procédure.</summary>
    private static string TribunalExterieur(string nom) => nom.ToLower(CultureInfo.CurrentCulture) switch
    {
        var n when n.Contains("tribunal mixte", StringComparison.Ordinal) => "Greffe du Tribunal Mixte de Commerce",
        var n when n.Contains("tribunal des activités economiques", StringComparison.Ordinal) || n.Contains("tribunal des activités économiques", StringComparison.Ordinal) => "Greffe du Tribunal des Activités Economiques",
        var n when n.Contains("tribunal judiciaire", StringComparison.Ordinal) || n.Contains("tribunal de grande instance", StringComparison.Ordinal) || n.Contains("tribunal d'instance", StringComparison.Ordinal) => "Greffe du Tribunal Judiciaire",
        var n when n.Contains("tribunal de proximit", StringComparison.Ordinal) => "Greffe du Tribunal de Proximité",
        var n when n.Contains("tribunal de premi", StringComparison.Ordinal) => "Greffe du Tribunal de Première Instance",
        _ => "Greffe du Tribunal de Commerce",
    };

    // ------------------------------------------------------------------------------------------------ LES ADRESSES

    private const string Adresse = """
        SELECT a.NumeroVoie, a.ComplementNumero, a.NomVoie, a.SuiteAdresse, a.PreAdresse, a.BoitePostale, a.CodePostal, a.Cedex, a.Localite, a.Pays, p.Libelle AS LibellePays,
            t.LibelleDeveloppe AS Voie, t.Libelle AS Libelle, c.NomMinuscule AS Commune
        FROM rcs.Adresse a LEFT JOIN ref.TypeVoie t ON t.Code=a.TypeVoie
        LEFT JOIN ref.Pays p ON p.Code=a.Pays
        """;

    private static readonly HashSet<string> Minuscules = ["en", "et", "sur", "de", "du", "des", "au", "aux", "le", "la", "les", "un", "une", "qui", "par", "née"], Majuscules = ["scp", "sarl", "sci", "ii", "iv", "ix"];

    /// <summary>clsBODACC.MinusculeAccentueSaufPremiereLettreChaqueMot (RIG_CliSerL_OutilsBodacc\clsBODACC.cls:81) : la majuscule des mots du registre. Celle du judiciaire (AmiString) connait plus
    /// de sigles (« ZAC ») : les deux publient differemment la meme adresse.</summary>
    private static string MotsDuRegistre(string texte)
    {
        const string Signes = "-',.";
        texte = Signes.Aggregate(texte.Trim().ToLower(CultureInfo.CurrentCulture), (t, c) => t.Replace(c.ToString(), $" {c} ", StringComparison.Ordinal));
        texte = string.Join(" ", texte.Split(' ').Select(m => m.Length < 2 || Minuscules.Contains(m) ? m : Majuscules.Contains(m) ? m.ToUpper(CultureInfo.CurrentCulture) : char.ToUpper(m[0], CultureInfo.CurrentCulture) + m[1..]));
        return Signes.Aggregate(texte, (t, c) => t.Replace($" {c} ", c.ToString(), StringComparison.Ordinal)).Trim();
    }

    /// <summary>AdressePourXML et AjouterElementAdresse (modFctBodaccXML.bas:900-955, :1490-1537).</summary>
    private static async Task<XElement?> AdresseDuRegistreAsync(GesteEnCours geste, int? id, string france, CancellationToken ct)
    {
        if (id is null) return null;
        // CommuneMinusculeAccentuee (clsBODACC.cls:227) : la commune du département, sous l'un de ses deux noms.
        var r = await UneAsync(geste, Adresse + """

            OUTER APPLY (SELECT TOP (1) NomMinuscule FROM ref.Commune WHERE CodePostal LIKE LEFT(a.CodePostal,2)+'%' AND (Nom=a.Localite OR NomMajuscule=a.Localite)
                         ORDER BY CASE WHEN CodePostal=a.CodePostal THEN 0 ELSE 1 END,NomMinuscule) AS c
            WHERE a.Id=@id
            """, "Adresse introuvable.", ct, ("@id", id));
        string T(string cle) => Nettoyer(r.Brut(cle));
        var numero = Limite((MotsDuRegistre(T("NumeroVoie")) + " " + T("ComplementNumero").ToLowerInvariant()).Trim(), 10);
        var (type, voie, suite, cp) = (T("Voie"), T("NomVoie"), MotsDuRegistre(T("SuiteAdresse")), Limite(T("CodePostal"), 5));
        var ville = r.Texte("Commune") is { Length: > 0 } commune ? commune : Nettoyer(MotsDuRegistre(T("Localite")));
        if (r.Texte("Cedex") is { Length: > 0 } cedex) ville += " cedex" + (cedex == "." ? "" : " " + cedex);
        if (r.Texte("Pays") is not ("" or "FRA"))
            return new("adresseEtranger", Champ("adresse", string.Join(" ", new[] { numero.Length > 0 ? numero + "," : "", type, voie, suite, cp, ville }.Where(s => s.Length > 0))), Champ("pays", r.Texte("LibellePays")));
        var bp = r.Texte("BoitePostale").Replace("BP", "", StringComparison.OrdinalIgnoreCase).Trim();
        return new(france, ChampBrut("numeroVoie", numero), Champ("typeVoie", type), Champ("nomVoie", voie), Champ("complGeographique", suite), bp.Length > 0 ? Champ("BP", "BP " + Limite(bp, 5)) : null,
            Champ("codePostal", cp), Champ("ville", ville));
    }

    /// <summary>GenererAdresse (GenerationXml.cs) : l'adresse du débiteur, sans cedex en France, d'une seule ligne à l'étranger.</summary>
    private static async Task<XElement> AdresseJudiciaireAsync(GesteEnCours geste, int? id, CancellationToken ct)
    {
        if (id is null) throw new InvalidDataException("Adresse du débiteur manquante.");
        // COMMUNE.GetCommuneMin : le nom sans tiret ni apostrophe, « SAINT » en toutes lettres, dans le département ; une commune périmée en dernier.
        var r = await UneAsync(geste, Adresse + """

            OUTER APPLY (SELECT REPLACE(REPLACE(a.Localite,'-',' '),'''',' ') AS Nom) AS n
            OUTER APPLY (SELECT TOP (1) NomMinuscule FROM ref.Commune
                         WHERE Nom=CASE WHEN n.Nom LIKE 'ST %' THEN 'SAINT '+SUBSTRING(n.Nom,4,200) WHEN n.Nom LIKE 'STE %' THEN 'SAINTE '+SUBSTRING(n.Nom,5,200) ELSE n.Nom END
                           AND CodePostal LIKE LEFT(a.CodePostal,CASE WHEN a.CodePostal LIKE '9[78]%' THEN 3 ELSE 2 END)+'%'
                         ORDER BY CASE WHEN EstPerime=1 THEN 1 ELSE 0 END, Id) AS c
            WHERE a.Id=@id
            """, "Adresse introuvable.", ct, ("@id", id));
        var numero = (r.Texte("NumeroVoie") + " " + r.Texte("ComplementNumero").ToLowerInvariant()).Trim();
        var (type, voie, suite, cp) = (r.Texte("Libelle").ToLowerInvariant(), Mots(r.Texte("NomVoie")), Mots(r.Texte("PreAdresse") + " " + r.Texte("SuiteAdresse")), r.Texte("CodePostal"));
        var ville = r.Texte("Commune") is { Length: > 0 } commune ? commune : Mots(r.Texte("Localite"), true, true);
        var bp = r.Texte("BoitePostale").Replace("BP", "", StringComparison.OrdinalIgnoreCase).Trim();
        if (bp.Length > 0) bp = "BP " + Limite(bp, 5);
        if (r.Texte("Pays") is not ("" or "FRA"))
            return new("adresseEtranger", Champ("adresse", string.Join(" ", new[] { numero, type, voie, suite, bp, cp, ville, r.Texte("Cedex") is { Length: > 0 } cedex ? "cedex " + cedex : "" }.Where(s => s.Length > 0))),
                Champ("pays", r.Texte("LibellePays")));
        return new("adresseFrance", Champ("numeroVoie", numero), Champ("typeVoie", type), Champ("nomVoie", voie), Champ("complGeographique", suite), Champ("BP", bp), Champ("codePostal", cp), Champ("ville", ville));
    }
}
