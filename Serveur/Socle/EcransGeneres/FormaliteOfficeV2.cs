using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Numerotation.Series;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA FORMALITE RCS « D'OFFICE » DE RIG v2, commune a la radiation d'office de la console des surveillances (EcrivainConsoleSurveillances,
/// « Radiations d'office ») et a la mention d'office de cessation CES40 d'un retour NPAI (EcrivainRetourNotificationDemat). Lot 43 du
/// plan-0b5d53ce (10/12/2026, conv-750).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source ; RigMetier = Outils\DLL\RigMetier) :
///   - LE NOYAU (<see cref="CreerAsync"/>) : Demande.CreerFormaliteOfficeRcs (RigMetier\Demande\Demande.cs:1216-1255) -- la date de la
///     mention ; l'observation (OBSERVATION_RCS) au texte par defaut du code mention (CODE_MENTION.R_CODEMENTIO_TEXTE_PAR_DEFAUT), ses
///     jetons remplaces ; l'action RCS du processus « MOF » ou « ROF » (AddActionRcs(..., ActionValidee, "RA1") : arrivee RA1, etat info 1,
///     action 2) ; l'inscription (InscriptionRCS.CreateInscriptionRcs, ActionRcs\InscriptionRCS.cs:51-59 : chrono de la file du dossier --
///     DossierRCS.TypeNumeroMetierRcs, _Dossier\DossierRCS.cs:776-786 : AC -> RC6, I1/I2 -> RC5, sinon RC1 --, type M ou R, date de
///     formalite, etat info 1, « AEnvoyer » a l'INPI si demande) dont le chrono est le numero de la mention ; l'evenement RCS a sa date
///     d'effet ; le passage CFE « G », etat « 0 » (PassageCfe.CreatePassageCfe, ActionRcs\PassageCfe.cs:157-163 : numero de liaison LIAI),
///     liasse « O », date CFE, emission EDI, et ce numero de liaison sur la demande (DMND_NUM_LIAISON) ;
///   - LA MENTION (DossierRCS.AddMentionObservation(code, true, true), :127-132 ; MentionObservation.CreateMentionObservation,
///     Mention\MentionObservation.cs:69-80) : diffusable au Kbis et a l'historique, etat info 1, rang suivant du dossier (le plus grand
///     MNTOB_NUM_ORDRE + 1, DossierRCS.Sauve), reliee a l'action ;
///   - L'INFO CFE (PassageCfe.AddInfoCfeSignataireGreffe, ActionRcs\PassageCfe.cs:221-245) : le greffe signataire (CODE_GREFFE, libelle
///     ecran) et son adresse, ecrite, a la date de signature ; la correspondance -- le greffe lui-meme pour la mention de cessation
///     (Surveillances.GenererMentionCessation, Surveillances.cs:485-492), le dossier (DesignationShortAvecCivilite, 100 caracteres) et
///     l'adresse de son etablissement referent pour une radiation (PROC_ROFSURV.ajoutInfoCfe, PROC_ROFSURV.cs:475-507). Les colonnes
///     NOT NULL prennent les defauts de RIG v2 (RigBaseGreffe\GREFFE\INFO_CFE.cs:40 : signal incomplet vrai ; PASSAGE_CFE.cs, EVENEMENT_RCS
///     .cs, MENTION_OBSERVATION.cs : faux, et « article 60 a envoyer » vrai) ;
///   - LA MENTION D'OFFICE DE CESSATION CES40 (<see cref="MentionCessationAsync"/>) : Surveillances.CanGenererMentionCessation (:436-439 : ni
///     CES40 diffusable, ni date de cessation), CreateDemandeMentionCessation (:443-451 : demande MOF fille, indicatif le numero de gestion),
///     GenererMentionCessation (:456-515 : le noyau ci-dessus, CES40/CES40, [DATE_CESSATION] = aujourd'hui, inscription M sans envoi INPI,
///     emission EDI ; le dossier « 2 » (cessation), ses trois dates de mise a jour, sa date de cessation et de formalite de cessation ; la
///     demande validee ; les etablissements ni SPM, ni EPP, ni HRM, ni supprimes fermes : type « A » + type, destination CFE « F »,
///     supprimes, action de fin, rang + 100000), GenererFactureMentionCessation (:519-537 : article 203, 204 pour une personne morale, au
///     client divers du dossier -- Client.CreateClientDiversFromDossierRCS, Facture\Client.cs:1018-1043 : la designation avec civilite, a
///     l'adresse de l'etablissement referent --, facture ou tarifee selon FacturerOuTariferMofNpai) et CreateDemandesEditionMentionCessation
///     (:542-622 : certificat LOT2_MOFRCSED, K-bis LOT1_KBISXML_1_PDF et bordereau LOT2_BNUM_FORMA, aux nombres d'exemplaires NPAI_NB_EX_*,
///     et la facture LOT2_FACTURE si la nature facture) ;
///   - LA FIN D'UNE RADIATION (<see cref="FinirRadiationAsync"/>) : DossierRCS.FermerEtablissementReferentRadiation (:1150-1166 : etat et
///     destination CFE « F », action de fin, categorie CFE si vide -- DeterminerCategorieEtablissementCfe, :1127-1141) pour une mention
///     d'office ; DossierRCS.FinaliserDossierRadiation (:1185-1199 : dissolution de l'inscrit PM pour une mention d'office, sinon dossier
///     radie « 5 » a sa date de radiation ; dates de mise a jour ; « AEnvoyer » a l'INPI) ; le K-bis XML regenere (DossierRCS.GenererKBisXml,
///     :2838-2852, FORCE=1, PROC_ROFSURV.cs:553-556) : MessagesBatchV2.
/// CONTROLES, avant toute ecriture (<see cref="ControlerAsync"/>) : les tables de la formalite existent dans la base du greffe ; le code
/// mention existe (« Code mention 'X' introuvable. », PROC_ROFSURV.cs:394-397) ; l'evenement aussi (CODE_EVENEMENT_RCS) ; le code du greffe
/// et sa ligne CODE_GREFFE (le signataire).
/// NON REPRIS (nomme, la V3 n'appelle aucun service) : la liasse CFE XML (EdiCfeGeneration.Generateur.GenererLesXmlDeLAction, apres la
/// sauvegarde, PROC_ROFSURV.cs:277-343 et OPE_RETOURLRAR_SURVEILLANCES.cs:425-445) -- le passage CFE est ecrit avec son emission EDI, comme
/// RIG v2 le laisse a son generateur. INSRC_INPI_ETAT, que RIG_DEV porte a « 1 », n'est pose par aucun code de RigMetier (un service INPI).
/// </summary>
internal static class FormaliteOfficeV2
{
    /// <summary>Le code mention et evenement de la mention d'office de cessation (Surveillances.cs:458-459).</summary>
    internal const string CodeCessation = "CES40";

    /// <summary>Les processus des actions d'office (PROC_ROFSURV.cs:396 ; Surveillances.cs:446).</summary>
    internal const string Mof = "MOF", Rof = "ROF";

    /// <summary>La correspondance de l'info CFE : le greffe (mention de cessation) ou le dossier (radiation d'office).</summary>
    internal enum Correspondance { Greffe, Dossier }

    /// <summary>Ce qui varie d'une formalite d'office a l'autre (Demande.ParametreFormaliteOfficeRcs, Demande.cs:1186-1205).</summary>
    internal sealed record Parametres(int IdDemande, string CodeMention, IReadOnlyDictionary<string, string> Remplacements, string CodeProcessus,
        string TypeInscription, bool InpiAEnvoyer, string CodeEvenement, DateTime DateEffet, bool EmissionEdi, Correspondance Correspondance)
    {
        /// <summary>Le texte de la mention, quand il n'est pas celui du code (une mention venue du tribunal, ou celui que l'agent a saisi).</summary>
        public string? Texte { get; init; }

        /// <summary>Le jugement d'une interdiction (MENTION_SPECIAL de RIG v2) : sa date et sa duree en mois.</summary>
        public (DateTime Date, int? Mois)? Jugement { get; init; }

        /// <summary>Une formalite du MOTEUR VB6 (EDI_MOF, EDI_ROF, MOF, ROF, RY : lignes de RIG_DEV du 24/03/2026), pas de RigMetier : ses dates sont
        /// des JOURS, sans heure, et le signataire est le nom du greffe (R_CODEGREFFE_NOM_GREFFE, ULT_ADRCFE_MOF.cs), pas son libelle ecran.</summary>
        public bool DuMoteur { get; init; }

        /// <summary>Le texte de la mention recopie dans l'info CFE (ULT_R0TXTM_OBS), a la taille de sa colonne : 300 caracteres.</summary>
        public bool TexteAuCfe { get; init; }

        /// <summary>Le texte de l'evenement (EVNRC_TEXTE_EVENEMENT) et s'il est l'objet d'un depot, quand RIG v2 les pose.</summary>
        public string? TexteEvenement { get; init; }
        public bool ObjetDepot { get; init; }

        /// <summary>Une seconde mention du meme code, hors de l'extrait : le motif de l'avis URSSAF d'une radiation ROSS (PROC_ROFSURV.cs:221-240).</summary>
        public string? SecondeMention { get; init; }

        /// <summary>Une notification deja recue : son action du registre et son arrivee, son numero de liaison ; null, la formalite les cree.</summary>
        public (int Id, string Arrivee, DateTime Date)? Action { get; init; }
        public string? Liaison { get; init; }

        /// <summary>Une radiation SUR NOTIFICATION d'un autre greffe (RY, 687 sur 687 depuis 2025) : liasse « N », sans info CFE.</summary>
        public bool SurNotification { get; init; }

        /// <summary>Le passage n'a pas d'info CFE : une notification reçue (RY), l'immatriculation à l'ORIAS (MORIA : 33 sur 33 depuis 2025).</summary>
        public bool SansInfoCfe { get; init; }

        /// <summary>La date de mise a jour du passage CFE (PSSGC_DATE_MAJ), que posent MOF, ROF et RY saisis par un agent, pas EDI_MOF ni EDI_ROF.</summary>
        public bool MajDuCfe { get; init; }
    }

    /// <summary>Le dossier de la formalite : sa designation avec et sans civilite (DesignationShortAvecCivilite, DesignationSansCivilite).</summary>
    internal sealed record Dossier(int Id, string Numero, string TypeRcs, string AvecCivilite, string SansCivilite, bool PersonneMorale,
        DateTime? DateCessation);

    /// <summary>Ce que la formalite a ecrit.</summary>
    internal sealed record Formalite(int IdAction, string Arrivee, int IdInscription, string Chrono, int IdMention, int IdEvenement, int IdPassage,
        string Liaison, string Texte);

    private static readonly string[] Tables =
        ["rcs.InscriptionRegistre", "rcs.EvenementRegistre", "rcs.Mention", "rcs.PassageCfe", "rcs.TypeMention",
         "ref.Greffe", "rcs.Etablissement"];

    /// <summary>« Code mention 'X' introuvable. » (PROC_ROFSURV.cs:394-397).</summary>
    internal static string MentionIntrouvable(string code) => $"Code mention '{code}' introuvable.";

    /// <summary>Le dossier <paramref name="idDossier"/> ; null s'il n'existe pas.</summary>
    internal static async Task<Dossier?> DossierAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        // DesignationShort (Divers\Metier.cs:355-360) : la civilite abregee et le PRENOM D'USAGE, a defaut les prenoms de l'etat civil ; mesure sur les relances SAGREM (lot 10 du plan-9ec7f16d).
        await using var r = await geste.LireAsync($"""
            SELECT s.NumeroGestion, s.TypeRcs, s.DateCessation, ISNULL(RTRIM({await DestinataireDossierV2.CiviliteAbregeeAsync(geste, "e.Civilite", ct)}), '') AS Civilite, (SELECT RTRIM(pp.Prenom) FROM rcs.InscritPhysique AS pp WHERE pp.IdDossier = s.Id) AS PrenomUsage, RTRIM(e.Denomination) AS Denomination,
                   RTRIM(e.Patronyme) AS Patronyme, RTRIM(e.NomUsage) AS NomUsage, RTRIM(e.Prenom) AS Prenom
            FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite WHERE s.Id = @d
            """, ct, new SqlParameter("@d", idDossier));
        if (!await r.ReadAsync(ct)) return null;
        string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
        var pm = Texte("Patronyme") is null;
        var sans = pm ? Texte("Denomination") ?? ""
            : string.Join(' ', new[] { Texte("NomUsage") ?? Texte("Patronyme"), Texte("Prenom") }.Where(x => x is not null));
        // DossierRCS.DesignationShortAvecCivilite (_Dossier\DossierRCS.cs:628) : la designation de l'inscrit PM telle quelle (sans la
        // civilite « PM » de la fiche), la civilite devant le nom d'une personne physique seulement.
        var avec = pm ? sans : string.Join(' ', new[] { Texte("Civilite"), Texte("NomUsage") ?? Texte("Patronyme"), Texte("PrenomUsage") ?? Texte("Prenom") }.Where(x => !string.IsNullOrEmpty(x)));
        return new Dossier(idDossier, FormeLigne.Texte(r, "NumeroGestion"), FormeLigne.Texte(r, "TypeRcs"), avec, sans, pm,
            FormeLigne.DateDe(r, "DateCessation"));
    }

    /// <summary>Les controles de la formalite (en tete), avant toute ecriture ; null s'ils passent.</summary>
    internal static async Task<string?> ControlerAsync(GesteEnCours geste, string codeMention, string codeEvenement, CancellationToken ct)
    {
        foreach (var table in Tables)
            if (!await DemandeClotureeV2.TableAsync(geste, table, ct))
                return $"La base du greffe n'a pas la table {table} : la formalité d'office {codeMention} ne peut pas s'écrire. Rien n'est enregistré.";
        if (await TexteParDefautAsync(geste, codeMention, ct) is null) return MentionIntrouvable(codeMention);
        if (await DemandeClotureeV2.TableAsync(geste, "rcs.TypeEvenementRegistre", ct)
            && await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM rcs.TypeEvenementRegistre WHERE Code = @c", ct,
                   new SqlParameter("@c", codeEvenement)) is 0)
            return $"L'événement RCS « {codeEvenement} » n'existe pas dans la base du greffe (CODE_EVENEMENT_RCS) : RIG v2 ne peut pas l'inscrire. Rien n'est enregistré.";
        if (await GreffeAsync(geste, ct) is null)
            return "Le greffe signataire de la formalité d'office est introuvable (code du greffe, CODE_GREFFE) : rien n'est enregistré.";
        return null;
    }

    private static async Task<string?> TexteParDefautAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TexteParDefaut AS R_CODEMENTIO_TEXTE_PAR_DEFAUT FROM rcs.TypeMention WHERE Code = @c", ct,
            new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? FormeLigne.Texte(r, "R_CODEMENTIO_TEXTE_PAR_DEFAUT") : null;
    }

    private sealed record Greffe(string Libelle, string Nom, Dictionary<string, object?> Adresse);

    /// <summary>Le greffe signataire : son libelle ecran et son adresse (AddInfoCfeSignataireGreffe : CreateAdresseBase des champs CODE_GREFFE).</summary>
    private static async Task<Greffe?> GreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (await BodaccV2.CodeGreffeAsync(geste, ct) is not { Length: > 0 } code) return null;
        var colonnes = await EditionsV2.ColonnesAsync(geste, "ref.Greffe", ct);
        string C(string nom) => colonnes.Contains(nom) ? nom : $"NULL AS {nom}";
        await using var r = await geste.LireAsync($"""
            SELECT Libelle, {C("NomGreffe")}, {C("NumeroVoie")}, {C("ComplementNumero")}, {C("TypeVoie")},
                   {C("NomVoie")}, {C("CodePostal")}, {C("LocalitePostale")}, {C("Pays")},
                   {C("SuiteAdresse")}, {C("BoitePostale")}, {C("Cedex")}
            FROM ref.Greffe WHERE Code = @c
            """, ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        object? V(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
        var libelle = FormeLigne.Texte(r, "Libelle");
        return new Greffe(libelle, FormeLigne.Texte(r, "NomGreffe") is { Length: > 0 } nomGreffe ? nomGreffe : libelle, new Dictionary<string, object?>
        {
            ["NumeroVoie"] = V("NumeroVoie"), ["ComplementNumero"] = V("ComplementNumero"), ["TypeVoie"] = V("TypeVoie"),
            ["NomVoie"] = V("NomVoie"), ["CodePostal"] = V("CodePostal"), ["Localite"] = V("LocalitePostale"),
            ["Pays"] = V("Pays"), ["SuiteAdresse"] = V("SuiteAdresse"), ["BoitePostale"] = V("BoitePostale"),
            ["Cedex"] = V("Cedex"),
        });
    }

    /// <summary>L'avis URSSAF « 90P » le plus recent du dossier (Avisir.GetAvisirsByNumSirenAndCodeEvenement : AVSIR_SIREN, AVSIR_DATERECU decroissante) : sa date, celle de l'evenement et du
    /// texte (PROC_ROFSURV.cs:85-94), et son motif, la seconde mention (:221-240). Sans avis : la date du jour, une seule mention, comme RIG v2.</summary>
    internal static async Task<(string? Effet, string? Motif)?> AvisUrssafAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) a.AVSIR_DATEEVT, a.AVSIR_MOTIFS_EMETTEUR FROM v2.AVISIR AS a JOIN rcs.Dossier AS s ON s.Siren = a.AVSIR_SIREN
            WHERE s.Id = @d AND a.AVSIR_EVENEMENT LIKE '%90P%' AND (a.AVSIR_DATERECU IS NULL OR a.AVSIR_DATERECU >= ISNULL(s.DateImmatriculation, a.AVSIR_DATERECU) AND a.AVSIR_DATERECU <= ISNULL(s.DateRadiation, a.AVSIR_DATERECU))
            ORDER BY a.AVSIR_DATERECU DESC
            """, ct, new SqlParameter("@d", idDossier));
        if (!await r.ReadAsync(ct)) return null;
        return (r["AVSIR_DATEEVT"] is DateTime date ? date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : NulSiVide(FormeLigne.Texte(r, "AVSIR_DATEEVT")), NulSiVide(FormeLigne.Texte(r, "AVSIR_MOTIFS_EMETTEUR")));
        static string? NulSiVide(string s) => s.Trim() is { Length: > 0 } t ? t : null;
    }

    /// <summary>Les avis 90P du dossier ne le proposent plus : il vient d'etre radie (PROC_ROFSURV.cs:442-447, sinon une levee de radiation le reproposerait), ou l'agent l'a retire de la liste
    /// (« Supprimer ROSS », FrmProcROFSurveillances._desactiver90P). Rend le nombre d'avis ecartes.</summary>
    internal static Task<int> EcarterAvisUrssafAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
        => geste.EcrireAsync("""
            UPDATE v2.AVISIR SET AVSIR_INHIBE_EVENEMENT = 1
            WHERE AVSIR_EVENEMENT LIKE '%90P%' AND ISNULL(AVSIR_INHIBE_EVENEMENT, 0) = 0 AND AVSIR_SIREN = (SELECT s.Siren FROM rcs.Dossier AS s WHERE s.Id = @d)
              AND (AVSIR_DATERECU IS NULL OR AVSIR_DATERECU >= ISNULL((SELECT s.DateImmatriculation FROM rcs.Dossier AS s WHERE s.Id = @d), AVSIR_DATERECU))
            """, ct, new SqlParameter("@d", idDossier));

    /// <summary>La file de numerotation des inscriptions du dossier (DossierRCS.TypeNumeroMetierRcs, :776-786).</summary>
    internal static string TypeNumeroMetier(string typeRcs) => typeRcs switch { "AC" => "RC6", "I1" or "I2" => "RC5", _ => "RC1" };

    /// <summary>
    /// Le noyau de la formalite d'office (Demande.CreerFormaliteOfficeRcs, en tete) sur la demande <see cref="Parametres.IdDemande"/> du dossier
    /// <paramref name="d"/> : observation et mention, action, inscription, evenement, passage CFE et son info CFE. Les controles
    /// (<see cref="ControlerAsync"/>) sont passes ; un refus ici vient de la numerotation (rien n'est valide : le socle annule le geste).
    /// </summary>
    internal static async Task<(Formalite? Formalite, string? Refus)> CreerAsync(GesteEnCours geste, Parametres p, Dossier d, CancellationToken ct)
    {
        var texte = p.Texte ?? await TexteParDefautAsync(geste, p.CodeMention, ct) ?? "";
        foreach (var (jeton, valeur) in p.Remplacements) texte = texte.Replace(jeton, valeur, StringComparison.Ordinal);
        var greffe = await GreffeAsync(geste, ct);
        if (greffe is null) return (null, "Le greffe signataire de la formalité d'office est introuvable (CODE_GREFFE) : rien n'est enregistré.");

        // Les numeros : arrivee (RA1), chrono de l'inscription (file du dossier), liaison du passage CFE (LIAI).
        var maintenant = geste.Maintenant;
        var date = p.DuMoteur ? maintenant.Date : maintenant;
        var signataire = p.DuMoteur ? greffe.Nom : greffe.Libelle;
        var (arrivee, r1) = p.Action is { } recue ? (recue.Arrivee, null) : await CreationV2.NumeroAsync(geste, "RA1", maintenant.Year, ct);
        if (arrivee is null) return (null, r1);
        var (chrono, r2) = await CreationV2.NumeroAsync(geste, TypeNumeroMetier(d.TypeRcs), maintenant.Year, ct);
        if (chrono is null) return (null, r2);
        var numeroLiaison = p.Liaison;
        if (string.IsNullOrEmpty(numeroLiaison))
        {
            if (await RelancesRsurv.Scalaire(geste, NumerosSpeciaux.CodeLiaisonSql, ct) is not string { Length: > 0 } codeLiaison)
                return (null, NumerosSpeciaux.SansCodeLiaison.Message);
            var liaison = NumerosSpeciaux.FinirLiaison(await geste.AttribuerNumeroAsync(new DemandeNumero("LIAI", CodeGreffe: codeLiaison), ct));
            if (liaison.Numero is null) return (null, liaison.Message);
            numeroLiaison = liaison.Numero;
        }

        var inscription = new Dictionary<string, object?>
        {
            ["NumeroChrono"] = chrono, ["TypeInscription"] = p.TypeInscription, ["DateFormalite"] = maintenant, ["EstEnvoyeeInpi"] = false,

        };
        if (p.InpiAEnvoyer) inscription["EtatEnvoiInpi"] = "AEnvoyer";
        var idInscription = await geste.InsererAsync("rcs.InscriptionRegistre", "Id", await PresentesAsync(geste, "rcs.InscriptionRegistre", inscription, ct), ct);

        // L'info CFE : le greffe signataire et son adresse ; la correspondance.
        int? adresseGreffe = p.SurNotification || p.SansInfoCfe ? null : await geste.InsererAsync("rcs.Adresse", "Id", greffe.Adresse, ct);
        string correspondance;
        int? adresseCorrespondance;
        if (p.Correspondance == Correspondance.Greffe) (correspondance, adresseCorrespondance) = (signataire, adresseGreffe);
        else
        {
            correspondance = d.AvecCivilite.Length > 100 ? d.AvecCivilite[..100] : d.AvecCivilite;
            adresseCorrespondance = await DestinataireDossierV2.AdresseReferentAsync(geste, d.Id, ct);
        }
        var passage = new Dictionary<string, object?>
        {
            ["CentreFormalites"] = "G", ["NumeroLiaison"] = string.IsNullOrEmpty(numeroLiaison) ? null : numeroLiaison, ["DateCfe"] = p.Action?.Date ?? date,
            ["TypeLiasse"] = p.SurNotification ? "N" : "O", ["ModifieLe"] = p.MajDuCfe ? date : null, ["EstTransmisEdi"] = p.EmissionEdi, ["EstDirect"] = false, ["EstChambreMetiers"] = false, ["EstChambreCommerce"] = false,
            ["EstChambreAgriculture"] = false, ["EstDematerialise"] = p.SurNotification && p.Action is not null,
        };
        if (!p.SurNotification && !p.SansInfoCfe)
            foreach (var (colonne, valeur) in new Dictionary<string, object?>
            {
                ["Signataire"] = signataire.Length > 120 ? signataire[..120] : signataire, ["DateSignature"] = date,
                ["Observations"] = !p.TexteAuCfe ? null : texte.Length > 300 ? texte[..300] : texte,
                ["IdAdresseSignataire"] = adresseGreffe, ["Correspondant"] = correspondance,
                ["IdAdresseCorrespondance"] = adresseCorrespondance, ["EstIncomplet"] = true, ["EstNonDiffusable"] = false,
            }) passage[colonne] = valeur;
        var idPassage = await geste.InsererAsync("rcs.PassageCfe", "Id", passage, ct);

        int idAction;
        if (p.Action is { } existante)
        {
            idAction = existante.Id;
            await geste.EcrireAsync("UPDATE rcs.Action SET IdDossier = @d, IdInscriptionRegistre = @i, IdPassageCfe = @p, EtatAction = '2' WHERE Id = @id", ct,
                new SqlParameter("@d", d.Id), new SqlParameter("@i", idInscription), new SqlParameter("@p", idPassage), new SqlParameter("@id", idAction));
        }
        else idAction = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
        {
            ["IdDossier"] = d.Id, ["IdInscriptionRegistre"] = idInscription, ["IdPassageCfe"] = idPassage, ["NumeroArrivee"] = arrivee,
            ["DateArrivee"] = date, ["CodeProcessus"] = p.CodeProcessus, ["EtatAction"] = "2",
        }, ct);
        var evenement = new Dictionary<string, object?>
        {
            ["IdAction"] = idAction, ["Ordre"] = (short)1, ["TypeEvenement"] = p.CodeEvenement, ["DateEffet"] = p.DateEffet,
            ["EstObjetDepot"] = p.ObjetDepot,
        };
        if (p.TexteEvenement is not null) evenement["Texte"] = p.TexteEvenement;
        var idEvenement = await geste.InsererAsync("rcs.EvenementRegistre", "Id", evenement, ct);

        // La mention et son texte, au rang suivant du dossier.
        var rang = Convert.ToInt16(await RelancesRsurv.Scalaire(geste, "SELECT ISNULL(MAX(Ordre), 0) FROM rcs.Mention WHERE IdDossier = @d",
            ct, new SqlParameter("@d", d.Id)), CultureInfo.InvariantCulture);
        var idMention = await geste.InsererAsync("rcs.Mention", "Id", await PresentesAsync(geste, "rcs.Mention", new Dictionary<string, object?>
        {
            ["IdDossier"] = d.Id, ["IdAction"] = idAction, ["EstDiffusable"] = true,
            ["EstDiffusableHistorique"] = true, ["Ordre"] = (short)(rang + 1), ["DateMention"] = date, ["TypeMention"] = p.CodeMention,
            ["NumeroMention"] = chrono, ["EstArticle60AEnvoyer"] = true, ["Texte"] = texte,
            ["DateJugement"] = p.Jugement?.Date, ["DureeInterdiction"] = p.Jugement?.Mois,
        }, ct), ct);

        // Au rang d'apres, jamais sur l'extrait (ROSS 6552665 de RIG_DEV : mentions 2 et 3).
        if (p.SecondeMention is { Length: > 0 } seconde)
            await geste.InsererAsync("rcs.Mention", "Id", await PresentesAsync(geste, "rcs.Mention", new Dictionary<string, object?>
            {
                ["IdDossier"] = d.Id, ["IdAction"] = idAction, ["EstDiffusable"] = false, ["EstDiffusableHistorique"] = true, ["Ordre"] = (short)(rang + 2), ["DateMention"] = date,
                ["TypeMention"] = p.CodeMention, ["NumeroMention"] = chrono, ["EstArticle60AEnvoyer"] = true, ["Texte"] = seconde,
            }, ct), ct);

        // La demande porte l'action et le numero de liaison.
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_ACTRC = @a, DMND_NUM_LIAISON = @l WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@a", idAction), new SqlParameter("@l", numeroLiaison), new SqlParameter("@id", p.IdDemande));
        return (new Formalite(idAction, arrivee, idInscription, chrono, idMention, idEvenement, idPassage, numeroLiaison, texte), null);
    }

    /// <summary>« Les numeros » de la demande d'une formalite du moteur VB6 : son numero chronologique suivi d'un tiret (« F26/009870- »).</summary>
    internal static async Task NumerosDeLaDemandeAsync(GesteEnCours geste, int idDemande, string chrono, CancellationToken ct, string? depot = null)
    {
        // La date de modification : le déclencheur T_DEMANDE_VALIDATION de RIG v2 la pose à chaque validation (GestesDemande.cs) ; la base V3 ne l'a pas.
        var datee = await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_DATE_MODIFICATION", ct);
        await geste.EcrireAsync($"UPDATE v2.DEMANDE SET DMND_LES_NUMEROS = LEFT(@n, 128){(datee ? ", DMND_DATE_MODIFICATION = @m" : "")} WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@n", $"{chrono}-{depot}"), new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", idDemande));
    }

    /// <summary>Les valeurs dont la table du greffe porte la colonne (une base de banc n'en a qu'une partie).</summary>
    private static async Task<Dictionary<string, object?>> PresentesAsync(GesteEnCours geste, string table, Dictionary<string, object?> valeurs, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, table, ct);
        return valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);
    }

    // ------------------------------------------------------------ LA MENTION D'OFFICE DE CESSATION CES40

    /// <summary>Surveillances.CanGenererMentionCessation (:436-439) : ni mention CES40 diffusable, ni date de cessation. Le texte de la mention
    /// CES40 diffusable deja la (« en date du ... ») sinon, pour l'avertissement de RIG v2 (OPE_RETOURLRAR_SURVEILLANCES.cs:180-185).</summary>
    internal static async Task<(bool Peut, DateTime? MentionExistante)> PeutRecevoirCessationAsync(GesteEnCours geste, Dossier d, CancellationToken ct)
    {
        DateTime? existante = null;
        if (await DemandeClotureeV2.TableAsync(geste, "rcs.Mention", ct))
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) DateMention AS MNTOB_DATE_MENTION FROM rcs.Mention
                WHERE IdDossier = @d AND TypeMention = 'CES40' AND EstDiffusable = 1 ORDER BY Id
                """, ct, new SqlParameter("@d", d.Id)))
                if (await r.ReadAsync(ct)) existante = FormeLigne.DateDe(r, "MNTOB_DATE_MENTION") ?? DateTime.MinValue;
        return (existante is null && d.DateCessation is null, existante);
    }

    /// <summary>L'avertissement de RIG v2 quand le dossier porte deja sa CES40 (OPE_RETOURLRAR_SURVEILLANCES.cs:180-185).</summary>
    internal static string Ces40Existante(string numeroGestion, DateTime date)
        => $"Il existe déjà une mention 'CES40' sur le dossier {numeroGestion} en date du {date:dd/MM/yyyy}, il n'en sera pas créé une seconde.";

    /// <summary>Ce que la mention de cessation a ecrit : sa demande, sa formalite, son compte rendu et ses traces.</summary>
    internal sealed record Cessation(int IdDemande, string NumeroDemande, Formalite Formalite, string Message, IReadOnlyList<TraceGeste> Traces);

    /// <summary>
    /// La mention d'office de cessation CES40 (en tete) du dossier <paramref name="d"/>, demande MOF « <paramref name="libelle"/> » fille de
    /// <paramref name="idDemandeMere"/>, effet au <paramref name="dateEffet"/> ; <paramref name="nature"/> : la nature de la diligence, qui
    /// dit la facture (FacturerMofNpai, FacturerOuTariferMofNpai). Les controles (<see cref="ControlerAsync"/>, CES40) sont passes.
    /// </summary>
    internal static async Task<(Cessation? Cessation, string? Refus)> MentionCessationAsync(GesteEnCours geste, Dossier d, string libelle, string lesNumeros,
        int idDemandeMere, DateTime dateEffet, RechercheSurveillancesV2.Nature nature, CancellationToken ct)
    {
        // La demande MOF, fille du processus appelant (CreateDemandeMentionCessation), validee (Cloturer("V")).
        var (idDemande, numeroDemande, refus) = await RelancesRsurv.DemandeAsync(geste, d.Id, libelle, d.Numero, idDemandeMere, null, null, ct, Mof);
        if (idDemande is null) return (null, refus);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_LES_NUMEROS = LEFT(@n, 128) WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@n", lesNumeros), new SqlParameter("@id", idDemande.Value));
        var jour = geste.Maintenant.Date;
        var (f, refusFormalite) = await CreerAsync(geste, new Parametres(idDemande.Value, CodeCessation,
            new Dictionary<string, string> { ["[DATE_CESSATION]"] = jour.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) }, Mof, "M", false, CodeCessation,
            dateEffet, true, Correspondance.Greffe), d, ct);
        if (f is null) return (null, refusFormalite);

        // Le dossier en cessation.
        await geste.EcrireAsync("""
            UPDATE rcs.Dossier SET EtatDossier = '2', ModifieLe = @maintenant, DateMajInfogreffe = @maintenant, DateMajIntergreffe = @maintenant,
                   DateCessation = @jour, DateFormaliteCessation = @jour
            WHERE Id = @d
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@jour", jour), new SqlParameter("@d", d.Id));
        // Les etablissements fermes (FDNC 17436 : ni SPM, ni EPP, ni HRM).
        var fermes = await geste.EcrireAsync("""
            UPDATE rcs.Etablissement SET TypeAdresse = 'A' + TypeAdresse, Destination = 'F', EstSupprime = 1,
                   IdActionFermeture = @action, Ordre = ISNULL(Ordre, 0) + 100000
            WHERE IdDossier = @d AND ISNULL(EstSupprime, 0) = 0 AND ISNULL(TypeAdresse, '') NOT IN ('SPM', 'EPP', 'HRM')
            """, ct, new SqlParameter("@action", f.IdAction), new SqlParameter("@d", d.Id));

        var parties = new List<string>
        {
            $"mention d'office CES40 {f.Chrono} (demande {numeroDemande}, liaison {f.Liaison})",
            fermes == 0 ? "aucun établissement à fermer" : $"{fermes} établissement{(fermes > 1 ? "s" : "")} fermé{(fermes > 1 ? "s" : "")}",
        };
        var traces = new List<TraceGeste>
        {
            new("dossier", $"la mention d'office de cessation du dossier {d.Numero}", d.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Demande = numeroDemande, Mention = f.Chrono, Arrivee = f.Arrivee, Liaison = f.Liaison, Effet = FormeLigne.Date(dateEffet), Etablissements = fermes }),
        };

        // La facture 203 / 204 (GenererFactureMentionCessation), si la nature la demande.
        var facturer = nature.ParType("FacturerMofNpai", "CritereMetier")?.Trim() == "1";
        var tarifer = nature.ParType("FacturerOuTariferMofNpai", "CritereMetier")?.Trim() == "T";
        int? idClientFacture = null;
        if (facturer)
        {
            var (message, idClient, tracesFacture) = await FacturerCessationAsync(geste, d, idDemande.Value, numeroDemande!, tarifer, ct);
            parties.Add(message);
            idClientFacture = idClient;
            traces.AddRange(tracesFacture);
        }

        // Les editions (CreateDemandesEditionMentionCessation).
        var editions = await EditionsCessationAsync(geste, d, idDemande.Value, facturer && !tarifer && idClientFacture is not null, ct);
        if (editions.Count > 0) parties.Add($"éditions : {string.Join(", ", editions)}");
        return (new Cessation(idDemande.Value, numeroDemande!, f, string.Join(", ", parties), traces), null);
    }

    /// <summary>GenererFactureMentionCessation (Surveillances.cs:519-537) : l'article 203 (204 pour une personne morale) au client divers du
    /// dossier, facture ou tarifee. Sans adresse de l'etablissement referent, RIG v2 leve « Impossible de trouver l'adresse du client a
    /// facturer », que son catch avale (un courriel a la hotline) : pas de facture, et le message le dit.</summary>
    private static async Task<(string Message, int? IdClient, IReadOnlyList<TraceGeste> Traces)> FacturerCessationAsync(GesteEnCours geste, Dossier d,
        int idDemande, string numeroDemande, bool tarifer, CancellationToken ct)
    {
        var adresse = await DestinataireDossierV2.AdresseReferentAsync(geste, d.Id, ct);
        if (adresse is not { } idAdresse) return ("facture MOF non créée : impossible de trouver l'adresse du client à facturer (aucun établissement référent adressé)", null, []);
        var client = await FacturationV2.ClientDiversAsync(geste, "", d.AvecCivilite, null, idAdresse, ct);
        var article = d.PersonneMorale ? "204" : "203";
        var idAffaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        var (facture, idClientCree, motif) = await FacturationV2.FacturerInstanceAsync(geste, tarifer, idAffaire,
            new FacturationV2.DemandeAFacturer(idDemande, numeroDemande, idAffaire),
            [new FacturationV2.ArticleDemande(article, 1, client.Nom, numeroDemande)], client, geste.Maintenant, d.Numero, "", ct);
        if (facture is null) return ($"facture MOF non créée : {motif}", null, []);
        return (facture.Message(), idClientCree ?? client.Id, [.. facture.Traces(idClientCree, numeroDemande)]);
    }

    /// <summary>CreateDemandesEditionMentionCessation (Surveillances.cs:542-622) : le certificat, le K-bis et le bordereau, aux nombres
    /// d'exemplaires des reglages NPAI_NB_EX_* (1 sans eux) ; la facture si elle est facturee. Un parametre d'edition absent du greffe n'en
    /// cree aucune (RIG v2 s'arreterait sur lui). Rend les libelles ecrits.</summary>
    private static async Task<List<string>> EditionsCessationAsync(GesteEnCours geste, Dossier d, int idDemande, bool facture, CancellationToken ct)
    {
        async Task<int> NombreAsync(string reglage)
            => int.TryParse(await FacturationV2.ReglageAsync(geste, reglage, ct), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 1;
        var nbKbis = await NombreAsync("NPAI_NB_EX_KBIS");
        var nbCertificat = await NombreAsync("NPAI_NB_EX_CERTIF");
        var nbBordereau = await NombreAsync("NPAI_NB_EX_BNUM");
        var idSource = d.Id.ToString(CultureInfo.InvariantCulture);
        var ecrites = new List<string>();
        async Task EditionAsync(string code, string? libelle, Dictionary<string, object?> autres)
        {
            if (await EditionsV2.ParametreAsync(geste, code, ct) is not { } parametre) return;
            await EditionsV2.DemandeEditionAsync(geste, idDemande, parametre, libelle, "DOSSIER_RCS", idSource, null, null, ct, autres);
            ecrites.Add(libelle ?? parametre.Libelle);
        }
        if (nbCertificat > 0)
            await EditionAsync("LOT2_MOFRCSED", null, new() { ["DMNED_RECTO_VERSO"] = true, ["DMNED_NOMBRE_EXEMPLAIRE"] = (short)nbCertificat });
        await EditionAsync("LOT1_KBISXML_1_PDF", null, new()
        {
            ["DMNED_IMPRESSION"] = nbKbis > 0, ["DMNED_NOMBRE_EXEMPLAIRE"] = (short)(nbKbis == 0 ? 1 : nbKbis), ["DMNED_RECTO_VERSO"] = true,
        });
        if (nbBordereau > 0) await EditionAsync("LOT2_BNUM_FORMA", null, new() { ["DMNED_NOMBRE_EXEMPLAIRE"] = (short)nbBordereau });
        if (facture)
        {
            var destinataire = await DestinataireDossierV2.DestinataireAsync(geste, d.Id, d.AvecCivilite, d.PersonneMorale, ct);
            await EditionAsync("LOT2_FACTURE", "Facture", new()
            {
                ["DMNED_IMPRESSION"] = false, ["DMNED_TYPE_GENERATION"] = "RIG_LOT_UN", ["DMNED_DESIGNATION_DESTINATAIRE"] = destinataire.Designation,
                ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = destinataire.Bloc,
            });
        }
        return ecrites;
    }

    // ------------------------------------------------------------ LA FIN D'UNE RADIATION D'OFFICE

    /// <summary>Le refus de FermerEtablissementReferentRadiation (DossierRCS.cs:1153-1156).</summary>
    internal const string SansEtablissementReferent = "Impossible de trouver l'établissement concerné par la Formalité.";

    /// <summary>
    /// Apres le noyau d'une radiation d'office (PROC_ROFSURV.ajoutRadiationOffice, :391-474) : pour une mention d'office, l'etablissement
    /// referent ferme (FermerEtablissementReferentRadiation) ; puis le dossier finalise (FinaliserDossierRadiation) et son K-bis XML demande a
    /// RIG v2 (DoAfterSauveAfterEtape, :553-556). Rend le compte rendu ; le refus si l'etablissement referent manque (controle a faire avant
    /// toute ecriture par <see cref="ReferentAsync"/>).
    /// </summary>
    internal static async Task<(string? Message, string? Refus)> FinirRadiationAsync(GesteEnCours geste, Dossier d, Formalite f, bool mentionOffice,
        string numeroDemande, CancellationToken ct)
    {
        var parties = new List<string>();
        if (mentionOffice)
        {
            if (await DestinataireDossierV2.ReferentAsync(geste, d.Id, ct) is not { } referent) return (null, SansEtablissementReferent);
            var categorie = await CategorieCfeAsync(geste, d, referent, ct);
            await geste.EcrireAsync("""
                UPDATE rcs.Etablissement SET Etat = 'F', Destination = 'F', IdActionFermeture = @action,
                       Categorie = CASE WHEN ISNULL(Categorie, '') = '' THEN @categorie ELSE Categorie END
                WHERE Id = @id
                """, ct, new SqlParameter("@action", f.IdAction), new SqlParameter("@categorie", categorie), new SqlParameter("@id", referent.IdEtablissement));
            parties.Add("établissement référent fermé");
            // Specifique S123-124 MOTER : la dissolution de l'inscrit PM.
            await geste.EcrireAsync("""
                UPDATE rcs.DossierMorale SET DateDissolution = @maintenant, DateFormaliteDissolution = @maintenant WHERE IdDossier = @d
                """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@d", d.Id));
            await geste.EcrireAsync("""
                UPDATE rcs.Dossier SET ModifieLe = @maintenant, DateMajInfogreffe = @maintenant, DateMajIntergreffe = @maintenant, EtatInpi = 'AEnvoyer'
                WHERE Id = @d
                """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@d", d.Id));
        }
        else
        {
            await geste.EcrireAsync("""
                UPDATE rcs.Dossier SET EtatDossier = '5', DateRadiation = @maintenant, ModifieLe = @maintenant, DateMajInfogreffe = @maintenant,
                       DateMajIntergreffe = @maintenant, EtatInpi = 'AEnvoyer'
                WHERE Id = @d
                """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@d", d.Id));
            parties.Add("dossier radié");
        }
        // Le K-bis XML regenere, force, avec la demande de la radiation (PROC_ROFSURV.cs:553-556) : la fabrique du socle (lot 51).
        var (kbis, refusKbis) = await MessagesBatchV2.EnfilerKbisAsync(geste, d.Id, ct, numeroDemande, forcer: true);
        parties.Add(kbis is null ? $"K-bis XML non demandé ({refusKbis})" : "K-bis XML demandé à RIG v2");
        return (string.Join(", ", parties), null);
    }

    /// <summary>L'etablissement referent du dossier, controle d'une mention d'office avant toute ecriture (FermerEtablissementReferentRadiation).</summary>
    internal static Task<DestinataireDossierV2.Referent?> ReferentAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
        => DestinataireDossierV2.ReferentAsync(geste, idDossier, ct);

    /// <summary>DossierRCS.DeterminerCategorieEtablissementCfe (:1127-1141) : siege etranger « PEF » ; dossier secondaire « EP » pour un ESM,
    /// sinon « ES » ; l'etablissement principal (meme adresse que le premier EPP/EPM/ESM/APA du dossier) « SEP » ; sinon « S ».</summary>
    internal static async Task<string> CategorieCfeAsync(GesteEnCours geste, Dossier d, DestinataireDossierV2.Referent referent, CancellationToken ct)
    {
        if (referent.SiegeEtranger) return "PEF";
        var type = await RelancesRsurv.Scalaire(geste, "SELECT TypeAdresse AS TypeAdresse FROM rcs.Etablissement WHERE Id = @id", ct,
            new SqlParameter("@id", referent.IdEtablissement)) as string ?? "";
        if (!d.TypeRcs.EndsWith('1')) return type.Trim() == "ESM" ? "EP" : "ES";
        var principal = await RelancesRsurv.Scalaire(geste, """
            SELECT TOP (1) IdAdresse AS IdAdresse FROM rcs.Etablissement WHERE IdDossier = @d AND EstSupprime = 0 AND TypeAdresse IN ('EPP', 'EPM', 'ESM', 'APA')
            ORDER BY Ordre
            """, ct, new SqlParameter("@d", d.Id));
        return principal is int adresse && adresse == referent.IdAdresse ? "SEP" : "S";
    }
}
