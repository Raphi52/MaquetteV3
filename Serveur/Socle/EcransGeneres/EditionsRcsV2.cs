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
///   - l'agent DECOCHE dans ce tableau ce qu'il ne veut pas produire : la V3 a une case « Sans ... » par edition dans l'etape « Éditions »
///     (EditionPrevue.Case), lue par Retenues.
/// NON REPRIS (nommes) : DMNED_PARAMETRE_GENERATION, le XML des parametres que le service d'edition fabrique s'il manque (comme EditionsV2) ;
/// le groupe d'impression et l'imprimante que la validation du tableau attribue (ValiderNumGroupeParImprimante : la demande reste sans
/// groupe, comme celles d'EditionsEvenementV2) ; la case « imprimer » du tableau (l'impression est celle du parametre) ; l'envoi par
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
        /// DemandeEdition.cs:1788-1792), ses colonnes LTREC_* : ecrite APRES l'edition, liee a elle (LTREC_ID_DMNED) avec le numero de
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

    /// <summary>Les editions que l'agent n'a pas decochees (case « Sans ... » de l'etape « Éditions »).</summary>
    internal static IEnumerable<EditionPrevue> Retenues(GesteEnCours geste, IEnumerable<EditionPrevue> prevues)
        => prevues.Where(p => !Coche(geste.Valeur(Etape, p.Case)));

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
        await using (var r = await geste.LireAsync("SELECT LTRIM(RTRIM(CONCAT(c.Nom, ' ', c.Prenom))) AS Designation, c.Email FROM rec.Client AS c WHERE c.Id = @c",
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
            FROM rec.ClientAdresse AS ca JOIN rec.Adresse AS a ON a.Id = ca.IdAdresse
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
    internal static async Task<(IReadOnlyDictionary<string, ParametreLu>? Parametres, IssueGeste? Refus)> ParametresAsync(GesteEnCours geste,
        IEnumerable<EditionPrevue> retenues, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct);
        string Colonne(string nom) => colonnes.Contains(nom) ? nom : $"NULL AS {nom}";
        var lus = new Dictionary<string, ParametreLu>(StringComparer.Ordinal);
        foreach (var prevue in retenues)
        {
            var code = prevue.Parametre;
            if (lus.ContainsKey(code)) continue;
            IssueGeste Absent() => IssueGeste.Refuser(IssueGeste.Champ(Etape, prevue.Case, ParametreAbsent(code, prevue.Case)));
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
    internal static async Task<string?> NumeroLrarAsync(GesteEnCours geste, CancellationToken ct)
    {
        var n = await geste.AttribuerNumeroAsync(new DemandeNumero("LRARN", NumerosSpeciaux.AnneeLettresRecommandees), ct);
        if (n.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(n.Numero)) return null;
        var numero = FinitionV2.LettreRecommandee(n.Numero).Replace(" ", "", StringComparison.Ordinal);
        if (numero.Length == 0) return null;
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.LRAR_INFOS", ct);
        if (colonnes.Count > 0)
            await geste.EcrireAsync($"INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE{(colonnes.Contains("LRARI_SLN_CITATION") ? ", LRARI_SLN_CITATION" : "")}) " +
                                    $"VALUES (@n, 'LRAR'{(colonnes.Contains("LRARI_SLN_CITATION") ? ", 0" : "")})", ct, new SqlParameter("@n", numero));
        return numero;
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
            {
                var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.LETTRE_RECOMMANDEE", ct);
                await geste.InsererAsync("v2.LETTRE_RECOMMANDEE", "LTREC_ID_LTREC",
                    new Dictionary<string, object?>(lettre) { ["LTREC_ID_DMNED"] = id, ["LTREC_NUM_RECOMMANDE"] = numeroLrar }
                        .Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            }
            ecrites.Add(new EditionEcrite(id, libelle, p.Destinataire?.Designation ?? DocumentInterne)
                { Recommandee = p.LettreRecommandee is not null, NumeroLrar = numeroLrar });
        }
        return ecrites;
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
