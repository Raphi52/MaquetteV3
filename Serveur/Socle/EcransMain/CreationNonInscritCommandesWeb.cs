using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Commandes web » : CRÉER LE NON-INSCRIT d'une commande que rien ne rattache (« Aucun débiteur trouvé »), déclenché par l'agent après
/// confirmation -- l'automate ne crée rien. Joué par la route POST RoutesTraitementCommandesWeb.CreerNonInscrit (ModuleCommandesWeb.cs) dans la
/// transaction et le journal des gestes du socle (EcrivainsEcrans.JouerAsync, sa version pour un écran fait main, comme EcritureCommandesWeb.cs) :
/// mêmes gardes d'écriture. Lot 2 du plan « Commandes web : encart « Que faire ? » épuré et création du non-inscrit » (plan-0bad6f9f,
/// 18/12/2026) ; l'adresse lue pour l'écran et la confirmation : CommandeWebLue.AdresseEntreprise (LectureCommandesWeb.cs, FluxCommandeWeb).
///
/// SOURCE : NéoRIG (D:\RIG-V3, lu sans y toucher), qui reprend PROC_CNI / OPE_CNI de RIG v2 (Documentation\creation-ni-commande-web.md) :
///   - CE QUE LA COMMANDE APPORTE (FluxNonInscrit, RegleCreationNonInscrit.cs:1-10 ; ActionsNonInscritRapprochement.cs:108-113, :164 ;
///     DetailCommandeWebNode.cs:363-366) : son SIREN (CMDWB_SIREN), sa dénomination (CMDWB_DENOMINATION, sinon nomDenoRequisition du flux,
///     CommandeWebRepository.cs:152) et l'adresse de l'ENTREPRISE de son flux (adresseRequisition, CommandeWebRepository.cs:284, :315-317),
///     JAMAIS la livraison (AdresseEntreprise.cs:3-6) ;
///   - LA RÈGLE (RegleCreationNonInscrit.Preparer, :49-83), dans son ordre et à ses messages au mot près (:32-46) : l'adresse requise (ses
///     trois parties sans blancs de bord, toutes vides = absente), la dénomination requise puis au plus 512 caractères (:30, ENTRP_DESIGNATION),
///     le SIREN facultatif mais de 9 chiffres, espaces ignorés (Siren.EstValide, src\RIG.Domain\Entreprises\Siren.cs:52-60) ; sans SIREN, la
///     personne morale est supposée et signalée (:82) ;
///   - L'ORDRE DU SERVICE (CreerNonInscritService.CreerAsync, :66-155) : 1) un non-inscrit qui porte ce SIREN est REPRIS, rien n'est écrit
///     (:80-92 ; le principal d'abord, puis le plus ancien : CreationNonInscritRepository.cs:52-62) ; 2) un dossier RCS ou une entreprise qui le
///     porte REFUSE (:94-97, SirenDejaConnuAsync :64-71) ; 3) sinon le numéro RGNI de l'année de la date de travail WINS (:27-30, :100-108 ;
///     GENERER_NUMERO), la demande au processus CNI (:115-125, RegleCreationNonInscrit.cs:27) au nom de la dénomination, le non-inscrit
///     (:127-132), la demande close validée (:134-139) ;
///   - L'ÉCRITURE (CreationNonInscritRepository.CreerAsync, :73-111) : le numéro de plus de 11 caractères refusé (:25, :79-82), l'adresse
///     reprise ou créée comme dbo.RigInsertAdresseBaseEx (:84-90, AdresseBaseProcedure.cs : la voie entière dans le nom de voie, le pays
///     France par défaut) -- incomplète, refusée (:87-90) --, puis l'entreprise (:126-134 : son adresse, le SIREN, civilité « PM », la
///     dénomination, état « 1 », pas de fiche sommaire), le non-inscrit (:137-151 : l'entreprise, le numéro, le SIREN, « PM », personne
///     morale, la dénomination, état « 1 », principal, ni au registre des métiers ni secondaire, date de mise à jour = maintenant) et son
///     établissement (:154-168 : ordre 1, adresse « NQ », état « 1 », ni activité idem, ni commercial, ni supprimé, ni premier ouvert en
///     France, ni ambulant, ni en attente de pièce) ;
///   - LES MESSAGES DE L'ÉCRAN au mot près : les refus (RegleCreationNonInscrit.cs:32-46, CreationNonInscritErrors.cs:9-24), et la première
///     phrase des messages de création et de reprise (Libelles.resx:581-589, ActionsNonInscritRapprochement.MessageDeCreation :182-187) -- la
///     seconde (« « Sélectionner le NI » le retient… ») nomme un bouton que la V3 n'a pas : son écran retient seul le non-inscrit, et dit
///     après une création la phrase de NéoRIG qui suit ce bouton (Rapprochement_NonInscritSelectionne, Libelles.resx:590-592).
/// OÙ LA V3 ÉCRIT : la demande, le non-inscrit et l'établissement dans v2.DEMANDE, v2.NON_INSCRIT, v2.ETABLISSEMENT ; ADRESSE_BASE et
/// ENTREPRISE sont, dans la base V3 du greffe, les fiches partagées rec.Adresse et rec.Entreprise (Base\migrations\REC-012_fiches-partagees.sql :
/// pas d'autre table pour elles), que la garde d'écriture du socle admet (EcrivainEcran.cs, ExigerEcritureV2).
/// ÉCARTS ASSUMÉS (nommés) : le numéro RGNI est donné DANS la transaction du geste (DistributeurNumeros, NUM-001) -- un refus ne le consomme
/// pas, là où NéoRIG le consomme (:20-22) ; l'adresse incomplète se refuse AVANT toute écriture (la règle de RigInsertAdresseBaseEx : sans ville,
/// ou sans code postal en France), là où NéoRIG la découvre après le numéro : même refus, rien d'écrit dans les deux cas ; la date de travail
/// WINS est celle de v2.DATE_TRAVAIL (active et non automatique, sinon le jour : RegleDatesTravail.Resoudre de NéoRIG), sans la cascade
/// domaine / activité de la catégorie (DatesTravailRepository.cs:23-44), qui ne joue que si la ligne WINS manque ; la demande naît close
/// validée dans le même geste avec son arrivée et sa ligne du rapport (CreationV2.CreerDemandeAvecArriveeAsync, comme EcritureCommandesWeb.cs)
/// là où NéoRIG la crée « Q » puis la clôt « V » dans la même transaction : même état final ; une erreur de la base n'est pas changée en
/// « Le non-inscrit n'a pas pu être créé. Réessayez. » (CreerNonInscritService.cs:149-154) : le socle annule le geste et la route rend 500,
/// comme tout geste de la V3.
/// NON REPRIS (nommés, comme NéoRIG) : l'indexation des mots directeurs du non-inscrit (décision NéoRIG du 18/11/2026, Task 1941) ; le lien
/// DOSSIER_DEMANDE entre la demande et le non-inscrit (point ouvert 4 du document) ; le type de non-inscrit (le flux n'en porte pas).
/// TRACE : famille « dossier », « a cree » le non-inscrit ; une reprise, « a ouvert » (le journal des gestes dit ce que l'agent a fait, aucune
/// donnée n'est écrite).
/// </summary>
public static class CreationNonInscritCommandesWeb
{
    /// <summary>Le processus de la demande de création (PROC_CNI de RIG v2 ; RegleCreationNonInscrit.CodeProcessus). Jamais affiché.</summary>
    public const string Processus = "CNI";

    /// <summary>La série des numéros de non-inscrit (NMMTR_TYPE_METIER de GENERER_NUMERO ; CreerNonInscritService.TypeNumeroNonInscrit).</summary>
    public const string Serie = "RGNI";

    /// <summary>Le code de la date de travail du processus CNI (MetierCodeDateTravail de PROC_CNI.cs:19).</summary>
    public const string DateTravail = "WINS";

    /// <summary>La longueur de ENTRP_DESIGNATION, qui reçoit la dénomination (RegleCreationNonInscrit.LongueurMaxDenomination).</summary>
    public const int LongueurMaxDenomination = 512;

    /// <summary>NINSC_NUM_NON_INSCRIT, varchar(11) (CreationNonInscritRepository.LongueurMaxNumero).</summary>
    public const int LongueurMaxNumero = 11;

    // Les refus de NéoRIG, au mot près (RegleCreationNonInscrit.cs:32-46, CreationNonInscritErrors.cs:9-20). AdresseRequise, l'écran la dit
    // aussi (Pont/EcranCommandesWebPropositions.cs, MotifCreation) : elle vit dans le contrat commun (NonInscritCree).
    public const string AdresseRequise = NonInscritCree.AdresseRequise;
    public const string DenominationRequise = "La commande ne porte pas de dénomination : le non-inscrit ne peut pas être créé.";
    public static readonly string DenominationTropLongue = $"La dénomination dépasse {LongueurMaxDenomination} caractères.";
    public const string SirenInvalide = "Le SIREN de la commande doit comporter 9 chiffres.";
    public const string SirenDejaConnu =
        "Ce SIREN est déjà celui d'un dossier RCS ou d'une entreprise du greffe, sans non-inscrit : le non-inscrit n'est pas créé.";
    public const string AdresseRefusee = "L'adresse de l'entreprise est incomplète (ville ou code postal manquant) : le non-inscrit n'est pas créé.";
    public const string NumeroTropLong = "Le numéro de non-inscrit généré dépasse la longueur acceptée par le greffe.";

    // Ce que la route rend après le geste : la première phrase des messages de NéoRIG, au mot près (Libelles.resx:581-589). L'écran dit les
    // mêmes, la création suivie de la phrase qui la retient (Pont/EcranCommandesWebPropositions.cs, MessageCreation) : elles vivent dans le
    // contrat commun (NonInscritCree), sans copie.
    public const string Cree = NonInscritCree.MessageCree;
    public const string PersonneMoraleSupposee = NonInscritCree.PersonneMoraleSupposeeAVerifier;
    public const string Repris = NonInscritCree.MessageRepris;

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Creer];

    /// <summary>Ce que le flux d'une commande apporte à la création (FluxNonInscrit de NéoRIG).</summary>
    public sealed record FluxNonInscrit(string? Siren, string? Denomination, AdresseEntreprise? Adresse);

    /// <summary>Le non-inscrit à créer, tel que la règle le décide (NouveauNonInscrit de NéoRIG) : le SIREN normalisé (9 chiffres) ou null, la
    /// dénomination et l'adresse sans blancs de bord, la personne morale supposée faute de SIREN.</summary>
    public sealed record NouveauNonInscrit(string? Siren, string Denomination, AdresseEntreprise Adresse, bool PersonneMoraleSupposee);

    /// <summary>RegleCreationNonInscrit.Preparer (:49-83) : le non-inscrit à créer, ou le refus et son message. Ne lit rien.</summary>
    public static (NouveauNonInscrit? Nouveau, string? Refus) Preparer(FluxNonInscrit flux)
    {
        ArgumentNullException.ThrowIfNull(flux);
        var adresse = flux.Adresse is null ? null : new AdresseEntreprise(Nettoyer(flux.Adresse.Voie), Nettoyer(flux.Adresse.CodePostal),
                                                                           Nettoyer(flux.Adresse.Ville));
        if (adresse is null || adresse.EstVide) return (null, AdresseRequise);
        var denomination = flux.Denomination?.Trim() ?? "";
        if (denomination.Length == 0) return (null, DenominationRequise);
        if (denomination.Length > LongueurMaxDenomination) return (null, DenominationTropLongue);
        string? siren = null;
        if (!string.IsNullOrWhiteSpace(flux.Siren))
        {
            // Siren.EstValide (Siren.cs:52-60) : 9 chiffres ASCII, espaces ignorés.
            var chiffres = flux.Siren.Replace(" ", "", StringComparison.Ordinal);
            if (chiffres.Length != 9 || !chiffres.All(char.IsAsciiDigit)) return (null, SirenInvalide);
            siren = chiffres;
        }
        return (new NouveauNonInscrit(siren, denomination, adresse, PersonneMoraleSupposee: siren is null), null);
    }

    private static string? Nettoyer(string? valeur) => string.IsNullOrWhiteSpace(valeur) ? null : valeur.Trim();

    /// <summary>
    /// Crée le non-inscrit de la commande Ids[0], ou reprend celui qui porte déjà son SIREN (CreerNonInscritService.CreerAsync) ; rend
    /// NonInscritCree dans les Ids (NonInscritCree.EnIds), ou le refus de NéoRIG.
    /// </summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!int.TryParse(geste.Demande.Ids.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var commande))
            return IssueGeste.Refuser(EcritureCommandesWeb.Introuvable);
        var colonneFlux = (await EditionsV2.ColonnesAsync(geste, "v2.COMMANDE_WEB", ct)).Contains("CMDWB_FLUX");
        FluxNonInscrit flux;
        await using (var r = await geste.LireAsync($"""
            SELECT CMDWB_SIREN, CMDWB_DENOMINATION, {(colonneFlux ? "CMDWB_FLUX" : "CAST(NULL AS varbinary(max)) AS CMDWB_FLUX")}
            FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = @id
            """, ct, new SqlParameter("@id", commande)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(EcritureCommandesWeb.Introuvable);
            var lu = FluxCommandeWeb.Lire(r["CMDWB_FLUX"] as byte[]);
            var denomination = FormeLigne.Texte(r, "CMDWB_DENOMINATION").Trim();
            flux = new FluxNonInscrit(FormeLigne.Texte(r, "CMDWB_SIREN"), denomination.Length > 0 ? denomination : lu.Denomination, lu.AdresseEntreprise);
        }

        // 0. La règle, sans base (CreerNonInscritService.cs:72-76).
        var (nouveau, refus) = Preparer(flux);
        if (nouveau is null) return IssueGeste.Refuser(refus!);
        var idCommande = commande.ToString(CultureInfo.InvariantCulture);

        if (nouveau.Siren is { } siren)
        {
            // 1. Un non-inscrit porte ce SIREN : il est REPRIS, rien n'est écrit -- le principal d'abord, puis le plus ancien
            // (CreationNonInscritRepository.cs:52-62). Il se cherche avant les dossiers : son entreprise porte aussi ce SIREN.
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) NINSC_ID_NINSC, ISNULL(NINSC_NUM_NON_INSCRIT, '') AS Numero FROM v2.NON_INSCRIT
                WHERE NINSC_NUM_SIREN = @siren ORDER BY NINSC_PRINCIPAL DESC, NINSC_ID_NINSC
                """, ct, new SqlParameter("@siren", siren)))
                if (await r.ReadAsync(ct))
                {
                    var existant = new NonInscritCree(Convert.ToInt32(r["NINSC_ID_NINSC"], CultureInfo.InvariantCulture),
                                                      FormeLigne.Texte(r, "Numero").Trim(), Repris: true, PersonneMoraleSupposee: false);
                    return IssueGeste.Ecrit(Repris, existant.EnIds(),
                        new TraceGeste("dossier", $"le non-inscrit {existant.Numero}", existant.Id.ToString(CultureInfo.InvariantCulture), "a ouvert",
                            null, new { Repris = true, Siren = siren, Commande = idCommande }));
                }

            // 2. Un dossier RCS ou une entreprise le porte, sans non-inscrit : refusé (SirenDejaConnuAsync, :64-71).
            await using (var r = await geste.LireAsync("""
                SELECT CASE WHEN EXISTS (SELECT 1 FROM rec.DossierRcs WHERE Siren = @siren) OR EXISTS (SELECT 1 FROM rec.Entreprise WHERE Siren = @siren)
                            THEN 1 ELSE 0 END
                """, ct, new SqlParameter("@siren", siren)))
                if (await r.ReadAsync(ct) && r.GetInt32(0) == 1) return IssueGeste.Refuser(SirenDejaConnu);
        }

        // 3. L'adresse que RigInsertAdresseBaseEx refuserait (sans ville, sans code postal en France) : refusée avant toute écriture
        // (CreationNonInscritRepository.cs:87-90). Ses longueurs : celles des paramètres de la procédure (AdresseBaseProcedure.cs:35-36).
        var (voie, codePostal, ville) = (Couper(nouveau.Adresse.Voie, 70), Couper(nouveau.Adresse.CodePostal, 10), Couper(nouveau.Adresse.Ville, 70));
        if (codePostal is null || ville is null) return IssueGeste.Refuser(AdresseRefusee);

        // 4. Le numéro RGNI de l'année de la date de travail WINS (CreerNonInscritService.cs:100-108).
        var annee = (await DateTravailAsync(geste, ct)).Year;
        var (numero, refusNumero) = await CreationV2.NumeroAsync(geste, Serie, annee, ct);
        if (numero is null) return IssueGeste.Refuser(refusNumero!);
        if (numero.Length > LongueurMaxNumero) return IssueGeste.Refuser(NumeroTropLong);

        // 5. La demande au processus CNI, au nom de la dénomination, close validée avec son arrivée et sa ligne du rapport (:115-139).
        var (demande, refusDemande) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, Processus, "V", ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255) WHERE DMND_ID_DMND = @demande", ct,
            new SqlParameter("@nom", nouveau.Denomination), new SqlParameter("@demande", demande.Id));

        // 6. L'adresse de l'entreprise, reprise ou créée (CreationNonInscritRepository.cs:84-90), puis l'entreprise, le non-inscrit et son
        // établissement (:96-111, :126-168).
        if (await EcrivainNotificationsLc.AdresseBaseAsync(geste, null, null, null, voie, codePostal, ville, null, null, ct) is not { } idAdresse)
            return IssueGeste.Refuser(AdresseRefusee);
        var entreprise = await geste.InsererAsync("rec.Entreprise", "Id", new Dictionary<string, object?>
        {
            ["IdAdresse"] = idAdresse, ["Siren"] = nouveau.Siren, ["Civilite"] = "PM", ["Denomination"] = nouveau.Denomination, ["EtatInfo"] = "1",
            ["FicheSommaire"] = false,
        }, ct);
        var nonInscrit = await CreationV2.InsererAsync(geste, "v2.NON_INSCRIT", "NINSC_ID_NINSC", new Dictionary<string, object?>
        {
            ["NINSC_ID_RPRTR"] = entreprise, ["NINSC_NUM_NON_INSCRIT"] = numero, ["NINSC_NUM_SIREN"] = nouveau.Siren, ["NINSC_CIVILITE"] = "PM",
            ["NINSC_PM"] = true, ["NINSC_DENOMINATION"] = nouveau.Denomination, ["NINSC_ETAT_INFO"] = "1", ["NINSC_PRINCIPAL"] = true,
            ["NINSC_INSCRIT_REGISTRE_METIER"] = false, ["NINSC_NI_SECONDAIRE"] = false, ["NINSC_DATE_MAJ"] = geste.Maintenant,
        }, ct);
        // Par CreationV2.InsererAsync : les DEFAULT de RIG_DEV que la base V3 a perdus sont complétés ; ceux-ci sont donnés comme NéoRIG.
        await CreationV2.InsererAsync(geste, "v2.ETABLISSEMENT", "ETBLS_ID_ETBLS", new Dictionary<string, object?>
        {
            ["ETBLS_ID_NINSC"] = nonInscrit, ["ETBLS_ID_ADRBS"] = idAdresse, ["ETBLS_TYPE_ADRESSE"] = "NQ", ["ETBLS_NUM_ORDRE"] = 1,
            ["ETBLS_ACTIVITE_IDEM"] = false, ["ETBLS_ETAT_INFO"] = "1", ["ETBLS_COMMERCIAL"] = false, ["ETBLS_SUPPRIME"] = false,
            ["ETBLS_1ER_OUVERT_EN_FRANCE"] = false, ["ETBLS_AMBULANT"] = false, ["ETBLS_ATTENTE_PIECE"] = false,
        }, ct);

        var cree = new NonInscritCree(nonInscrit, numero, Repris: false, nouveau.PersonneMoraleSupposee);
        return IssueGeste.Ecrit(cree.PersonneMoraleSupposee ? $"{Cree} {PersonneMoraleSupposee}" : Cree, cree.EnIds(),
            new TraceGeste("dossier", $"le non-inscrit {numero}", nonInscrit.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Numero = numero, nouveau.Siren, nouveau.Denomination, Adresse = nouveau.Adresse.EnUneLigne, IdEntreprise = entreprise,
                      IdAdresse = idAdresse, Demande = demande.Numero, Commande = idCommande, nouveau.PersonneMoraleSupposee }));
    }

    /// <summary>
    /// La date de travail WINS : celle de v2.DATE_TRAVAIL quand sa ligne est active et non automatique, sinon le jour du geste
    /// (RegleDatesTravail.Resoudre de NéoRIG ; DateTravail._GetDateTravail de RIG v2, RigMetier\Divers\DateTravail.cs:19-44). Une base sans la
    /// table ou ses colonnes (un banc) : le jour.
    /// </summary>
    internal static async Task<DateTime> DateTravailAsync(GesteEnCours geste, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DATE_TRAVAIL", ct);
        if (!colonnes.Contains("DTTRV_DATE_TRAVAIL") || !colonnes.Contains("DTTRV_AUTOMATIQUE")) return geste.Maintenant.Date;
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) DTTRV_DATE_TRAVAIL FROM v2.DATE_TRAVAIL
            WHERE DTTRV_CODE_DATE_TRAVAIL = @code AND DTTRV_AUTOMATIQUE = 0 {(colonnes.Contains("DTTRV_ACTIF") ? "AND DTTRV_ACTIF = 1" : "")}
            """, ct, new SqlParameter("@code", DateTravail));
        return await r.ReadAsync(ct) && r[0] is DateTime d ? d.Date : geste.Maintenant.Date;
    }

    private static string? Couper(string? valeur, int longueur) => valeur is null ? null : valeur.Length <= longueur ? valeur : valeur[..longueur];
}
