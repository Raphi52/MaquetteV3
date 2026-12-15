using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Numerotation.Series;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE PASSAGE CFE D'UNE DEMANDE DU GUICHET (etape RM0 de RIG v2), commun a l'immatriculation d'une societe (EcrivainImmatriculation : B1_C,
/// B1_T, MB2B1) et a sa modification (EcrivainModificationRcs : MB1). Lot 56 du plan-0b5d53ce (14/12/2026).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - VB6\Bin Ult\ULT_MLEGER_RCS\ULT_0CONDRM0.cls:16-35 et 36-98 : la case « Transmission EDI CFE » (1CC_CFE) rend obligatoire l'adresse de
///     correspondance de l'info CFE (INFO_CFE.ID_ADRBS_CORRESPONDANCE) ; pour une liasse M (societe), le signataire est le representant legal,
///     le mandataire ou une autre personne (jamais « le declarant » d'une personne physique), la correspondance le siege, le premier dirigeant
///     ou le mandataire (« on propose toujours ... Mandataire », :16-35) ;
///   - VB6\Bin Ult\ULT_MLEGER_RCS\ULT_COPIADRSIG.cls:96-200 : la qualite et le signataire recopies -- « Representant legal » : le premier
///     dirigeant non partant (« M. NOM Prenom » d'une personne physique, nom et prenom d'usage sinon d'etat civil ; la denomination d'une
///     personne morale) et son adresse ; « Le mandataire » : le client (civilite, nom, prenom) et son adresse ; « Autre signataire » : rien n'est
///     recopie ; le nom coupe a 100 caracteres (:197) ; la civilite abregee (CiviliteFormatee, :224-229) ;
///   - VB6\Bin Ult\ULT_MLEGER_RCS\ULT_COPIADRCOR.cls:83-219 : la correspondance recopiee -- « #ADRESSE_SIEGE » la denomination et l'adresse du
///     siege, « #ADRESSE_DIRIGEANT » le premier dirigeant non supprime (:136-165), « #MANDATAIRE » le client de l'etape client (civilite, nom,
///     prenom et son adresse, :184-216 ; sans adresse, une simple alerte « L'adresse du client est mal renseignee », :218) ;
///   - Outils\DLL\RigMetier\ActionRcs\PassageCfe.cs:157-171 (CreatePassageCfe) : le centre, l'etat, le numero de liaison de la serie LIAI au
///     code EDI du greffe (NumerosSpeciaux.CodeLiaisonSql et FinirLiaison de la V3, comme FormaliteOfficeV2) ; le passage relie a l'action
///     (ACTION_RCS.ACTRC_ID_PSSCF = rec.ActionRegistre.IdPassageCfe) ;
///   - schemas : BaseDeDonnées\RigDatabase\dbo\Tables\PASSAGE_CFE.sql et INFO_CFE.sql -- NOT NULL : PSSGC_CFE, PSSGC_NUM_LIAISON, PSSGC_ETAT_CFE,
///     PSSGC_DIRECT et PSSGC_IS_DEMAT (defaut 0) ; INFCF_SIGNAL_INCOMPLET (defaut 1), INFCF_NON_DIFFUSION_PUBLIC (defaut 0) ; INFCF_QUALITE_SIGNATAIRE
///     varchar(20), INFCF_LIEU_SIGNATURE varchar(32), INFCF_SIGNATAIRE varchar(120), INFCF_DENOMINATION_CORRESPONDANCE varchar(100).
/// MESURE (copie de dev de RIG_DEV du 04/12/2026, schema dbo ; MB1 et B1_C validees sans liasse dematerialisee) : D2628600015 -- passage « G »,
/// liasse M2, liaison G99956017827 (aussi DMND_NUM_LIAISON), date CFE, direct 0, emission EDI 1, etat « 0 », RM, CCI et CA a 0 ; son info CFE :
/// « M. BOURDIER Quentin », qualite « Représentant légal » (REPRSENTANT_LEGAL 1), lieu et date de signature, la correspondance au nom du dossier
/// (« ADDAD GROUP ») a une autre adresse que le signataire, signal incomplet 0 ; D2619400063 : « Le mandataire » (MANDATAIRE 1, le nom du client).
/// Profil des MB1 du guichet de la copie : 31 « G » direct et EDI, 9 et 8 « G » avec liaison G (direct ou non), 4 en M3A ; 9 « C » et 2 « M »
/// (chambre de commerce, chambre des metiers) sans info CFE, ni liaison, ni emission EDI. B1_C du guichet : M0, « G » pour 9 sur 20.
/// Une demande du GUICHET UNIQUE (INPI) arrive avec son passage CFE « J » pose par le flux (EcrivainImmatriculation, LE PASSAGE CFE) : l'etape lui
/// est refusee, comme a une demande dont l'action porte deja un passage.
/// NON REPRIS (nomme ; le message du geste le dit) : la liasse CFE XML (CFE_LIASSE_XML, CFE_LIASSE_XML_FILE) que RIG v2 genere dans le poste a
/// l'etape d'emission (ULT_RIG_CFE\ULT_EMISCFE, divers.bas GenererLiasse, RCS\DLL\EdiCfeGeneration\Generateur.vb GenererLesXmlDeLAction) et que
/// son batch Outils\Exe\BatchOneShot\RegenererLiassesCfeManquantes (Program.cs:116-150 : formalite validee sans CFE_LIASSE_XML_FILE) regenere :
/// la V3 ecrit le passage et son emission EDI, comme FormaliteOfficeV2 (lot 43).
/// JOUE sur la copie de dev le 14/12/2026 (base du greffe 3801) : l'immatriculation 2026 B 00913 (D2634800003, action 1552818) porte le passage
/// « G », etat 0, liasse M0, liaison G38026017836 (aussi DMND_NUM_LIAISON), emission EDI, non direct ; son info CFE « M. DURAND Marc »,
/// « Représentant légal », REPRSENTANT_LEGAL 1, correspondance au premier dirigeant (meme adresse), signal incomplet 0 -- la forme de D2628600015.
/// </summary>
internal static class PassageCfeV2
{
    internal const string Etape = "Passage CFE";

    internal const string ChampCentre = "Centre de formalités", ChampLiasse = "Type de liasse", ChampDirect = "Passage direct (article 3)",
                          ChampSansEdi = "Sans transmission EDI", ChampSignataire = "Signataire", ChampNom = "Nom du signataire",
                          ChampLieu = "Lieu de signature", ChampCorrespondance = "Correspondance";

    /// <summary>Les centres d'un passage du guichet (CFE de RIG v2 : G greffe, C chambre de commerce, M chambre des metiers).</summary>
    internal const string CentreGreffe = "Greffe", CentreCommerce = "Chambre de commerce", CentreMetiers = "Chambre des métiers";

    /// <summary>Les qualites du signataire d'une liasse de societe (ULT_COPIADRSIG.cls:101, :156, :96).</summary>
    internal const string Representant = "Représentant légal", Mandataire = "Le mandataire", AutreSignataire = "Autre signataire";

    /// <summary>La correspondance d'une liasse de societe (ULT_0CONDRM0.cls:20-24 : le siege, le premier dirigeant, le mandataire).</summary>
    internal const string CorrespondanceSiege = "Siège", CorrespondanceDirigeant = "Premier dirigeant", CorrespondanceMandataire = "Le mandataire";

    private static readonly (string Libelle, string Code)[] Centres = [(CentreGreffe, "G"), (CentreCommerce, "C"), (CentreMetiers, "M")];

    private static readonly string[] Champs = [ChampCentre, ChampLiasse, ChampDirect, ChampSansEdi, ChampSignataire, ChampNom, ChampLieu, ChampCorrespondance];

    private static readonly string[] Tables = ["v2.PASSAGE_CFE", "v2.INFO_CFE"];

    /// <summary>Les cles des saisies de l'etape (la liste des saisies lues d'un ecrivain).</summary>
    internal static IEnumerable<string> Saisies => Champs.Select(c => GesteEcran.Cle(Etape, c));

    /// <summary>Le code d'un type de liasse saisi : son premier mot (« M2 — modification d'entreprise » : M2).</summary>
    internal static string CodeLiasse(string saisi) => saisi.Split(' ', 2)[0].Trim();

    /// <summary>Le passage saisi et controle : le centre (son code), la liasse, direct, l'emission EDI ; pour le greffe, la qualite du
    /// signataire, son nom saisi (null : recopie), le lieu, la correspondance.</summary>
    internal sealed record Passage(string Centre, string LibelleCentre, string Liasse, bool Direct, bool Edi, string? Qualite, string? Nom, string? Lieu,
                                   string? Correspondance);

    private static bool Coche(string valeur) => valeur is "true" or "1" or "oui" or "Oui";

    /// <summary>L'etape porte une saisie (un champ rempli, une case cochee).</summary>
    internal static bool Rempli(GesteEnCours geste) =>
        Champs.Any(c => Saisi(geste, Etape, c) is var v && (c is ChampDirect or ChampSansEdi ? Coche(v) : v.Length > 0));

    /// <summary>Le refus d'un passage saisi avec une reclamation, une mise en attente ou un refus : RIG v2 le pose a la validation (RM0).</summary>
    internal const string SansValidation = "Le passage CFE se pose à la validation de la formalité : videz l'étape « " + Etape + " » pour réclamer, " +
                                           "mettre en attente ou refuser.";

    /// <summary>
    /// L'etape « Passage CFE » de la demande <paramref name="numeroDemande"/>, lue et controlee AVANT toute ecriture ; null : l'etape est vide (pas
    /// de passage) ou refusee (ses champs fautifs vont dans <paramref name="erreurs"/>, en rouge). <paramref name="liasses"/> : les types de liasse
    /// de l'ecran (TYPE_LIASSE_CFE de RIG v2 compatibles avec la formalite) ; <paramref name="liasseParDefaut"/> : celui d'un type vide.
    /// </summary>
    internal static async Task<Passage?> LireAsync(GesteEnCours geste, string numeroDemande, bool inpi, int? idAction, IReadOnlyCollection<string> liasses,
        string liasseParDefaut, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        string S(string champ) => Saisi(geste, Etape, champ);
        void Rouge(string champ, string message) => erreurs.Add(IssueGeste.Champ(Etape, champ, message));
        var avant = erreurs.Count;
        var centre = S(ChampCentre);
        var autres = Champs.Skip(1).Where(c => S(c) is var v && (c is ChampDirect or ChampSansEdi ? Coche(v) : v.Length > 0)).ToList();
        if (centre.Length == 0)
        {
            if (autres.Count > 0)
                Rouge(ChampCentre, $"Choisissez le centre de formalités du passage CFE ({string.Join(", ", autres.Select(a => $"« {a} »"))} saisi), " +
                                   "ou videz l'étape : sans centre, la demande n'a pas de passage CFE.");
            return null;
        }
        if (Centres.FirstOrDefault(c => c.Libelle == centre) is not { Code: { } code })
        {
            Rouge(ChampCentre, $"« {centre} » n'est pas un centre de formalités : {CentreGreffe}, {CentreCommerce} ou {CentreMetiers}.");
            return null;
        }
        if (inpi)
        {
            Rouge(ChampCentre, $"La demande {numeroDemande} vient du guichet unique (INPI) : son passage CFE « J » est posé par le flux à son arrivée. " +
                               $"Videz l'étape « {Etape} ».");
            return null;
        }
        foreach (var table in Tables)
            if (!await DemandeClotureeV2.TableAsync(geste, table, ct))
            {
                Rouge(ChampCentre, $"La base du greffe n'a pas la table {table} : le passage CFE ne peut pas s'écrire. Videz l'étape « {Etape} ».");
                return null;
            }
        if (idAction is { } action && await RelancesRsurv.Scalaire(geste, """
                SELECT ISNULL(NULLIF(RTRIM(p.PSSGC_NUM_LIAISON), ''), p.PSSGC_CFE) FROM rec.ActionRegistre AS a JOIN v2.PASSAGE_CFE AS p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe
                WHERE a.Id = @a
                """, ct, new SqlParameter("@a", action)) is string existant)
        {
            Rouge(ChampCentre, $"L'action de la demande {numeroDemande} porte déjà son passage CFE ({existant}) : RIG v2 n'en pose qu'un par action. " +
                               $"Videz l'étape « {Etape} ».");
            return null;
        }

        var liasse = S(ChampLiasse) is { Length: > 0 } saisie ? CodeLiasse(saisie) : liasseParDefaut;
        if (!liasses.Contains(liasse))
            Rouge(ChampLiasse, $"« {S(ChampLiasse)} » n'est pas une liasse de cette formalité : {string.Join(", ", liasses)} (TYPE_LIASSE_CFE de RIG v2).");
        var direct = Coche(S(ChampDirect));
        if (code != "G")
        {
            // Un autre centre transmet la liasse lui-meme : ni info CFE, ni numero de liaison, ni emission EDI (11 MB1 du guichet sur 11).
            foreach (var champ in new[] { ChampSansEdi, ChampSignataire, ChampNom, ChampLieu, ChampCorrespondance }.Where(autres.Contains))
                Rouge(champ, $"Un passage par la {centre.ToLowerInvariant()} n'a ni signataire, ni correspondance, ni transmission EDI du greffe : " +
                             "ce centre transmet lui-même la liasse. Videz ce champ.");
            return erreurs.Count > avant ? null : new Passage(code, centre, liasse, direct, false, null, null, null, null);
        }

        var qualite = S(ChampSignataire);
        if (qualite.Length == 0)
            Rouge(ChampSignataire, $"{Obligatoire($"{Etape} › {ChampSignataire}")} Pour le greffe : {Representant}, {Mandataire} ou {AutreSignataire}.");
        else if (qualite is not (Representant or Mandataire or AutreSignataire))
            Rouge(ChampSignataire, $"« {qualite} » n'est pas une qualité du signataire d'une société : {Representant}, {Mandataire} ou {AutreSignataire}.");
        var nom = S(ChampNom);
        if (qualite == AutreSignataire && nom.Length == 0)
            Rouge(ChampNom, $"« {AutreSignataire} » : saisissez son nom (RIG v2 ne recopie rien pour une autre personne).");
        if (nom.Length > 100) Rouge(ChampNom, $"Le nom du signataire tient en 100 caractères ({nom.Length} saisis).");
        var lieu = S(ChampLieu);
        if (lieu.Length > 32) Rouge(ChampLieu, $"Le lieu de signature tient en 32 caractères (INFO_CFE.INFCF_LIEU_SIGNATURE, {lieu.Length} saisis).");
        var edi = !Coche(S(ChampSansEdi));
        var correspondance = S(ChampCorrespondance);
        if (correspondance.Length == 0 && edi)
            Rouge(ChampCorrespondance, "Avec la transmission EDI, l'adresse de correspondance est obligatoire (RIG v2, ULT_0CONDRM0.cls:59-65) : " +
                                       $"{CorrespondanceSiege}, {CorrespondanceDirigeant} ou {CorrespondanceMandataire}.");
        else if (correspondance.Length > 0 && correspondance is not (CorrespondanceSiege or CorrespondanceDirigeant or CorrespondanceMandataire))
            Rouge(ChampCorrespondance, $"« {correspondance} » n'est pas une correspondance d'une société : {CorrespondanceSiege}, {CorrespondanceDirigeant} " +
                                       $"ou {CorrespondanceMandataire}.");
        if (await RelancesRsurv.Scalaire(geste, NumerosSpeciaux.CodeLiaisonSql, ct) is not string { Length: > 0 })
            Rouge(ChampCentre, NumerosSpeciaux.SansCodeLiaison.Message ?? "Le greffe n'a pas de série de numéros de liaison (LIAI) : le passage CFE ne peut pas s'écrire.");
        return erreurs.Count > avant ? null
            : new Passage(code, centre, liasse, direct, edi, qualite, nom.Length > 0 ? nom : null, lieu.Length > 0 ? lieu : null,
                          correspondance.Length > 0 ? correspondance : null);
    }

    /// <summary>
    /// Ecrit le passage <paramref name="p"/> APRES l'action <paramref name="idAction"/> du dossier <paramref name="idDossier"/> et la facture au client
    /// <paramref name="idClient"/> (le mandataire) : pour le greffe, le numero de liaison, l'info CFE (signataire recopie ou saisi, correspondance) ;
    /// le passage ; le lien de l'action ; le numero de liaison sur la demande. Rend le compte rendu du message, ou le refus de la numerotation (le
    /// socle annule alors le geste).
    /// </summary>
    internal static async Task<(string? Message, string? Refus)> EcrireAsync(GesteEnCours geste, Passage p, int idDemande, int idAction, int idDossier,
        string denomination, int idClient, CancellationToken ct)
    {
        var maintenant = geste.Maintenant;
        int? idInfo = null;
        var liaison = "";
        string? signataire = null;
        var sansAdresseClient = false;
        if (p.Centre == "G")
        {
            if (await RelancesRsurv.Scalaire(geste, NumerosSpeciaux.CodeLiaisonSql, ct) is not string { Length: > 0 } codeLiaison)
                return (null, NumerosSpeciaux.SansCodeLiaison.Message);
            var fini = NumerosSpeciaux.FinirLiaison(await geste.AttribuerNumeroAsync(new DemandeNumero("LIAI", CodeGreffe: codeLiaison), ct));
            if (fini.Numero is null) return (null, fini.Message);
            liaison = fini.Numero;

            var (recopie, adresseSignataire) = p.Qualite switch
            {
                Representant => await PremierDirigeantAsync(geste, idDossier, ct),
                Mandataire => await ClientAsync(geste, idClient, ct),
                _ => ((string?)null, (int?)null),
            };
            signataire = p.Nom ?? recopie;
            if (signataire is { Length: > 100 }) signataire = signataire[..100];
            var (nomCorrespondance, adresseCorrespondance) = p.Correspondance switch
            {
                CorrespondanceSiege => (denomination, await DestinataireDossierV2.AdresseReferentAsync(geste, idDossier, ct)),
                CorrespondanceDirigeant => await PremierDirigeantAsync(geste, idDossier, ct),
                CorrespondanceMandataire => await ClientAsync(geste, idClient, ct),
                _ => ((string?)null, (int?)null),
            };
            // Le mandataire sans adresse : RIG v2 n'en fait qu'une alerte (ULT_COPIADRCOR.cls:218) ; le passage s'ecrit sans adresse de correspondance.
            sansAdresseClient = p.Correspondance == CorrespondanceMandataire && adresseCorrespondance is null;
            if (nomCorrespondance is { Length: > 100 }) nomCorrespondance = nomCorrespondance[..100];
            idInfo = await geste.InsererAsync("v2.INFO_CFE", "INFCF_ID_INFCF", await PresentesAsync(geste, "v2.INFO_CFE", new Dictionary<string, object?>
            {
                ["INFCF_SIGNATAIRE"] = signataire, ["INFCF_QUALITE_SIGNATAIRE"] = p.Qualite, ["INFCF_LIEU_SIGNATURE"] = p.Lieu, ["INFCF_DATE_SIGNATURE"] = maintenant,
                ["INFCF_REPRSENTANT_LEGAL"] = p.Qualite == Representant, ["INFCF_MANDATAIRE"] = p.Qualite == Mandataire,
                ["INFCF_AUTRE_PERSONNE"] = p.Qualite == AutreSignataire, ["INFCF_LE_DECLARANT"] = false,
                ["INFCF_ID_ADRBS_SIGNATAIRE"] = p.Qualite == AutreSignataire ? null : adresseSignataire,
                ["INFCF_DENOMINATION_CORRESPONDANCE"] = nomCorrespondance, ["INFCF_ID_ADRBS_CORRESPONDANCE"] = adresseCorrespondance,
                ["INFCF_SIGNAL_INCOMPLET"] = false, ["INFCF_NON_DIFFUSION_PUBLIC"] = false,
            }, ct), ct);
        }
        var idPassage = await geste.InsererAsync("v2.PASSAGE_CFE", "PSSGC_ID_PSSCF", await PresentesAsync(geste, "v2.PASSAGE_CFE", new Dictionary<string, object?>
        {
            ["PSSGC_ID_INFCF"] = idInfo, ["PSSGC_CFE"] = p.Centre, ["PSSGC_ETAT_CFE"] = "0", ["PSSGC_NUM_LIAISON"] = liaison, ["PSSGC_DATE_CFE"] = maintenant,
            ["PSSGC_TYPE_LIASSE_CFE"] = p.Liasse, ["PSSGC_EMISSION_EDI"] = p.Edi, ["PSSGC_DIRECT"] = p.Direct, ["PSSGC_RM"] = false, ["PSSGC_CCI"] = false,
            ["PSSGC_CA"] = false, ["PSSGC_IS_DEMAT"] = false,
        }, ct), ct);
        await geste.EcrireAsync("UPDATE rec.ActionRegistre SET IdPassageCfe = @p WHERE Id = @a", ct,
            new SqlParameter("@p", idPassage), new SqlParameter("@a", idAction));
        if (liaison.Length > 0 && await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_NUM_LIAISON", ct))
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_NUM_LIAISON = @l WHERE DMND_ID_DMND = @id", ct,
                new SqlParameter("@l", liaison), new SqlParameter("@id", idDemande));
        var details = new List<string> { $"liasse {p.Liasse}" };
        if (liaison.Length > 0) details.Add($"liaison {liaison}");
        if (p.Direct) details.Add("passage direct");
        details.Add(p.Edi ? "à émettre en EDI" : "sans transmission EDI");
        if (p.Qualite is not null) details.Add($"{(signataire is null ? "signataire à compléter" : $"signé par {signataire}")} ({p.Qualite})");
        if (sansAdresseClient) details.Add("correspondance au mandataire sans adresse : l'adresse du client est mal renseignée");
        return ($"passage CFE {p.LibelleCentre.ToLowerInvariant()} ({string.Join(", ", details)})", null);
    }

    /// <summary>Le premier dirigeant non partant du dossier (ULT_COPIADRSIG.cls:99-130) : « M. NOM Prenom » d'une personne physique (nom et prenom
    /// d'usage, sinon d'etat civil), la denomination d'une personne morale ; son adresse (DRGNT_ID_ADRBS). Rien sans dirigeant.</summary>
    private static async Task<(string? Nom, int? Adresse)> PremierDirigeantAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT", ct);
        var supprime = colonnes.Contains("DRGNT_SUPPRIME") ? "AND ISNULL(g.DRGNT_SUPPRIME, 0) = 0" : "";
        var ordre = colonnes.Contains("DRGNT_NUM_ORDRE") ? "ISNULL(g.DRGNT_NUM_ORDRE, 0), " : "";
        var pm = await DemandeClotureeV2.TableAsync(geste, "v2.DIRIGEANT_PM", ct);
        var pp = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PP", ct);
        string Pp(string colonne) => pp.Contains(colonne) ? $"NULLIF(RTRIM(pp.{colonne}), '')" : "NULL";
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) {Pp("DRGPP_CIVILITE")}, ISNULL({Pp("DRGPP_NOM_USAGE")}, {Pp("DRGPP_PATRONYME")}),
                   ISNULL({Pp("DRGPP_PRENOM_USAGE")}, {Pp("DRGPP_PRENOMS_ETAT_CIVIL")}),
                   {(pm ? "RTRIM(m.DRGPM_DENOMINATION_USAGE)" : "NULL")}, g.DRGNT_ID_ADRBS
            FROM v2.DIRIGEANT AS g LEFT JOIN v2.DIRIGEANT_PP AS pp ON pp.DRGPP_ID_DRGNT = g.DRGNT_ID_DRGNT
            {(pm ? "LEFT JOIN v2.DIRIGEANT_PM AS m ON m.DRGPM_ID_DRGNT = g.DRGNT_ID_DRGNT" : "")}
            WHERE g.DRGNT_ID_DSRCS = @d {supprime}
            ORDER BY {ordre}g.DRGNT_ID_DRGNT
            """, ct, new SqlParameter("@d", idDossier));
        if (!await r.ReadAsync(ct)) return (null, null);
        string Texte(int i) => r.IsDBNull(i) ? "" : r.GetValue(i).ToString()!.Trim();
        int? adresse = r.IsDBNull(4) ? null : Convert.ToInt32(r.GetValue(4), System.Globalization.CultureInfo.InvariantCulture);
        if (Texte(1).Length == 0) return (Texte(3) is { Length: > 0 } denomination ? denomination : null, adresse);
        return (string.Join(' ', new[] { Civilite(Texte(0)), Texte(1), Texte(2) }.Where(m => m.Length > 0)), adresse);
    }

    /// <summary>Le client (le mandataire, ULT_COPIADRSIG.cls:154-189) : « civilite nom prenom » et son adresse par defaut (rec.ClientAdresse).</summary>
    private static async Task<(string? Nom, int? Adresse)> ClientAsync(GesteEnCours geste, int idClient, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(RTRIM(c.Civilite), ''), ISNULL(RTRIM(c.Nom), ''), ISNULL(RTRIM(c.Prenom), ''), a.IdAdresse
            FROM rec.Client AS c LEFT JOIN rec.ClientAdresse AS a ON a.IdClient = c.Id AND a.IdAdresse IS NOT NULL
            WHERE c.Id = @c ORDER BY CASE WHEN a.ParDefaut = 1 THEN 0 ELSE 1 END, a.Id
            """, ct, new SqlParameter("@c", idClient));
        if (!await r.ReadAsync(ct)) return (null, null);
        var nom = string.Join(' ', new[] { Civilite(r.GetString(0)), r.GetString(1), r.GetString(2) }.Where(m => m.Length > 0));
        return (nom.Length > 0 ? nom : null, r.IsDBNull(3) ? null : r.GetInt32(3));
    }

    /// <summary>La civilite abregee (CiviliteFormatee, ULT_COPIADRSIG.cls:224-229) : MR, MME, MLLE, ME ; toute autre est omise, comme le
    /// Select Case de RIG v2 sans Case Else.</summary>
    private static string Civilite(string code) => code.ToUpperInvariant() switch
    {
        "MR" => "M.", "MME" => "Mme", "MLLE" => "Mlle", "ME" => "Me", _ => "",
    };

    /// <summary>Les valeurs dont la table du greffe porte la colonne (une base de banc n'en a qu'une partie).</summary>
    private static async Task<Dictionary<string, object?>> PresentesAsync(GesteEnCours geste, string table, Dictionary<string, object?> valeurs, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, table, ct);
        return valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);
    }
}
