using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES DIRIGEANTS D'UNE FORMALITE RCS, communs a l'immatriculation (EcrivainImmatriculation.cs : B1_C, B1_T, MB2B1, A1_C, B2) et a la
/// modification (EcrivainModificationRcs.cs : MB1). Lot 56 du plan-0b5d53ce (12/12/2026) : les deux ecrivains portaient chacun une copie, au
/// caractere pres, de FonctionAsync et AdresseAsync ; elles sont ici, avec ce qui servait aux deux sans y etre encore :
///   - le referentiel : la fonction (rcs.FonctionDirigeant), la forme juridique (FORME_JURIDIQUE_UTI), l'adresse (rcs.Adresse = ADRESSE_BASE) ;
///   - LE DIRIGEANT PERSONNE MORALE (etape 2RDIR_S1, operation RDPM_1C de RIG v2) saisi en GRILLE (ListeSaisie.cs) : une ligne par personne morale
///     (fonction, denomination, forme, SIREN facultatif, siege) et, dans une seconde grille, son representant permanent au rang de sa ligne
///     (REPRESENTANT_PM rang 1 : 24 des 419 dirigeants personnes morales des B1_C validees de RIG_DEV depuis 2025 en ont un) ; son ecriture
///     (rcs.Dirigeant au siege ; son identite : denomination, forme, SIREN -- 411 des 419 ; rcs.RepresentantPermanent)
///     et sa phrase BODACC (ULT_GERBODIMR.cls, BodaccDirigeantPM :2536-2583 pour une modification, PublierRepresentantPM :3302-3352).
/// Schemas : BaseDeDonnées\RigDatabase\dbo\Tables\DIRIGEANT.sql, DIRIGEANT_PM.sql, REPRESENTANT_PM.sql.
/// </summary>
internal static class DirigeantsV2
{
    /// <summary>Un dirigeant personne morale saisi : sa fonction (code de RIG v2), sa denomination, sa forme (code), son SIREN, son siege ; son
    /// representant permanent, facultatif.</summary>
    internal sealed record DirigeantPm(string Fonction, string Denomination, string Forme, string? Siren, string Voie, string CodePostal, string Commune,
                                       Representant? Representant, int? Rang = null, string? Greffe = null, string Pays = "FRA",
                                       DateTime? Entree = null, bool Interne = false, bool SansEntree = false, DateTime? Effet = null);

    /// <summary>La date d'entrée, facultative, d'un dirigeant personne morale (rcs.Dirigeant.DateEntree) ; vide : la date d'effet commune.</summary>
    internal const string ColonneEntree = "Date d'entrée";

    /// <summary>Le rang, facultatif, d'un dirigeant personne morale parmi tous les dirigeants (rcs.Dirigeant.Ordre) ; vide : après les personnes physiques.</summary>
    internal const string ColonneRang = "Rang";

    /// <summary>Le greffe, facultatif, qui immatricule la personne morale (rcs.Dirigeant.CodeGreffe, son code).</summary>
    internal const string ColonneGreffePm = "Greffe";

    /// <summary>Le representant permanent d'un dirigeant personne morale (REPRESENTANT_PM : son identite et son domicile).</summary>
    internal sealed record Representant(string Civilite, string Nom, string Prenoms, DateTime Naissance, string Lieu, string Nationalite,
                                        string DomVoie, string DomCp, string DomCommune, string? NomUsage = null, string? Departement = null, string? Pays = null, string DomPays = "FRA");

    /// <summary>Les colonnes des deux grilles, au mot pres des descripteurs (Pont/EcransGeneres/Formalites.cs).</summary>
    internal const string ColonneFonction = "Fonction", ColonneDenomination = "Dénomination", ColonneForme = "Forme juridique", ColonneSiren = "SIREN",
                          ColonneSiegeVoie = "Siège — voie", ColonneSiegeCp = "Siège — code postal", ColonneSiegeCommune = "Siège — commune", ColonneSiegePays = "Siège — pays",
                          ColonnePm = "Dirigeant personne morale n°", ColonneCivilite = "Civilité", ColonneNom = "Nom", ColonnePrenoms = "Prénoms",
                          ColonneNaissance = "Date de naissance", ColonneLieu = "Lieu de naissance", ColonneNationalite = "Nationalité",
                          ColonneDomPays = "Domicile — pays", ColonneDomVoie = "Domicile — voie", ColonneDomCp = "Domicile — code postal", ColonneDomCommune = "Domicile — commune";

    internal static readonly string[] ColonnesPm =
        [ColonneFonction, ColonneDenomination, ColonneForme, ColonneSiren, ColonneSiegeVoie, ColonneSiegeCp, ColonneSiegeCommune];
    internal static readonly string[] ColonnesRepresentants =
        [ColonnePm, ColonneCivilite, ColonneNom, ColonnePrenoms, ColonneNaissance, ColonneLieu, ColonneNationalite, ColonneDomVoie, ColonneDomCp, ColonneDomCommune];

    /// <summary>« « A », « B » sont obligatoires. » : les cellules vides d'une ligne de grille, nommees.</summary>
    internal static string Manquent(IReadOnlyCollection<string> colonnes) =>
        $"{string.Join(", ", colonnes.Select(c => $"« {c} »"))} {(colonnes.Count > 1 ? "sont obligatoires" : "est obligatoire")}.";

    /// <summary>Un code postal francais : cinq chiffres.</summary>
    internal static bool CodePostalFrancais(string cp) => cp.Length == 5 && cp.All(char.IsAsciiDigit);

    /// <summary>
    /// Les dirigeants personnes morales des grilles <paramref name="champPm"/> et <paramref name="champRepresentants"/> de l'etape <paramref name="etape"/>
    /// (leurs valeurs : <paramref name="textePm"/>, <paramref name="texteRepresentants"/>). CONTROLES (chaque ligne fautive met sa grille en rouge, avec
    /// son rang) : la fonction connue de FONCTION_DIRIGEANT, la forme de FORME_JURIDIQUE_UTI, le SIREN s'il est saisi (cle de Luhn, ULT_G1SIR02.cls),
    /// le code postal du siege ; pour le representant : sa personne morale saisie, un seul par personne morale, sa naissance avant le jour, son code
    /// postal. Rend aussi le nombre de lignes saisies, refusees comprises (le rang d'un dirigeant suivant ne bouge pas avec un refus).
    /// </summary>
    internal static async Task<(List<DirigeantPm> Lus, int Saisis)> LirePmAsync(GesteEnCours geste, string etape, string champPm, string textePm,
        string champRepresentants, string texteRepresentants, DateTime jour, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var lignesPm = ListeSaisie.Lire(textePm, etape, champPm, erreurs);
        var lus = new List<DirigeantPm>();
        var rangs = new Dictionary<int, int>();
        foreach (var l in lignesPm)
        {
            void Rouge(string message) => erreurs.Add(IssueGeste.Champ(etape, champPm, $"Ligne {l.Rang} : {message}"));
            var (pays, refusPays) = await PaysAsync(geste, l[ColonneSiegePays], ct);
            var manquants = ColonnesPm.Where(c => c is not (ColonneSiren or ColonneSiegeVoie) /* un siège sans voie existe : 6672841 */ && l[c].Length == 0 && !(c == ColonneSiegeCp && pays != "FRA")).ToList();
            if (manquants.Count > 0) { Rouge(Manquent(manquants)); continue; }
            var refusee = false;
            if (refusPays is not null) { Rouge(refusPays); refusee = true; }
            if (await FonctionAsync(geste, l[ColonneFonction].ToUpperInvariant(), ct) is null)
            {
                Rouge($"la fonction « {l[ColonneFonction]} » n'existe pas dans RIG v2 (FONCTION_DIRIGEANT).");
                refusee = true;
            }
            if (await FormeAsync(geste, l[ColonneForme].ToUpperInvariant(), ct) is null)
            {
                Rouge($"la forme juridique « {l[ColonneForme]} » n'existe pas dans RIG v2 (FORME_JURIDIQUE_UTI) : saisissez son code (AS pour une SAS, RL pour une SARL…).");
                refusee = true;
            }
            var siren = l[ColonneSiren].Replace(" ", "");
            if (siren.Length > 0 && EcrivainImmatriculation.ControleSiren(siren) is { } erreurSiren)
            {
                Rouge(erreurSiren);
                refusee = true;
            }
            if (pays == "FRA" && !CodePostalFrancais(l[ColonneSiegeCp]))
            {
                Rouge($"le code postal du siège « {l[ColonneSiegeCp]} » doit compter cinq chiffres.");
                refusee = true;
            }
            int? rang = null;
            if (l[ColonneRang].Length > 0)
            {
                if (int.TryParse(l[ColonneRang], out var saisi) && saisi > 0) rang = saisi;
                else { Rouge($"le rang « {l[ColonneRang]} » doit être un nombre (1 pour le premier dirigeant)."); refusee = true; }
            }
            DateTime? entree = null;
            if (l["Date d'effet"].Length > 0 && ListeSaisie.Date(l["Date d'effet"]) is null) { Rouge($"« {l["Date d'effet"]} » n'est pas une date d'effet (jj/mm/aaaa)."); refusee = true; }
            if (l[ColonneEntree].Length > 0 && l[ColonneEntree] != "-" && (entree = ListeSaisie.Date(l[ColonneEntree])) is null) { Rouge($"« {l[ColonneEntree]} » n'est pas une date d'entrée (jj/mm/aaaa)."); refusee = true; }
            if (refusee) continue;
            rangs[l.Rang] = lus.Count;
            lus.Add(new DirigeantPm(l[ColonneFonction].ToUpperInvariant(), l[ColonneDenomination], l[ColonneForme].ToUpperInvariant(), siren.Length > 0 ? siren : null,
                l[ColonneSiegeVoie], l[ColonneSiegeCp], l[ColonneSiegeCommune], null, rang, l[ColonneGreffePm] is { Length: > 0 } greffe ? greffe : null, pays, entree, l["Correction interne (oui)"].Equals("oui", StringComparison.OrdinalIgnoreCase), l[ColonneEntree] == "-", ListeSaisie.Date(l["Date d'effet"])));
        }
        foreach (var l in ListeSaisie.Lire(texteRepresentants, etape, champRepresentants, erreurs))
        {
            void Rouge(string message) => erreurs.Add(IssueGeste.Champ(etape, champRepresentants, $"Ligne {l.Rang} : {message}"));
            var manquants = ColonnesRepresentants.Where(c => c != ColonneNationalite && l[c].Length == 0).ToList();
            if (manquants.Count > 0) { Rouge(Manquent(manquants)); continue; }
            if (!int.TryParse(l[ColonnePm], NumberStyles.Integer, CultureInfo.InvariantCulture, out var rangPm) || lignesPm.All(p => p.Rang != rangPm))
            {
                var n = lignesPm.Count;
                Rouge($"aucun dirigeant personne morale n° {l[ColonnePm]} n'est saisi ({n} dirigeant{(n > 1 ? "s" : "")} personne{(n > 1 ? "s" : "")} morale{(n > 1 ? "s" : "")}).");
                continue;
            }
            // Sa personne morale refusee a deja son message en rouge : rien de plus ici.
            if (!rangs.TryGetValue(rangPm, out var i)) continue;
            if (lus[i].Representant is not null)
            {
                Rouge($"le dirigeant personne morale n° {rangPm} a déjà un représentant permanent : RIG v2 n'en inscrit qu'un (REPRESENTANT_PM, rang 1).");
                continue;
            }
            if (ListeSaisie.Date(l[ColonneNaissance]) is not { } naissance || naissance >= jour)
            {
                Rouge($"« {l[ColonneNaissance]} » n'est pas une date de naissance (jj/mm/aaaa) antérieure à la date du jour.");
                continue;
            }
            if (await PersonnesRcs.EtatCivilInconnuAsync(geste, l[ColonneCivilite].ToUpperInvariant(), null, l[ColonneNationalite].ToUpperInvariant(), ct) is { } codeInconnu)
            {
                Rouge(codeInconnu);
                continue;
            }
            if (!CodePostalFrancais(l[ColonneDomCp]))
            {
                Rouge($"le code postal du domicile « {l[ColonneDomCp]} » doit compter cinq chiffres.");
                continue;
            }
            lus[i] = lus[i] with
            {
                Representant = new Representant(l[ColonneCivilite].ToUpperInvariant(), l[ColonneNom].ToUpperInvariant(), l[ColonnePrenoms], naissance, l[ColonneLieu],
                                                l[ColonneNationalite] is { Length: > 0 } nat ? nat.ToUpperInvariant() : "FRA", l[ColonneDomVoie], l[ColonneDomCp], l[ColonneDomCommune]),
            };
        }
        return (lus, lignesPm.Count);
    }

    /// <summary>
    /// Ecrit le dirigeant personne morale <paramref name="pm"/> du dossier <paramref name="idDossier"/> par l'action <paramref name="idAction"/> : le
    /// dirigeant (au siege de la personne morale, rang <paramref name="ordre"/>, numero Infogreffe <paramref name="infogreffe"/>, code CFE
    /// <paramref name="modifCfe"/> : N nouveau, T transfere ; entree et effet a <paramref name="effet"/> pour une modification), sa societe et son
    /// representant permanent (rang 1). Rend l'id du dirigeant.
    /// </summary>
    internal static async Task<int> EcrirePmAsync(GesteEnCours geste, DirigeantPm pm, int idDossier, int idAction, int ordre, int infogreffe, string modifCfe,
                                                  DateTime? effet, CancellationToken ct, bool occultee = false)
    {
        var idDirigeant = await NommerAsync(geste, PersonnesRcs.Morale, new Dictionary<string, object?>
        {
            ["Civilite"] = "PM", ["Denomination"] = pm.Denomination, ["FormeJuridique"] = pm.Forme, ["SirenDeclare"] = pm.Siren,
        }, new Dictionary<string, object?>
        {
            ["IdAdresse"] = await AdresseAsync(geste, "", "", pm.Voie, "", pm.CodePostal, pm.Commune, ct, pm.Pays), ["IdDossier"] = idDossier, ["IdAction"] = idAction, ["Ordre"] = ordre,
            ["Fonction"] = pm.Fonction, ["ModificationCfe"] = modifCfe, ["NumeroInfogreffe"] = infogreffe, ["DateEntree"] = pm.SansEntree ? null : pm.Entree ?? effet, ["DateEffetModification"] = pm.Effet ?? (pm.SansEntree ? null : pm.Entree ?? effet),
            ["EstAdresseOccultee"] = occultee, ["CodeGreffe"] = pm.Greffe,
        }, ct);
        if (pm.Representant is { } rp) await EcrireRepresentantAsync(geste, idDirigeant, rp, null, ct);
        return idDirigeant;
    }

    /// <summary>Le representant permanent <paramref name="rp"/> de la societe dirigeante <paramref name="idDirigeant"/>, a la suite de ceux qui le sont encore ;
    /// <paramref name="modifCfe"/> : « N » quand une modification le fait arriver.</summary>
    internal static async Task EcrireRepresentantAsync(GesteEnCours geste, int idDirigeant, Representant rp, string? modifCfe, CancellationToken ct)
    {
        var identite = await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Physique, new Dictionary<string, object?>
        {
            ["Civilite"] = rp.Civilite, ["Patronyme"] = rp.Nom, ["NomUsage"] = rp.NomUsage ?? rp.Nom, ["Prenoms"] = rp.Prenoms, ["Nationalite"] = rp.Nationalite,
            ["DateNaissance"] = rp.Naissance, ["LieuNaissance"] = rp.Lieu, ["DepartementNaissance"] = rp.Departement, ["PaysNaissance"] = rp.Pays,
        }, ct, entreprise: false);
        int ordre;
        await using (var r = await geste.LireAsync("SELECT ISNULL(MAX(Ordre), 0) + 1 FROM rcs.RepresentantPermanent WHERE IdDirigeant = @d AND EstSupprime = 0", ct, new SqlParameter("@d", idDirigeant)))
            ordre = await r.ReadAsync(ct) ? r.GetInt32(0) : 1;
        await geste.InsererAsync("rcs.RepresentantPermanent", "Id", new Dictionary<string, object?>
        {
            ["IdDirigeant"] = idDirigeant, ["IdIdentite"] = identite, ["Ordre"] = ordre, ["ModificationCfe"] = modifCfe,
            ["IdAdresse"] = await AdresseAsync(geste, "", "", rp.DomVoie, "", rp.DomCp, rp.DomCommune, ct, rp.DomPays),
        }, ct);
    }

    /// <summary>Un dirigeant entre en fonction : qui il est (<paramref name="identite"/>, les colonnes de rcs.Identite), et la fonction qu'il exerce dans le dossier
    /// (<paramref name="fonction"/>, celles de rcs.Dirigeant). Rend le numero du dirigeant.</summary>
    internal static async Task<int> NommerAsync(GesteEnCours geste, string nature, Dictionary<string, object?> identite, Dictionary<string, object?> fonction, CancellationToken ct)
        => await geste.InsererAsync("rcs.Dirigeant", "Id", new Dictionary<string, object?>(fonction)
        {
            ["IdIdentite"] = await PersonnesRcs.CreerAsync(geste, nature, identite, ct, entreprise: false),
        }, ct);

    /// <summary>L'identite du dirigeant <paramref name="idDirigeant"/> : un beneficiaire effectif qui est ce dirigeant porte la meme.</summary>
    internal static async Task<int> IdentiteDirigeantAsync(GesteEnCours geste, int idDirigeant, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT IdIdentite FROM rcs.Dirigeant WHERE Id = @id", ct, new SqlParameter("@id", idDirigeant));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : throw new InvalidOperationException($"rcs.Dirigeant {idDirigeant.ToString(CultureInfo.InvariantCulture)} introuvable.");
    }

    /// <summary>L'etat civil d'un dirigeant personne physique saisi (RDPP_1C), en colonnes de rcs.Identite ; le nom d'usage vide est le patronyme, comme dans RIG v2.</summary>
    internal static Dictionary<string, object?> EtatCivil(string civilite, string nom, string prenoms, string? usage, DateTime naissance, string lieu, string? departement,
                                                          string? pays, string? nationalite, EcrivainImmatriculation.PieceIdentite? piece) => new()
    {
        ["Civilite"] = civilite, ["Patronyme"] = nom, ["Prenoms"] = prenoms, ["NomUsage"] = usage ?? nom, ["Prenom"] = prenoms.Split(' ')[0], ["DateNaissance"] = naissance,
        ["LieuNaissance"] = lieu, ["DepartementNaissance"] = departement, ["PaysNaissance"] = pays, ["Nationalite"] = nationalite,
        ["TypePieceIdentite"] = piece?.Type, ["DatePieceIdentite"] = piece?.Date, ["NumeroPieceIdentite"] = piece?.Numero,
    };

    /// <summary>Le representant permanent mis en forme pour le BODACC (PublierRepresentantPM, ULT_GERBODIMR.cls:3302-3352) : « PATRONYME Prénoms nom
    /// d'usage : X » ; le nom d'usage est le patronyme (RPPM_NOM_USAGE, ecrit ci-dessus). Null sans representant.</summary>
    internal static string? TexteRepresentant(DirigeantPm pm) => pm.Representant is { } r ? $"{r.Nom} {r.Prenoms} nom d'usage : {r.Nom}" : null;

    /// <summary>La phrase BODACC d'un dirigeant personne morale NOMME PAR UNE MODIFICATION (BodaccDirigeantPM, ULT_GERBODIMR.cls:2559-2563, type
    /// gcstrMODDIR_Nouveau) : « <forme simplifiée> <dénomination> devient <fonction développée> représenté(e) par <représentant> », majuscule
    /// initiale et point final (:2577-2580). Celle d'une immatriculation est BodaccV2.PhraseDirigeantPm (PublierDirigeantPM).</summary>
    internal static string PhraseNouveauPm(string formeSimplifiee, string denomination, string fonctionDeveloppee, string? representant)
    {
        var texte = string.Join(" ", new[] { formeSimplifiee, denomination, "devient", fonctionDeveloppee }.Where(t => t.Trim().Length > 0).Select(t => t.Trim()));
        if (!string.IsNullOrWhiteSpace(representant)) texte = $"{texte} représenté(e) par {representant.Trim()}";
        return char.ToUpper(texte[0], CultureInfo.GetCultureInfo("fr-FR")) + texte[1..] + ".";
    }

    // ------------------------------------------------------------------ LE REFERENTIEL ET L'ADRESSE

    /// <summary>La forme juridique simplifiee de RIG v2 (LibelleEdition : « SAS », celle des phrases BODACC), sinon le code.</summary>
    internal static async Task<string> FormeSimplifieeAsync(GesteEnCours geste, string forme, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "ref.FormeJuridique", ct)) return forme;
        if (!await DemandeClotureeV2.ColonneAsync(geste, "ref.FormeJuridique", "LibelleEdition", ct)) return forme;
        await using var r = await geste.LireAsync("SELECT LibelleEdition FROM ref.FormeJuridique WHERE Code = @f", ct,
            new SqlParameter("@f", forme));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0).Trim() is { Length: > 0 } simplifie ? simplifie : forme;
    }

    /// <summary>La forme juridique <paramref name="forme"/> de FORME_JURIDIQUE_UTI : vrai si elle exige un capital (AVerificationCapital,
    /// ULT_VERIFCAPS.cls:52-55), faux sinon ; null si elle n'existe pas. Une base sans la table (un banc) admet toute forme, sans exiger de capital.</summary>
    internal static async Task<bool?> FormeAsync(GesteEnCours geste, string forme, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "ref.FormeJuridique", ct)) return false;
        var verif = await DemandeClotureeV2.ColonneAsync(geste, "ref.FormeJuridique", "AVerificationCapital", ct);
        await using var r = await geste.LireAsync($"""
            SELECT {(verif ? "CONVERT(bit, ISNULL(AVerificationCapital, 0))" : "CONVERT(bit, 0)")} FROM ref.FormeJuridique WHERE Code = @f
            """, ct, new SqlParameter("@f", forme));
        return await r.ReadAsync(ct) ? r.GetBoolean(0) : null;
    }

    /// <summary>La fonction de dirigeant (rcs.FonctionDirigeant) : son libelle developpe (celui de la phrase BODACC), sinon son
    /// libelle d'ecran, sinon son code ; null si elle n'existe pas.</summary>
    internal static async Task<string?> FonctionAsync(GesteEnCours geste, string fonction, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), NULLIF(RTRIM(Libelle), ''), Code) FROM rcs.FonctionDirigeant WHERE Code = @f
            """, ct, new SqlParameter("@f", fonction));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : null;
    }

    /// <summary>Le code du pays saisi (PAYS de RIG v2 : son code ISO « ITA », ou son libelle « Italie ») ; vide : la France. Refuse un pays inconnu.</summary>
    internal static async Task<(string Code, string? Refus)> PaysAsync(GesteEnCours geste, string saisi, CancellationToken ct)
    {
        var pays = saisi.Trim();
        if (pays.Length == 0) return ("FRA", null);
        if (!await DemandeClotureeV2.ColonneAsync(geste, "ref.Pays", "Libelle", ct)) return (pays.ToUpperInvariant(), null);
        await using var r = await geste.LireAsync("SELECT TOP (1) RTRIM(Code) FROM ref.Pays WHERE Code = @p OR Libelle = @p ORDER BY CASE WHEN Code = @p THEN 0 ELSE 1 END", ct, new SqlParameter("@p", pays));
        return await r.ReadAsync(ct) ? (r.GetString(0), null) : ("FRA", $"le pays « {pays} » n'existe pas dans RIG v2 (PAYS) : son code (ITA) ou son nom (Italie) ; vide pour la France.");
    }

    /// <summary>Une adresse (rcs.Adresse = ADRESSE_BASE), en France sauf <paramref name="pays"/> : une adresse identique est reprise, sinon creee (comme
    /// GuichetCommandesWeb.AdresseAsync).</summary>
    internal static async Task<int> AdresseAsync(GesteEnCours geste, string numero, string typeVoie, string voie, string complement, string codePostal,
                                                 string commune, CancellationToken ct, string pays = "FRA", string avant = "")
    {
        // « 16 bis » : RIG v2 garde le numéro et son complément à part (ADRBS_NUM_VOIE, ADRBS_COMPLEMENT_NO), toujours des lettres ; « 5-7 » et « 5/7 » restent un numéro (6987197).
        var (chiffres, bis) = System.Text.RegularExpressions.Regex.Match(numero.Trim(), @"^(\d+)\s*(\p{L}{1,7})$") is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value.Trim()) : (numero.Trim(), "");
        // « GRENOBLE CEDEX 1 » : la localité, et le cedex dans sa colonne (« . » : un cedex sans numéro).
        var cedex = "";
        if (System.Text.RegularExpressions.Regex.Match(commune.Trim(), @"^(.+?)\s+CEDEX(?:\s+(\S{1,5}))?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } c) (commune, cedex) = (c.Groups[1].Value, c.Groups[2].Success ? c.Groups[2].Value : ".");
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.Adresse", ct);
        string Vaut(string colonne, string parametre) => colonnes.Contains(colonne) ? $" AND ISNULL(RTRIM({colonne}), '') = {parametre}" : "";
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) Id FROM rcs.Adresse
            WHERE ISNULL(RTRIM(NumeroVoie), '') = @num{Vaut("ComplementNumero", "@bis")} AND ISNULL(RTRIM(TypeVoie), '') = @type AND RTRIM(NomVoie) = @voie
                  AND ISNULL(RTRIM(SuiteAdresse), '') = @suite AND ISNULL(RTRIM(CodePostal), '') = @cp AND RTRIM(Localite) = @ville
                  AND ISNULL(NULLIF(RTRIM(Pays), ''), 'FRA') = @pays{Vaut("Cedex", "@cedex")}{Vaut("BoitePostale", "''")}{Vaut("PreAdresse", "@avant")}
            ORDER BY Id DESC
            """, ct, new SqlParameter("@num", chiffres), new SqlParameter("@bis", bis), new SqlParameter("@type", typeVoie.Trim()), new SqlParameter("@voie", voie.Trim()),
            new SqlParameter("@suite", complement.Trim()), new SqlParameter("@cp", codePostal.Trim()), new SqlParameter("@ville", commune.Trim().ToUpperInvariant()), new SqlParameter("@pays", pays), new SqlParameter("@cedex", cedex), new SqlParameter("@avant", avant.Trim())))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        return await geste.InsererAsync("rcs.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NumeroVoie"] = NulSiVide(chiffres), ["ComplementNumero"] = NulSiVide(bis), ["TypeVoie"] = NulSiVide(typeVoie), ["NomVoie"] = voie.Trim(), ["SuiteAdresse"] = NulSiVide(complement),
            ["CodePostal"] = NulSiVide(codePostal), ["Localite"] = commune.Trim().ToUpperInvariant(), ["Cedex"] = NulSiVide(cedex), ["PreAdresse"] = NulSiVide(avant), ["Pays"] = pays,
        }.Where(v => v.Value is not null || colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }

    private static string? NulSiVide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Les seules colonnes de <paramref name="valeurs"/> que la table porte (une base de dev peut en avoir moins que RIG_DEV).</summary>
    private static Dictionary<string, object?> Present(HashSet<string> colonnes, Dictionary<string, object?> valeurs)
        => valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);
}
