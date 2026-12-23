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
                                       Representant? Representant, int? Rang = null, string? Greffe = null);

    /// <summary>Le rang, facultatif, d'un dirigeant personne morale parmi tous les dirigeants (rcs.Dirigeant.Ordre) ; vide : après les personnes physiques.</summary>
    internal const string ColonneRang = "Rang";

    /// <summary>Le greffe, facultatif, qui immatricule la personne morale (rcs.Dirigeant.CodeGreffe, son code).</summary>
    internal const string ColonneGreffePm = "Greffe";

    /// <summary>Le representant permanent d'un dirigeant personne morale (REPRESENTANT_PM : son identite et son domicile).</summary>
    internal sealed record Representant(string Civilite, string Nom, string Prenoms, DateTime Naissance, string Lieu, string Nationalite,
                                        string DomVoie, string DomCp, string DomCommune);

    /// <summary>Les colonnes des deux grilles, au mot pres des descripteurs (Pont/EcransGeneres/Formalites.cs).</summary>
    internal const string ColonneFonction = "Fonction", ColonneDenomination = "Dénomination", ColonneForme = "Forme juridique", ColonneSiren = "SIREN",
                          ColonneSiegeVoie = "Siège — voie", ColonneSiegeCp = "Siège — code postal", ColonneSiegeCommune = "Siège — commune",
                          ColonnePm = "Dirigeant personne morale n°", ColonneCivilite = "Civilité", ColonneNom = "Nom", ColonnePrenoms = "Prénoms",
                          ColonneNaissance = "Date de naissance", ColonneLieu = "Lieu de naissance", ColonneNationalite = "Nationalité",
                          ColonneDomVoie = "Domicile — voie", ColonneDomCp = "Domicile — code postal", ColonneDomCommune = "Domicile — commune";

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
            var manquants = ColonnesPm.Where(c => c != ColonneSiren && l[c].Length == 0).ToList();
            if (manquants.Count > 0) { Rouge(Manquent(manquants)); continue; }
            var refusee = false;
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
            if (!CodePostalFrancais(l[ColonneSiegeCp]))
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
            if (refusee) continue;
            rangs[l.Rang] = lus.Count;
            lus.Add(new DirigeantPm(l[ColonneFonction].ToUpperInvariant(), l[ColonneDenomination], l[ColonneForme].ToUpperInvariant(), siren.Length > 0 ? siren : null,
                l[ColonneSiegeVoie], l[ColonneSiegeCp], l[ColonneSiegeCommune], null, rang, l[ColonneGreffePm] is { Length: > 0 } greffe ? greffe : null));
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
            ["IdAdresse"] = await AdresseAsync(geste, "", "", pm.Voie, "", pm.CodePostal, pm.Commune, ct), ["IdDossier"] = idDossier, ["IdAction"] = idAction, ["Ordre"] = ordre,
            ["Fonction"] = pm.Fonction, ["ModificationCfe"] = modifCfe, ["NumeroInfogreffe"] = infogreffe, ["DateEntree"] = effet, ["DateEffetModification"] = effet,
            ["EstAdresseOccultee"] = occultee, ["CodeGreffe"] = pm.Greffe,
        }, ct);
        if (pm.Representant is { } rp)
        {
            var identite = await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Physique, new Dictionary<string, object?>
            {
                ["Civilite"] = rp.Civilite, ["Patronyme"] = rp.Nom, ["NomUsage"] = rp.Nom, ["Prenoms"] = rp.Prenoms, ["Nationalite"] = rp.Nationalite,
                ["DateNaissance"] = rp.Naissance, ["LieuNaissance"] = rp.Lieu,
            }, ct, entreprise: false);
            await geste.InsererAsync("rcs.RepresentantPermanent", "Id", new Dictionary<string, object?>
            {
                ["IdDirigeant"] = idDirigeant, ["IdIdentite"] = identite, ["Ordre"] = 1,
                ["IdAdresse"] = await AdresseAsync(geste, "", "", rp.DomVoie, "", rp.DomCp, rp.DomCommune, ct),
            }, ct);
        }
        return idDirigeant;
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

    /// <summary>Une adresse en France (rcs.Adresse = ADRESSE_BASE) : une adresse identique est reprise, sinon creee (comme
    /// GuichetCommandesWeb.AdresseAsync).</summary>
    internal static async Task<int> AdresseAsync(GesteEnCours geste, string numero, string typeVoie, string voie, string complement, string codePostal,
                                                 string commune, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id FROM rcs.Adresse
            WHERE ISNULL(RTRIM(NumeroVoie), '') = @num AND ISNULL(RTRIM(TypeVoie), '') = @type AND RTRIM(NomVoie) = @voie
                  AND ISNULL(RTRIM(SuiteAdresse), '') = @suite AND RTRIM(CodePostal) = @cp AND RTRIM(Localite) = @ville
            ORDER BY Id DESC
            """, ct, new SqlParameter("@num", numero.Trim()), new SqlParameter("@type", typeVoie.Trim()), new SqlParameter("@voie", voie.Trim()),
            new SqlParameter("@suite", complement.Trim()), new SqlParameter("@cp", codePostal.Trim()), new SqlParameter("@ville", commune.Trim().ToUpperInvariant())))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        return await geste.InsererAsync("rcs.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NumeroVoie"] = NulSiVide(numero), ["TypeVoie"] = NulSiVide(typeVoie), ["NomVoie"] = voie.Trim(), ["SuiteAdresse"] = NulSiVide(complement),
            ["CodePostal"] = codePostal.Trim(), ["Localite"] = commune.Trim().ToUpperInvariant(), ["Pays"] = "FRA",
        }, ct);
    }

    private static string? NulSiVide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Les seules colonnes de <paramref name="valeurs"/> que la table porte (une base de dev peut en avoir moins que RIG_DEV).</summary>
    private static Dictionary<string, object?> Present(HashSet<string> colonnes, Dictionary<string, object?> valeurs)
        => valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);
}
