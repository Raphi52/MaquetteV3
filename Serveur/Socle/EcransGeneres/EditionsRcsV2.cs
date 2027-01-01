using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Numerotation.Series;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES COURRIERS ET CERTIFICATS D'UN DEPOT RCS COMME RIG v2 (plan-0b5d53ce, lot 4, socle « courriers, certificats et BODACC », 03/12/2026) :
/// les lettres, certificats, factures, bordereaux et Kbis qu'une procedure RCS genere a sa validation, mis dans la FILE DES EDITIONS
/// (v2.DEMANDE_EDITION, phase C « creee ») que le service d'edition de RIG v2 relit et produit. La V3 n'imprime rien et n'appelle aucun
/// service. La procedure dit QUELLES editions (EditionPrevue) ; ce socle les ecrit comme RIG v2. Premier utilisateur :
/// EcrivainComptesAnnuels.cs (PROC_DCA) ; DAS et DASBEN ont la meme mecanique (FileDifferee). La demande d'edition : EditionsV2.cs.
///
/// SOURCE (ancien RIG ; PROC_DCA = D:\RigApplication\Source\RIG\DLL\Processus\PROC_DCA ; Edition = D:\RigApplication\Source\Outils\DLL\
/// RigMetier\Edition) :
///   - la procedure nomme ses editions : parametre d'edition, type (_eTypeEdition Differe / Immediat / None, PROC_DCA.cs:31), demande,
///     libelle de la source, destinataire (PROC_DCA._DoGenererLesEditions, PROC_DCA.cs:924-1185) ;
///   - chaque demande d'edition (PROC_DCA._GenererDemandeEdition, :1300-1341) : DemandeEdition.CreateDemandeEdition (Edition\
///     DemandeEdition.cs:536-570 -- papier NORMAL, media IMPR, emission N, phase C, un exemplaire, groupage, l'agent) avec le type de
///     generation, la liste et le libelle du document du PARAMETRE ; sa nature et son impression (:1307-1310) ; la source DOSSIER_RCS, l'id
///     du dossier (:1313-1314) ; la demande du depot (:1319) ; une edition sans impression (None) n'est ni imprimee ni affichee (:1331-1338) ;
///     une edition differee va dans la file du client d'expedition (:1326-1333, FileDifferee). Une valeur du parametre se lit dans sa
///     LISTE XML (PRMED_LISTE), sinon dans sa colonne (ParametreEdition._listeParam, Edition\ParametreEdition.cs:186-216 ; lu dans RIG_DEV
///     le 03/12/2026 : LOT1_KBISXML_1_PDF a RECTO_VERSO="1" et TYPE_PAPIER="SECURISE" dans sa liste, 0 et NULL dans ses colonnes, et ses
///     demandes d'edition portent 1 et SECURISE) ; le libelle du document, sa liste, sinon son libelle (LibelleDocument, :258-266) ;
///     l'impression et la nature, ses colonnes (PROC_DCA.cs:1307-1310) ;
///   - le destinataire (DemandeEdition.AjouterAdresse, Edition\DemandeEdition.cs:2437-2457) : designation « nom prenom » du client, son
///     courriel, le bloc de son adresse par defaut (AdresseMultiLignesPourEdition : EditionsEvenement.BlocAdresseAsync) et son
///     INFO_DESTINATAIRE (CreateInfoDestinataire, :2421-2433 ; Edition\InfoDestinataire.cs:74-84 : transmission IMP, non client, ni lot pret
///     ni transmis, bloc « designation|adresse », l'adresse et le client), que reprennent les editions du meme envoi
///     (_infoDestinataireLettreEnvoi, PROC_DCA.cs:1063, :1097-1099, :1127-1129 : EditionPrevue.Partage) ;
///   - ce que le TABLEAU DES EDITIONS (TableauEditionLot2) ecrit en les validant, lu dans RIG_DEV le 03/12/2026 (DCA D2632700087 de NVO RH,
///     D2626400072 de CPM) : le type de destinataire LIBRE (DemandeEdition.cs:3332-3333), la designation « Document interne » sans
///     destinataire (Divers\EntiteXML.cs:16), le libelle de la source -- le numero de gestion quand la procedure n'en donne pas
///     (LibelleSource, DemandeEdition.cs:3350-3366) --, les numeros (DMNED_LES_NUMEROS, :1449-1635), et L'ORDRE : les editions d'un meme
///     client ensemble, dans l'ordre ou la procedure les genere, puis les documents internes (CPM : lettre d'envoi et certificat au client
///     d'expedition 433266, puis la facture au client 555832 ; NVO RH, un seul client : lettre d'envoi, facture, certificat) ;
///   - l'agent RETIRE de ce tableau ce qu'il ne veut pas produire, ou en CHANGE le destinataire : la V3 pose le tableau dans l'etape
///     « Éditions » (ChampTableau, repasse du lot 47 : ProposerTableau, ControlerTableauAsync, Retenues) ; un ecran qui ne l'a pas encore garde
///     une case « Sans ... » par edition (EditionPrevue.Case), lue par Retenues.
/// NON REPRIS (nommes) : DMNED_PARAMETRE_GENERATION, le XML des parametres que le service d'edition fabrique s'il manque (comme EditionsV2) ;
/// le groupe d'impression et l'imprimante que la validation du tableau attribue (ValiderNumGroupeParImprimante : la demande reste sans
/// groupe, comme celles d'EditionsEvenementV2) ; les cases « Nombre d'exemplaires » et « Affichage avant impression » d'un document du
/// tableau (TabEditLot2Document.Designer.cs:52-151 : la V3 garde celles du parametre et de la procedure ; « Imprimer » est une colonne du
/// tableau, ColonneImprimer) ; l'envoi par
/// courriel des demandes INPI (PROC_DCA.cs:1206-1235 : la V3 ne recoit pas de demande INPI). LA VISUALISATION d'un document produit (lot 5 :
/// EditionsV2.DocumentAsync, route RoutesEcransGeneres.DocumentEdition, Pont/EcranGenereEditions.cs) : il n'existe qu'apres le passage du
/// service d'edition (DMNED_NUM_DOCUMENT_EDITION, un document de GED_RIG) ; RIG v2 le montre par Word (Document.AffichageByIdDemandeEdition
/// -> RigAffichageDoc, RigTools\DOCUMENT\Document.cs:555-565), la V3 montre un PDF dans l'appli et ouvre un .doc avec Word. Mesure sur RIG_DEV le 03/12/2026
/// (editions DCA depuis 2024) : la facture (FACT_3_IMP, 127 769) et le Kbis (KBISXML_1_PDF, 71 389) sont des PDF, que « Voir un PDF » ouvre
/// (LecteurPiecesGed) ; le certificat (LOT2_CDCA_CERTIF_DEP, 58 649), la lettre d'envoi (LOT2_ENVOI_FORMA_RCS, 62 085) et les bordereaux
/// (CDCA_2_IMP, 43 242) sont des Word « .doc » sans version PDF, qu'aucune visionneuse de la V3 n'ouvre (FichierGed.Type) : Word les ouvre.
/// </summary>
internal static class EditionsRcsV2
{
    /// <summary>L'etape de l'ecran ou l'agent decoche les editions (le tableau des editions de RIG v2).</summary>
    internal const string Etape = "Éditions";

    /// <summary>La designation d'une edition sans destinataire (EntiteXML.DOCUMENT_INTERNE, Divers\EntiteXML.cs:16).</summary>
    internal const string DocumentInterne = "Document interne";

    /// <summary>_eTypeEdition de RIG v2 (PROC_DCA.cs:31) : differee (dans la file du client d'expedition), immediate, ou sans impression
    /// (None : ni imprimee, ni affichee avant impression, absente du tableau, :1331-1338).</summary>
    internal enum TypeEdition { Differe, Immediat, Aucune }

    /// <summary>Le destinataire d'une edition (AjouterAdresse) : un client, sa designation, son courriel, son adresse par defaut et son
    /// bloc, et si cette adresse est une toque (AdresseBase.Toque : boite au greffe, case, toque, boite ordre ou valeur speciale).</summary>
    internal sealed record Destinataire(int IdClient, string Designation, string? Courriel, int? IdAdresse, string Bloc, bool Toque,
                                        string? References = null);

    /// <summary>Une edition que la procedure genere (un appel de _GenererDemandeEdition) : la case « Sans ... » qui la retire, le code du
    /// parametre, la demande, le type, le libelle de la source (null : le numero de gestion), le destinataire (null : document interne).</summary>
    internal sealed record EditionPrevue(string Case, string Parametre, int IdDemande, TypeEdition Type, string? LibelleSource,
                                         Destinataire? Destinataire)
    {
        /// <summary>DMNED_TYPE_DOCUMENT (« DEPOT-ACTE », « DEPOT-MAND » des bordereaux, PROC_DCA.cs:1146, :1156).</summary>
        public string? TypeDocument { get; init; }

        /// <summary>L'envoi dont l'edition reprend l'INFO_DESTINATAIRE (_infoDestinataireLettreEnvoi) ; null : le sien propre.</summary>
        public string? Partage { get; init; }

        /// <summary>DMNED_LIBELLE_DOCUMENT pose par la procedure a la place de celui du parametre (le certificat du DASBEN,
        /// « Certificat bénéficiaire effectif », PROC_DASBEN.cs:1508 ; le certificat simplifie ou consolide du DCA, PROC_DCA.cs:1091-1106) ; null : celui du parametre.</summary>
        public string? LibelleDocument { get; init; }

        /// <summary>DMNED_IMPRESSION pose par la procedure (« Imprimer par défaut », PROC_DASBEN.cs:1510, :1600 ; faux pour la
        /// lettre de refus d'une demande de l'INPI sans DCA_COURRIER_REFUS_INPI, PROC_DCA.cs:943-948) ; null : celle du parametre.</summary>
        public bool? Imprimer { get; init; }

        /// <summary>DMNED_AFF_AVANT_IMPRESSION pose par la procedure (faux pour un depot dematerialise, PROC_DASBEN.cs:1384) ; null : le parametre.</summary>
        public bool? AvantImpression { get; init; }

        // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- le refus DCA par lettre recommandee (DCA_LRAR_REFUS,
        // _DoAddDemandeEditionLRAR, PROC_DCA.cs:1240-1290) pose une edition LRAR_RCS de source DEMANDE et sa LETTRE_RECOMMANDEE : deux
        // proprietes facultatives, par defaut la regle d'avant (source DOSSIER_RCS, aucune lettre).
        /// <summary>Vrai : la source de l'edition est la DEMANDE (DMNED_CODE_ENTITE_SOURCE « DEMANDE », DMNED_VALEUR_ID_SOURCE l'id de la
        /// demande : _DoAddDemandeEditionLRAR, PROC_DCA.cs:1279-1280) ; faux : le dossier RCS (_GenererDemandeEdition, :1313-1314).</summary>
        public bool SourceDemande { get; init; }

        /// <summary>La LETTRE RECOMMANDEE que l'edition emporte (DemandeEdition.AddLettreRecommandeeNoLoad, RigMetier Edition\
        /// DemandeEdition.cs:1788-1792), ses colonnes : ecrite APRES l'edition, liee a elle (IdEdition) avec le numero de
        /// recommande de l'edition (DemandeEdition.Sauve, :1316-1321 : LTREC_NUM_RECOMMANDE = DMNED_NUM_LRAR) -- tire a la creation quand
        /// le parametre porte NUMLRAR (<see cref="ParametreLu.NumeroLrar"/>, lot 6), vide sinon. Null : aucune.</summary>
        public IReadOnlyDictionary<string, object?>? LettreRecommandee { get; init; }

        // fix-ok: extension, pas un correctif (lot 13, plan-0b5d53ce, 03/12/2026) -- les editions d'une inscription d'endettement
        // (PROC_INSCRIPTION_GENERIQUE._CreateDemandeEdition, :538-557) n'ont ni dossier ni demande pour source, et le bordereau de
        // numerisation y est une ENTITE : deux proprietes facultatives, par defaut la regle d'avant (DCA, DAS, DASBEN inchanges).
        /// <summary>La source posee par la procedure quand ce n'est ni le dossier ni la demande (DMNED_CODE_ENTITE_SOURCE,
        /// DMNED_VALEUR_ID_SOURCE) : l'INSCRIPTION d'une inscription d'endettement ; (null, null) : aucune source (sa facture, LOT2_FACTURE
        /// creee sans inscription, PROC_INSCRIPTION_GENERIQUE.cs:727-732). Null : la regle d'avant (SourceDemande, sinon le dossier).</summary>
        public SourceEdition? Source { get; init; }

        /// <summary>DMNED_TYPE_DESTINATAIRE pose par la procedure : « ENTITE » pour le bordereau de numerisation d'une inscription (document
        /// interne, mesure dans RIG_DEV le 03/12/2026 : 1 838 sur 1 838 depuis 2025) ; null : la regle d'avant (LIBRE avec un destinataire).</summary>
        public string? TypeDestinataire { get; init; }

        /// <summary>Des colonnes DMNED_* que la procédure pose elle-même, par-dessus celles du paramètre (les demandes sur une inscription : DemandeInscriptionV2). Null : aucune.</summary>
        public IReadOnlyDictionary<string, object?>? Colonnes { get; init; }
    }

    /// <summary>La source d'une edition posee par la procedure : l'entite et son identifiant (null, null : aucune).</summary>
    internal sealed record SourceEdition(string? Entite, string? Valeur);

    /// <summary>Ce qu'un parametre d'edition donne a sa demande : le libelle du document, le type de generation, les colonnes reprises.</summary>
    internal sealed record ParametreLu(string Libelle, string TypeGeneration, IReadOnlyDictionary<string, object?> Valeurs)
    {
        /// <summary>Vrai : la liste du parametre porte la cle NUMLRAR (JLRAR et LRAR_RCS de RIG_DEV : NUMLRAR="", lu le 03/12/2026). RIG v2
        /// numerote alors l'edition A SA CREATION (DemandeEdition.RequeteSauve, RigMetier Edition\DemandeEdition.cs:1145-1149 et
        /// _insertLrar :1163-1199 : GENERATION_LRAR, :226-234) -- d'ou NumeroLrarAsync pour une edition qui emporte sa lettre recommandee.
        /// Lot 6 du plan-0b5d53ce.</summary>
        public bool NumeroLrar { get; init; }
    }

    /// <summary>Une edition ecrite : son id, son libelle, son destinataire.</summary>
    internal sealed record EditionEcrite(int Id, string Libelle, string Destinataire)
    {
        /// <summary>Vrai : l'edition emporte une lettre recommandee (<see cref="EditionPrevue.LettreRecommandee"/>) ; son numero de recommande
        /// est <see cref="NumeroLrar"/>, null si la numerotation n'en a pas donne.</summary>
        public bool Recommandee { get; init; }

        /// <summary>DMNED_NUM_LRAR (= LTREC_NUM_RECOMMANDE) d'une edition qui emporte sa lettre recommandee (NumeroLrarAsync) ; null sinon.</summary>
        public string? NumeroLrar { get; init; }
    }

    /// <summary>Les saisies de l'etape « Éditions » que la procedure lit (une case par edition).</summary>
    internal static IEnumerable<string> Saisies(IEnumerable<string> cases) => cases.Select(c => GesteEcran.Cle(Etape, c));

    internal static bool Coche(string? valeur) => valeur is "true" or "1" or "oui" or "Oui";

    /// <summary>Les editions que l'agent n'a pas decochees (case « Sans ... » de l'etape « Éditions ») ni retirees du tableau des editions
    /// (<see cref="ChampTableau"/> : une edition sans impression, absente du tableau de RIG v2 -- IsEditionAbsenteDuTableau, PROC_DCA.cs:1301,
    /// :1306-1311 --, reste).</summary>
    internal static IEnumerable<EditionPrevue> Retenues(GesteEnCours geste, IEnumerable<EditionPrevue> prevues)
    {
        var codes = Tableau(geste)?.Select(l => l.Code).ToHashSet(StringComparer.Ordinal);
        return prevues.Where(p => !Coche(geste.Valeur(Etape, p.Case)) && (codes is null || p.Type == TypeEdition.Aucune || codes.Contains(p.Parametre)));
    }

    /// <summary>
    /// La file differee du client d'expedition (PROC_DCA._GetFileDiffereeClientExpedition, PROC_DCA.cs:1484-1499 ; la meme regle dans
    /// PROC_DAS.cs:264-290 et PROC_DASBEN.cs:95-110), selon le reglage d'edition du processus (DCA_EDITION) : 0 immediat ; 1 differe
    /// Amitel (AMIDCA), un client en toque differe greffe (DCAGREFFE) ; 2 differe Amitel, un client en toque immediat ; 3 differe greffe.
    /// Vide : aucune file (sans client d'expedition, ou reglage 0 ou absent).
    /// </summary>
    internal static string FileDifferee(string? reglage, Destinataire? expedition) => expedition is null ? "" : reglage?.Trim() switch
    {
        "1" => expedition.Toque ? "DCAGREFFE" : "AMIDCA",
        "2" => expedition.Toque ? "" : "AMIDCA",
        "3" => "DCAGREFFE",
        _ => "",
    };

    /// <summary>
    /// Le destinataire client <paramref name="idClient"/> (AjouterAdresse) : « nom prenom », courriel, son adresse par defaut
    /// (Client.GetPremiereAdresseParDefaut, Facture\Client.cs:705-712 : la premiere adresse marquee par defaut) et son bloc ; toque
    /// (Client.AvecToque, Client.cs:718-727). Null si le client n'existe pas.
    /// </summary>
    internal static async Task<Destinataire?> DestinataireAsync(GesteEnCours geste, int idClient, string? references, CancellationToken ct)
    {
        string designation;
        string? courriel;
        await using (var r = await geste.LireAsync("SELECT LTRIM(RTRIM(CONCAT(c.Nom, ' ', c.Prenom))) AS Designation, c.Email FROM fac.ClientNomme AS c WHERE c.Id = @c",
                         ct, new SqlParameter("@c", idClient)))
        {
            if (!await r.ReadAsync(ct)) return null;
            designation = FormeLigne.Texte(r, "Designation");
            courriel = FormeLigne.Texte(r, "Email") is { Length: > 0 } e ? e : null;
        }
        int? idAdresse = null;
        var toque = false;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) a.Id, CONVERT(bit, CASE WHEN ISNULL(a.TypeSpecial, '') IN ('B', 'C', 'T', 'O') OR LEN(ISNULL(a.ValeurSpecial, '')) > 0 THEN 1 ELSE 0 END) AS Toque
            FROM fac.AdresseDeClient AS ca JOIN rcs.Adresse AS a ON a.Id = ca.IdAdresse
            WHERE ca.IdClient = @c AND ca.ParDefaut = 1 ORDER BY ca.Id
            """, ct, new SqlParameter("@c", idClient)))
            if (await r.ReadAsync(ct))
            {
                idAdresse = r.GetInt32(0);
                toque = r.GetBoolean(1);
            }
        var bloc = idAdresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "";
        return new Destinataire(idClient, designation, courriel, idAdresse, bloc, toque, references);
    }

    // La valeur d'un parametre : la liste XML d'abord, la colonne ensuite (en-tete). Cle de la liste -> colonne du parametre -> colonne de
    // la demande d'edition.
    private static readonly (string Cle, string Colonne, string Edition)[] Reprises =
    [
        ("CODE_MAQUETTE", "PRMED_CODE_MAQUETTE", "DMNED_CODE_MAQUETTE"), ("CODE_PROCESSUS", "PRMED_CODE_PROCESSUS", "DMNED_CODE_PROCESSUS"),
        ("AFFICHER_AVANT_IMPRESSION", "PRMED_AFFICHER_AVANT_IMPRESSION", "DMNED_AFF_AVANT_IMPRESSION"),
        ("NOMBRE_EXEMPLAIRES", "PRMED_NOMBRE_EXEMPLAIRES", "DMNED_NOMBRE_EXEMPLAIRE"), ("RECTO_VERSO", "PRMED_RECTO_VERSO", "DMNED_RECTO_VERSO"),
        ("TYPE_PAPIER", "PRMED_TYPE_PAPIER", "DMNED_TYPE_PAPIER"), ("AGRAFAGE", "PRMED_AGRAFAGE", "DMNED_AGRAFAGE"),
        ("CODE_CFECP", "PRMED_CODE_CFECP", "DMNED_CODE_CFECP"),
        ("TRIBUNAL_DIGITAL_NATURE_DOC", "PRMED_TRIBUNAL_DIGITAL_NATURE_DOC", "DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"),
    ];

    private static readonly HashSet<string> Booleens = new(StringComparer.Ordinal)
        { "DMNED_AFF_AVANT_IMPRESSION", "DMNED_RECTO_VERSO", "DMNED_AGRAFAGE", "DMNED_IMPRESSION" };

    /// <summary>
    /// CONTROLE, avant toute ecriture : le parametre d'edition de chaque edition retenue existe (_GenererDemandeEdition le lit sans le
    /// verifier, PROC_DCA.cs:1302-1304 : un parametre absent fait echouer la validation dans RIG v2), et ce qu'il donne a sa demande. Rend
    /// les parametres lus par code, ou le refus de la premiere edition sans parametre, sur SA case « Sans ... » (en rouge a l'ecran : la
    /// cocher valide le depot sans cette edition). Les destinataires, eux, se lisent apres la facture (le client divers qu'elle cree
    /// n'existe qu'alors).
    /// </summary>
    // fix-ok: repasse du lot 47 (11/12/2026) -- un ecran qui a le TABLEAU des editions (ChampTableau) n'a plus de case « Sans ... » : le refus
    // d'un parametre absent se met sur le tableau, dont l'agent retire la ligne (parametre <paramref name="tableau"/>).
    internal static async Task<(IReadOnlyDictionary<string, ParametreLu>? Parametres, IssueGeste? Refus)> ParametresAsync(GesteEnCours geste,
        IEnumerable<EditionPrevue> retenues, CancellationToken ct, bool tableau = false)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct);
        string Colonne(string nom) => colonnes.Contains(nom) ? nom : $"NULL AS {nom}";
        var lus = new Dictionary<string, ParametreLu>(StringComparer.Ordinal);
        foreach (var prevue in retenues)
        {
            var code = prevue.Parametre;
            if (lus.ContainsKey(code)) continue;
            IssueGeste Absent() => tableau
                ? IssueGeste.Refuser(IssueGeste.Champ(Etape, ChampTableau, $"Le paramètre d'édition « {code} » n'existe pas dans la base du greffe : RIG v2 ne peut pas " +
                                                                           $"générer cette édition. Retirez sa ligne du tableau des éditions pour valider sans elle."))
                : IssueGeste.Refuser(IssueGeste.Champ(Etape, prevue.Case, ParametreAbsent(code, prevue.Case)));
            if (colonnes.Count == 0) return (null, Absent());
            string libelle, typeGeneration;
            bool numeroLrar;
            var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            await using (var r = await geste.LireAsync($"""
                SELECT PRMED_LIBELLE, {Colonne("PRMED_LISTE")}, {Colonne("PRMED_LIBELLE_DOCUMENT")}, {Colonne("PRMED_TYPE_GENERATION")},
                       {Colonne("PRMED_IMPRESSION")}, {Colonne("PRMED_NATURE_EDITION")}, {string.Join(", ", Reprises.Select(x => Colonne(x.Colonne)))}
                FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @code
                """, ct, new SqlParameter("@code", code)))
            {
                if (!await r.ReadAsync(ct)) return (null, Absent());
                var liste = FormeLigne.Texte(r, "PRMED_LISTE");
                string? DeListe(string cle) => Regex.Match(liste, $"\\b{cle}=\"([^\"]*)\"") is { Success: true } m ? m.Groups[1].Value : null;
                libelle = DeListe("LIBELLE_DOCUMENT") is { Length: > 0 } l ? l
                        : FormeLigne.Texte(r, "PRMED_LIBELLE_DOCUMENT") is { Length: > 0 } c ? c : FormeLigne.Texte(r, "PRMED_LIBELLE");
                typeGeneration = RelancesRsurv.TypeGeneration(FormeLigne.Texte(r, "PRMED_TYPE_GENERATION"), liste);
                numeroLrar = DeListe("NUMLRAR") is not null;
                foreach (var (cle, colonne, edition) in Reprises)
                    if (DeListe(cle) is { Length: > 0 } x) valeurs[edition] = x;
                    else if (r[colonne] is not DBNull and var v) valeurs[edition] = v;
                // L'impression et la nature : les colonnes du parametre (PROC_DCA.cs:1307-1310).
                if (r["PRMED_IMPRESSION"] is not DBNull and var impression) valeurs["DMNED_IMPRESSION"] = impression;
                if (r["PRMED_NATURE_EDITION"] is not DBNull and var nature) valeurs["DMNED_NATURE_EDITION"] = nature;
            }
            foreach (var cle in valeurs.Keys.Where(Booleens.Contains).ToList())
                valeurs[cle] = valeurs[cle] is string s ? s is "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase) : Convert.ToBoolean(valeurs[cle], CultureInfo.InvariantCulture);
            if (valeurs.TryGetValue("DMNED_NOMBRE_EXEMPLAIRE", out var n) && n is not null)
                valeurs["DMNED_NOMBRE_EXEMPLAIRE"] = Convert.ToInt16(n, CultureInfo.InvariantCulture);
            lus[code] = new ParametreLu(libelle, typeGeneration, valeurs) { NumeroLrar = numeroLrar };
        }
        return (lus, null);
    }

    /// <summary>
    /// Le numero de recommande d'une edition a sa creation (_insertLrar, DemandeEdition.cs:1163-1199) : un numero de la serie LRARN, annee
    /// 2000 (Numerotation.GenererLR(true), Numerotation.cs:124-145 ; NumerosSpeciaux.LettreRecommandeeAsync), cle calculee, sans espaces
    /// (:1182), et sa ligne LRAR_INFOS de type LRAR (LrarInfo.CreateLrarInfo, LrarInfo.cs:110-118 ; RIG_DEV : 3801_JLRAR 2C03473387166,
    /// LRARI_TYPE « LRAR »). Null si la numerotation ne le donne pas : RIG v2 laisse alors l'edition sans numero (GenererLR rend « »).
    /// </summary>
    // fix-ok: lettre recommandee sans numero (lot 6, 03/12/2026) -- cause mesuree : la version du lot 5 ecrivait DMNED_NUM_LRAR et
    // LTREC_NUM_RECOMMANDE vides, alors que RIG v2 numerote des la creation si le parametre porte NUMLRAR (DemandeEdition.cs:1145-1149 ;
    // JLRAR et LRAR_RCS de RIG_DEV : NUMLRAR=""). Banc EcransGeneresBaseCheck, numero vide reinjecte : 5 echecs (PROC_DAS
    // blocs 24 et 26, message et controles du numero) ; avec ce code : 0.
    // Lot 8 du plan-78e3a1ea (TRA-009, 20/12/2026) : la lettre SIMPLE de PROC_JLR (parametre JLR, NUMLR="") prend un numero de la serie LRN
    // et sa ligne LRAR_INFOS de type « LR » (GenererLR(false) ; RIG_DEV : 3801_JLR 2D01110143052, LRARI_TYPE « LR ») : avecAccuse = false.
    internal static async Task<string?> NumeroLrarAsync(GesteEnCours geste, CancellationToken ct, bool avecAccuse = true)
    {
        var n = await geste.AttribuerNumeroAsync(new DemandeNumero(avecAccuse ? "LRARN" : "LRN", NumerosSpeciaux.AnneeLettresRecommandees), ct);
        if (n.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(n.Numero)) return null;
        var numero = FinitionV2.LettreRecommandee(n.Numero).Replace(" ", "", StringComparison.Ordinal);
        if (numero.Length == 0) return null;
        await geste.EcrireAsync("INSERT INTO edi.LettreRecommandee (Numero, TypeLettre, EstAvecAccuse) VALUES (@n, @t, @a)", ct, new SqlParameter("@n", numero),
            new SqlParameter("@t", avecAccuse ? "LRAR" : "LR"), new SqlParameter("@a", avecAccuse));
        return numero;
    }

    /// <summary>Ce que la lettre porte (son destinataire, son dossier, ses references). <see cref="NumeroLrarAsync"/> a deja ecrit la ligne de son numero : elle est completee ; sans
    /// numero, la lettre est une ligne neuve. RIG v2 tenait deux lignes pour une lettre, l'envoi et le suivi.</summary>
    internal static async Task LettreAsync(GesteEnCours geste, string? numero, IReadOnlyDictionary<string, object?> lettre, CancellationToken ct)
    {
        if (numero is null) { await geste.InsererAsync("edi.LettreRecommandee", "Id", new Dictionary<string, object?>(lettre), ct); return; }
        var valeurs = lettre.ToArray();
        await geste.EcrireAsync($"UPDATE edi.LettreRecommandee SET {string.Join(", ", valeurs.Select((v, i) => $"{v.Key} = @v{i}"))} WHERE Numero = @numero AND TypeLettre IS NOT NULL", ct,
            [new SqlParameter("@numero", numero), .. valeurs.Select((v, i) => new SqlParameter($"@v{i}", v.Value ?? DBNull.Value))]);
    }

    /// <summary>Le refus d'un parametre d'edition absent de la base du greffe, sur la case qui retire l'edition.</summary>
    internal static string ParametreAbsent(string code, string caseSans)
        => $"Le paramètre d'édition « {code} » n'existe pas dans la base du greffe : RIG v2 ne peut pas générer cette édition. " +
           $"Cochez « {caseSans} » pour valider le dépôt sans elle.";

    /// <summary>
    /// ECRIT les editions <paramref name="editions"/> du dossier <paramref name="dossier"/> dans la file des editions, dans l'ordre du tableau
    /// des editions (en-tete) : l'INFO_DESTINATAIRE de chaque envoi, puis chaque demande d'edition, avec ce que son parametre lu
    /// (<paramref name="parametres"/>, ParametresAsync) lui donne ; <paramref name="file"/> est la file differee (FileDifferee) des editions
    /// differees. Rend les editions ecrites. <paramref name="dossier"/> null : une demande sans dossier (une inscription d'endettement) --
    /// chaque edition porte alors sa Source et son LibelleSource, et aucun numero (DMNED_LES_NUMEROS vide, comme RIG_DEV).
    /// </summary>
    internal static async Task<IReadOnlyList<EditionEcrite>> EcrireAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs? dossier,
        IReadOnlyList<EditionPrevue> editions, IReadOnlyDictionary<string, ParametreLu> parametres, string file, CancellationToken ct)
    {
        // Les destinataires que l'agent a remplaces dans le tableau des editions (ChampTableau), controles avant toute ecriture.
        editions = await DestinatairesDuTableauAsync(geste, editions, ct);
        var infos = await EditionsV2.ColonnesAsync(geste, "v2.INFO_DESTINATAIRE", ct);
        var partages = new Dictionary<(string, int), int>();
        var ecrites = new List<EditionEcrite>();
        foreach (var p in Ordonner(editions))
        {
            var e = parametres[p.Parametre];
            var autres = new Dictionary<string, object?>(e.Valeurs, StringComparer.OrdinalIgnoreCase)
            {
                ["DMNED_LIBELLE_SOURCE"] = p.LibelleSource ?? dossier?.Numero, ["DMNED_LES_NUMEROS"] = dossier?.Numero,
                ["DMNED_TYPE_DOCUMENT"] = p.TypeDocument,
            };
            if (!autres.ContainsKey("DMNED_TYPE_PAPIER")) autres["DMNED_TYPE_PAPIER"] = "NORMAL";
            if (p.Imprimer is { } impression) autres["DMNED_IMPRESSION"] = impression;
            if (p.AvantImpression is { } avant) autres["DMNED_AFF_AVANT_IMPRESSION"] = avant;
            if (p.Type == TypeEdition.Aucune) { autres["DMNED_IMPRESSION"] = false; autres["DMNED_AFF_AVANT_IMPRESSION"] = false; }
            if (p.Destinataire is { } d)
            {
                autres["DMNED_TYPE_DESTINATAIRE"] = "LIBRE";
                autres["DMNED_DESIGNATION_DESTINATAIRE"] = d.Designation;
                autres["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = d.Bloc;
                autres["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = d.Courriel;
                if (infos.Count > 0 && d.IdAdresse is { } adresse)
                {
                    var cle = (p.Partage ?? $"#{ecrites.Count}", d.IdClient);
                    if (!partages.TryGetValue(cle, out var info))
                        partages[cle] = info = await geste.InsererAsync("v2.INFO_DESTINATAIRE", "INFDS_ID_INFDS", new Dictionary<string, object?>
                        {
                            ["INFDS_NOM_DESTINATAIRE"] = d.Designation, ["INFDS_CLIENT"] = false, ["INFDS_TRANSMISSION"] = "IMP",
                            ["INFDS_FORMAT_NON_STRUCTURE"] = false, ["INFDS_LOT_PRET"] = false, ["INFDS_LOT_TRANSMIS"] = false,
                            ["INFDS_BLOC_ADRESSE"] = $"{d.Designation}|{d.Bloc}", ["INFDS_ID_ADRBS"] = adresse, ["INFDS_ID_CLIEN"] = d.IdClient,
                            ["INFDS_REFERENCES_CLIENT"] = d.References,
                        }.Where(v => infos.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
                    autres["DMNED_ID_INFDS"] = info;
                }
            }
            else autres["DMNED_DESIGNATION_DESTINATAIRE"] = DocumentInterne;
            if (p.TypeDestinataire is { } typeDestinataire) autres["DMNED_TYPE_DESTINATAIRE"] = typeDestinataire;
            foreach (var (colonne, valeur) in p.Colonnes ?? new Dictionary<string, object?>()) autres[colonne] = valeur;
            var libelle = p.LibelleDocument ?? e.Libelle;
            // Le numero de recommande d'une edition qui emporte sa lettre, tire a sa creation si son parametre porte NUMLRAR (NumeroLrarAsync).
            var numeroLrar = p.LettreRecommandee is not null && e.NumeroLrar ? await NumeroLrarAsync(geste, ct) : null;
            if (numeroLrar is not null) autres["DMNED_NUM_LRAR"] = numeroLrar;
            // La source : celle que la procedure pose (une inscription), la demande (l'edition LRAR_RCS d'un refus DCA en recommande,
            // _DoAddDemandeEditionLRAR, PROC_DCA.cs:1279-1280), le dossier, ou le non-inscrit d'un depot de beneficiaires
            // (PROC_DASBEN._GenererDemandeEdition, PROC_DASBEN.cs:1363-1370).
            var (entite, idSource) = p.Source is { } posee ? (posee.Entite, posee.Valeur)
                : p.SourceDemande ? ("DEMANDE", p.IdDemande.ToString(CultureInfo.InvariantCulture))
                : dossier is not null ? (dossier.EstDossier ? "DOSSIER_RCS" : "NON_INSCRIT", dossier.Id.ToString(CultureInfo.InvariantCulture))
                : throw new InvalidOperationException($"L'édition {p.Parametre} d'une demande sans dossier n'a pas de source (EditionPrevue.Source).");
            var id = await EditionsV2.DemandeEditionAsync(geste, p.IdDemande, EditionsV2.SansParametre(libelle, e.TypeGeneration), libelle,
                entite, idSource, p.Type == TypeEdition.Differe && file.Length > 0 ? file : null, null, ct, autres);
            if (p.LettreRecommandee is { } lettre)
                await LettreAsync(geste, numeroLrar, new Dictionary<string, object?>(lettre) { ["IdEdition"] = id }, ct);
            ecrites.Add(new EditionEcrite(id, libelle, p.Destinataire?.Designation ?? DocumentInterne)
                { Recommandee = p.LettreRecommandee is not null, NumeroLrar = numeroLrar });
        }
        return ecrites;
    }

    // ------------------------------------------------------------ LE TABLEAU DES EDITIONS (repasse du lot 47, 11/12/2026)

    /// <summary>
    /// LE TABLEAU DES EDITIONS DE RIG v2 (TableauEditionLot2, Outils\DLL\RigTableauEditionLot2 ; ouvert a la validation par le moteur,
    /// Processus.moteur.cs:1374-1392) dans l'etape « Éditions », a la place des cases « Sans ... » : une ligne par edition -- le document,
    /// son destinataire, son envoi (la file differee, immediate, sans impression) --, que « Vérifier » pose (ResultatGeste.Propositions) et que
    /// l'agent modifie avant « Créer » comme dans RIG v2 : il RETIRE une ligne (menu « Supprimer l'édition », TableauEditionLot2.Designer.cs:
    /// 396) ou REMPLACE son destinataire par l'abrege d'un client du greffe (« Supprimer tous les destinataires et en choisir d'autres », :364 ;
    /// TabEditLot2Destinataires). Vide : toutes les editions calculees, a leurs destinataires. Le libelle du document et son envoi ne se
    /// changent pas ici (une ligne changee est refusee en rouge) ; une ligne ajoutee non plus (« Ajouter une édition », :388 : la V3 ne
    /// choisit pas un parametre d'edition a la main).
    /// La valeur est celle d'une liste editable (TypeChamp.ListeEditable, ListeEditable.tsx) : un tableau JSON, une ligne par objet, une cle par
    /// colonne, plus le code du parametre (« code », « id ») et le destinataire propose, que l'ecran garde sans les montrer.
    /// </summary>
    internal const string ChampTableau = "Tableau des éditions";

    // fix-ok: mesure du lot 47 du plan-0b5d53ce (11/12/2026) -- la case « Imprimer » du tableau (TabEditLot2Document, DMNED_IMPRESSION) :
    // la facture des DCA D2632700087, D2633600131 et D2633600138 de RIG_DEV porte DMNED_IMPRESSION = 0, celle de D2612700009 = 1 -- l'agent
    // la decoche ; la V3 l'imposait (celle du parametre), sans colonne pour la changer.
    internal const string ColonneDocument = "Document", ColonneDestinataire = "Destinataire", ColonneEnvoi = "Envoi", ColonneImprimer = "Imprimer";

    /// <summary>Les colonnes du tableau, dans l'ordre du descripteur (Champ.ListeEditable).</summary>
    internal static readonly string[] ColonnesTableau = [ColonneDocument, ColonneDestinataire, ColonneEnvoi, ColonneImprimer];

    private const string CleCode = "code", CleId = "id", ClePropose = "propose";

    /// <summary>Une ligne lue du tableau : le code du parametre, le document, le destinataire saisi et celui que « Vérifier » a propose, l'envoi,
    /// « Imprimer » (« oui », « non » ; vide : celle de la procedure).</summary>
    private sealed record LigneTableau(string Code, string Document, string Destinataire, string Propose, string Envoi, string Imprimer);

    /// <summary>Les lignes du tableau saisi ; null s'il est vide (toutes les editions calculees).</summary>
    private static List<LigneTableau>? Tableau(GesteEnCours geste)
    {
        var valeur = (geste.Valeur(Etape, ChampTableau) ?? "").Trim();
        if (valeur.Length == 0) return null;
        var lignes = new List<LigneTableau>();
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(valeur);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array) return lignes;
            foreach (var o in doc.RootElement.EnumerateArray())
            {
                if (o.ValueKind != System.Text.Json.JsonValueKind.Object) continue;
                string Lu(string cle) => o.TryGetProperty(cle, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";
                lignes.Add(new LigneTableau(Lu(CleCode), Lu(ColonneDocument), Lu(ColonneDestinataire), Lu(ClePropose), Lu(ColonneEnvoi),
                                            Lu(ColonneImprimer).ToLowerInvariant()));
            }
        }
        catch (System.Text.Json.JsonException) { lignes.Add(new LigneTableau("", valeur, "", "", "", "")); }
        return lignes;
    }

    /// <summary>L'envoi d'une edition, tel que le tableau le montre : la file differee, immediate, ou sans impression (_eTypeEdition).</summary>
    private static string Envoi(EditionPrevue p, string fileDifferee) => p.Type switch
    {
        TypeEdition.Aucune => "sans impression",
        TypeEdition.Differe when fileDifferee.Length > 0 => $"file {fileDifferee}",
        _ => "immédiate",
    };

    /// <summary>
    /// « Vérifier » pose le tableau des editions de RIG v2 (si l'agent ne l'a pas deja rempli) : les editions <paramref name="prevues"/>
    /// retenues, dans l'ordre du tableau (Ordonner), leur libelle (celui du parametre lu, <paramref name="parametres"/>, ou celui que la
    /// procedure pose), leur destinataire -- un client a facturer pas encore cree porte le nom que la facture lui donnera -- et leur envoi
    /// (<paramref name="fileDifferee"/> : la file des editions differees).
    /// </summary>
    internal static void ProposerTableau(GesteEnCours geste, IReadOnlyList<EditionPrevue> prevues, IReadOnlyDictionary<string, ParametreLu> parametres,
                                         string fileDifferee)
    {
        if (Tableau(geste) is not null) return;
        var lignes = Ordonner(prevues).Where(p => p.Type != TypeEdition.Aucune).Select(p => new Dictionary<string, string>
        {
            [CleId] = p.Parametre, [CleCode] = p.Parametre,
            [ColonneDocument] = p.LibelleDocument ?? (parametres.TryGetValue(p.Parametre, out var e) ? e.Libelle : p.Parametre),
            [ColonneDestinataire] = p.Destinataire?.Designation ?? DocumentInterne, [ClePropose] = p.Destinataire?.Designation ?? DocumentInterne,
            [ColonneEnvoi] = Envoi(p, fileDifferee),
            [ColonneImprimer] = Imprime(p, parametres) ? "oui" : "non",
        });
        geste.Proposer(Etape, ChampTableau, "[\n" + string.Join(",\n", lignes.Select(l => System.Text.Json.JsonSerializer.Serialize(l, JsonTableau))) + "\n]");
    }

    /// <summary>« Imprimer » d'une edition avant que l'agent n'y touche : celle que la procedure pose (EditionPrevue.Imprimer), sinon celle du
    /// parametre d'edition (PRMED_IMPRESSION, reprise dans DMNED_IMPRESSION), sinon oui (CreateDemandeEdition, DemandeEdition.cs:578).</summary>
    private static bool Imprime(EditionPrevue p, IReadOnlyDictionary<string, ParametreLu> parametres)
        => p.Imprimer ?? (parametres.TryGetValue(p.Parametre, out var e) && e.Valeurs.TryGetValue("DMNED_IMPRESSION", out var v) && v is bool b ? b : true);

    private static readonly System.Text.Json.JsonSerializerOptions JsonTableau =
        new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Le refus d'une ligne du tableau : le champ « Éditions › Tableau des éditions » en rouge, et son message.</summary>
    private static IssueGeste RefusTableau(string message) => IssueGeste.Refuser(IssueGeste.Champ(Etape, ChampTableau, message));

    /// <summary>
    /// CONTROLE du tableau saisi, avant toute ecriture : chaque ligne designe une edition calculee (<paramref name="prevues"/>, son code), une
    /// seule fois ; son document et son envoi sont ceux que RIG v2 calcule (<paramref name="parametres"/>) ; un destinataire change est
    /// l'abrege d'un client actif du greffe, et pas sur un document interne (RIG v2 n'y met aucun destinataire). Rend le refus, ou null.
    /// </summary>
    internal static async Task<IssueGeste?> ControlerTableauAsync(GesteEnCours geste, IReadOnlyList<EditionPrevue> prevues,
        IReadOnlyDictionary<string, ParametreLu> parametres, CancellationToken ct)
    {
        if (Tableau(geste) is not { } lignes) return null;
        var parCode = prevues.Where(p => p.Type != TypeEdition.Aucune).GroupBy(p => p.Parametre).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var vus = new HashSet<string>(StringComparer.Ordinal);
        foreach (var l in lignes)
        {
            if (l.Code.Length == 0 || !parCode.TryGetValue(l.Code, out var p))
                return RefusTableau($"La ligne « {(l.Document.Length > 0 ? l.Document : "vide")} » n'est pas une édition que RIG v2 calcule pour ce geste : la V3 n'ajoute pas " +
                                    "d'édition à la main (« Ajouter une édition » du tableau de RIG v2) ; retirez cette ligne, ou videz le tableau pour reprendre les éditions calculées.");
            if (!vus.Add(l.Code))
                return RefusTableau($"L'édition « {l.Document} » est deux fois dans le tableau : retirez l'une des deux lignes.");
            var document = p.LibelleDocument ?? (parametres.TryGetValue(p.Parametre, out var e) ? e.Libelle : p.Parametre);
            if (l.Document != document)
                return RefusTableau($"Le document « {l.Document} » ne se renomme pas : c'est « {document} » (son paramètre d'édition {p.Parametre}). Remettez son libellé, ou retirez la ligne.");
            if (l.Imprimer is not ("" or "oui" or "non"))
                return RefusTableau($"« Imprimer » de l'édition « {document} » vaut « {l.Imprimer} » : écrivez « oui » ou « non », comme la case du tableau de RIG v2.");
            if (l.Destinataire.Length == 0)
                return RefusTableau($"L'édition « {document} » n'a pas de destinataire : remettez « {l.Propose} », saisissez l'abrégé d'un client, ou retirez la ligne.");
            if (l.Destinataire == l.Propose) continue;
            if (l.Propose == DocumentInterne)
                return RefusTableau($"« {document} » est un document interne : RIG v2 ne lui donne pas de destinataire. Remettez « {DocumentInterne} », ou retirez la ligne.");
            if (await ClientParAbregeAsync(geste, l.Destinataire, ct) is null)
                return RefusTableau($"« {l.Destinataire} » n'est pas l'abrégé d'un client actif du greffe : l'édition « {document} » ne peut pas lui être adressée.");
        }
        return null;
    }

    /// <summary>Le client actif d'abrege <paramref name="abrege"/> (TabEditLot2Destinataires : la recherche d'un client) ; null sinon.</summary>
    private static async Task<int?> ClientParAbregeAsync(GesteEnCours geste, string abrege, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) c.Id FROM fac.ClientNomme AS c WHERE c.Abrege = @a AND ISNULL(c.Statut, 'A') <> 'S' ORDER BY c.Id", ct,
            new SqlParameter("@a", abrege));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>Ce que l'agent a change dans le tableau, applique aux editions a ecrire : un destinataire remplace (un abrege de client a la
    /// place du destinataire propose : le destinataire est ce client, AjouterAdresse ; l'envoi partage reste celui de l'edition) et « Imprimer »
    /// (DMNED_IMPRESSION, la case du tableau de RIG v2).</summary>
    private static async Task<IReadOnlyList<EditionPrevue>> DestinatairesDuTableauAsync(GesteEnCours geste, IReadOnlyList<EditionPrevue> editions, CancellationToken ct)
    {
        if (Tableau(geste) is not { } lignes) return editions;
        var parCode = lignes.Where(l => l.Code.Length > 0).GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var resultat = new List<EditionPrevue>();
        foreach (var p in editions)
        {
            var e = p;
            if (parCode.TryGetValue(p.Parametre, out var l))
            {
                if (p.Destinataire is not null && l.Destinataire.Length > 0 && l.Destinataire != l.Propose
                    && await ClientParAbregeAsync(geste, l.Destinataire, ct) is { } idClient
                    && await DestinataireAsync(geste, idClient, p.Destinataire.References, ct) is { } choisi)
                    e = e with { Destinataire = choisi };
                if (l.Imprimer is "oui" or "non") e = e with { Imprimer = l.Imprimer == "oui" };
            }
            resultat.Add(e);
        }
        return resultat;
    }

    /// <summary>L'ordre du tableau des editions (en-tete) : par destinataire, dans l'ordre ou chacun apparait, l'ordre de la procedure dans
    /// chacun ; les documents internes ensuite.</summary>
    internal static IEnumerable<EditionPrevue> Ordonner(IReadOnlyList<EditionPrevue> editions)
    {
        var rangs = new Dictionary<int, int>();
        foreach (var e in editions)
            if (e.Destinataire is { } d && !rangs.ContainsKey(d.IdClient)) rangs[d.IdClient] = rangs.Count;
        return editions.Select((e, i) => (e, i))
            .OrderBy(x => x.e.Destinataire is { } d ? rangs[d.IdClient] : int.MaxValue).ThenBy(x => x.i).Select(x => x.e);
    }

    /// <summary>Le compte rendu du message du geste : les libelles des editions mises dans la file.</summary>
    internal static string Message(IReadOnlyList<EditionEcrite> ecrites)
        => ecrites.Count == 0 ? "aucune édition (toutes décochées)" : $"éditions mises dans la file : {string.Join(", ", ecrites.Select(e => e.Libelle))}";

    /// <summary>Les lignes du journal des gestes : une par edition mise dans la file (famille « demande », comme la file des editions).</summary>
    internal static IEnumerable<TraceGeste> Traces(IReadOnlyList<EditionEcrite> ecrites) => ecrites.Select(e =>
        new TraceGeste("demande", $"l'édition n° {e.Id.ToString(CultureInfo.InvariantCulture)} « {e.Libelle} »", e.Id.ToString(CultureInfo.InvariantCulture),
            "a cree", null, new Dictionary<string, string> { ["Destinataire"] = e.Destinataire }));
}
