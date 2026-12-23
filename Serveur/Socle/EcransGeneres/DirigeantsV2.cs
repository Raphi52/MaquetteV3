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
///   - le referentiel : la fonction (FONCTION_DIRIGEANT), la forme juridique (FORME_JURIDIQUE_UTI), l'adresse (rcs.Adresse = ADRESSE_BASE) ;
///   - LE DIRIGEANT PERSONNE MORALE (etape 2RDIR_S1, operation RDPM_1C de RIG v2) saisi en GRILLE (ListeSaisie.cs) : une ligne par personne morale
///     (fonction, denomination, forme, SIREN facultatif, siege) et, dans une seconde grille, son representant permanent au rang de sa ligne
///     (REPRESENTANT_PM rang 1 : 24 des 419 dirigeants personnes morales des B1_C validees de RIG_DEV depuis 2025 en ont un) ; son ecriture
///     (DIRIGEANT au siege, personne morale, sans SIREN -- 0 des 419 ; DIRIGEANT_PM : denomination, forme, SIREN -- 411 des 419 ; REPRESENTANT_PM)
///     et sa phrase BODACC (ULT_GERBODIMR.cls, BodaccDirigeantPM :2536-2583 pour une modification, PublierRepresentantPM :3302-3352).
/// Schemas : BaseDeDonnées\RigDatabase\dbo\Tables\DIRIGEANT.sql, DIRIGEANT_PM.sql, REPRESENTANT_PM.sql.
/// </summary>
internal static class DirigeantsV2
{
    /// <summary>Un dirigeant personne morale saisi : sa fonction (code de RIG v2), sa denomination, sa forme (code), son SIREN, son siege ; son
    /// representant permanent, facultatif.</summary>
    internal sealed record DirigeantPm(string Fonction, string Denomination, string Forme, string? Siren, string Voie, string CodePostal, string Commune,
                                       Representant? Representant, int? Rang = null, string? Greffe = null);

    /// <summary>Le rang, facultatif, d'un dirigeant personne morale parmi tous les dirigeants (DRGNT_NUM_ORDRE) ; vide : après les personnes physiques.</summary>
    internal const string ColonneRang = "Rang";

    /// <summary>Le greffe, facultatif, qui immatricule la personne morale (DRGPM_CODE_GREFFE, son code).</summary>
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
    /// DIRIGEANT (au siege de la personne morale, rang <paramref name="ordre"/>, numero Infogreffe <paramref name="infogreffe"/>, code CFE
    /// <paramref name="modifCfe"/> : N nouveau, T transfere ; entree et effet a <paramref name="effet"/> pour une modification), sa DIRIGEANT_PM et son
    /// REPRESENTANT_PM (rang 1). Rend l'id du DIRIGEANT.
    /// </summary>
    internal static async Task<int> EcrirePmAsync(GesteEnCours geste, DirigeantPm pm, int idDossier, int idAction, int ordre, int infogreffe, string modifCfe,
                                                  DateTime? effet, CancellationToken ct)
    {
        var colDir = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT", ct);
        var siege = await AdresseAsync(geste, "", "", pm.Voie, "", pm.CodePostal, pm.Commune, ct);
        var idDirigeant = await InsererAsync(geste, "v2.DIRIGEANT", "DRGNT_ID_DRGNT", Present(colDir, new Dictionary<string, object?>
        {
            ["DRGNT_ID_ADRBS"] = siege, ["DRGNT_ID_DSRCS"] = idDossier, ["DRGNT_ID_ACTRC"] = idAction, ["DRGNT_NUM_ORDRE"] = ordre,
            ["DRGNT_ORGANE_COLLEGIAL"] = false, ["DRGNT_FONCTION_DIRIGEANT"] = pm.Fonction, ["DRGNT_PERSONNE_PHYSIQUE"] = false,
            ["DRGNT_SUPPRIME"] = false, ["DRGNT_PAS_SUR_MINITEL"] = false, ["DRGNT_ETAT_INFO"] = "1",
            ["DRGNT_MODIF_DIRIGEANT_CFE"] = modifCfe, ["DRGNT_NUM_INFOGREFFE"] = infogreffe, ["DRGNT_ADRESSE_OCCULTEE"] = false,
            ["DRGNT_DATE_ENTREE"] = effet, ["DRGNT_DATE_EFFET_MODIF"] = effet,
        }.Where(v => effet is not null || v.Key is not ("DRGNT_DATE_ENTREE" or "DRGNT_DATE_EFFET_MODIF")).ToDictionary(v => v.Key, v => v.Value)), ct);
        var idDirigeantPm = await InsererAsync(geste, "v2.DIRIGEANT_PM", "DRGPM_ID_DRGPM", Present(await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PM", ct),
            new Dictionary<string, object?>
            {
                ["DRGPM_ID_DRGNT"] = idDirigeant, ["DRGPM_DENOMINATION_USAGE"] = pm.Denomination, ["DRGPM_FORME_JURIDIQUE_UTI"] = pm.Forme,
                ["DRGPM_NUM_SIREN"] = pm.Siren, ["DRGPM_CODE_GREFFE"] = pm.Greffe, ["DRGPM_ETAT_INFO"] = "1",
            }), ct);
        if (pm.Representant is { } rp)
        {
            var domicile = await AdresseAsync(geste, "", "", rp.DomVoie, "", rp.DomCp, rp.DomCommune, ct);
            // RPPM_ADRESSE_OCCULTEE et RPPM_PAS_SUR_MINITEL sont NOT NULL sans defaut dans la base de dev (mesure le 09/12/2026 : « Cannot insert the
            // value NULL into column 'RPPM_ADRESSE_OCCULTEE' ») ; RIG v2 les pose a faux, comme pour le dirigeant (REPRESENTANT_PM.sql:18).
            await InsererAsync(geste, "v2.REPRESENTANT_PM", "RPPM_ID_RPPM", Present(await EditionsV2.ColonnesAsync(geste, "v2.REPRESENTANT_PM", ct),
                new Dictionary<string, object?>
                {
                    ["RPPM_ID_DRGPM"] = idDirigeantPm, ["RPPM_ID_ADRBS"] = domicile, ["RPPM_CIVILITE"] = rp.Civilite, ["RPPM_PATRONYME"] = rp.Nom,
                    ["RPPM_NOM_USAGE"] = rp.Nom, ["RPPM_PRENOMS_ETAT_CIVIL"] = rp.Prenoms, ["RPPM_NATIONALITE"] = rp.Nationalite,
                    ["RPPM_DATE_NAISSANCE"] = rp.Naissance, ["RPPM_LIEU_NAISSANCE"] = rp.Lieu, ["RPPM_NUM_ORDRE"] = 1, ["RPPM_SUPPRIME"] = false,
                    ["RPPM_ADRESSE_OCCULTEE"] = false, ["RPPM_PAS_SUR_MINITEL"] = false,
                }), ct);
        }
        return idDirigeant;
    }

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

    /// <summary>La fonction de dirigeant de RIG v2 : son libelle developpe (R_FONCTIONDI_DEVELOPPE_EDIT, celui de la phrase BODACC), sinon son
    /// libelle d'ecran, sinon son code ; null si elle n'existe pas.</summary>
    internal static async Task<string?> FonctionAsync(GesteEnCours geste, string fonction, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.FONCTION_DIRIGEANT", ct)) return fonction;
        var developpe = await DemandeClotureeV2.ColonneAsync(geste, "v2.FONCTION_DIRIGEANT", "R_FONCTIONDI_DEVELOPPE_EDIT", ct);
        var ecran = await DemandeClotureeV2.ColonneAsync(geste, "v2.FONCTION_DIRIGEANT", "R_FONCTIONDI_LIBELLE_ECRAN", ct);
        await using var r = await geste.LireAsync($"""
            SELECT COALESCE({(developpe ? "NULLIF(RTRIM(R_FONCTIONDI_DEVELOPPE_EDIT), ''), " : "")}{(ecran ? "NULLIF(RTRIM(R_FONCTIONDI_LIBELLE_ECRAN), ''), " : "")}R_FONCTIONDI_VALEUR)
            FROM v2.FONCTION_DIRIGEANT WHERE R_FONCTIONDI_VALEUR = @f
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
