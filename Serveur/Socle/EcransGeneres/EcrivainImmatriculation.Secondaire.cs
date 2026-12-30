using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

internal sealed partial class EcrivainImmatriculation
{
    /// <summary>
    /// « Immatriculation secondaire d'une société » (PROC_IMMATSEC) : « Valider la formalité » d'une immatriculation SECONDAIRE de société commerciale
    /// (processus B2 de RIG v2, MODELE_PROCESSUS 967, catégorie 847, CTGR_CREATION_DOSSIER 1 : le dossier naît de la formalité) -- une société
    /// immatriculée dans un autre greffe ouvre un établissement secondaire dans le ressort -- depuis une demande reçue ou comme une formalité neuve du
    /// guichet ; sa réclamation, sa mise en attente et son refus. Plan-0b5d53ce, lot 34 (10/12/2026). Classe imbriquée de EcrivainImmatriculation :
    /// elle en reprend les contrôles (SIREN, forme juridique, adresses), la demande reçue, la réponse à une réclamation et la décision (DeciderAsync),
    /// sous le code B2. La transformation d'une B2 en immatriculation principale (MB2B1) est une variante du transfert de l'écran « Immatriculation
    /// d'une société » (EcrivainImmatriculation.JouerAsync, case « Transformation d'une immatriculation secondaire du greffe »).
    ///
    /// SOURCE (ancien RIG) : les 28 étapes du modèle 967 (1GDMN1, 1CLIENTN, 1RBC, 2RIPM_1 obligatoire, ETB_SIEGE2, ETB_PCPEC, 2RMOB_1, 4R1, 4RBOD,
    /// 4RNOT_XML, 5RCR_1, 9RMJ01, 9RMJ21, 9INF_RIS, RCSIMPMS1, REJETRCS, RCSIMPMSR1...) et ce qu'une B2 VALIDEE a écrit, table par table, relevés dans
    /// RIG_DEV le 09/12/2026 par le chef conv-687 (script lot34\q-b2-rigdev.sql, sortie q-b2-rigdev.txt) : la demande 7029120 (D2608300552, NOW
    /// CONNECTED J00227779915, dossier 214673, action 1549749, facture 26-019153) et le profil des 371 B2 validées depuis 2025. Les annonces BODACC :
    /// VB6\Bin Ult\ULT_CPETIOT\ULT_GERBODIMR.cls:505-506 -- la colonne du type BODACC d'un évènement se construit sur le type RCS du dossier
    /// (« R_CODEEVENEM_BODACC_P » & TypeInscrit & Right(TypeRCS, 1), soit CODE_EVENEMENT_RCS.R_CODEEVENEM_BODACC_PM2 pour un B2, _PM2_AP après une
    /// annonce préalable) -- et :529-531 -- un évènement sans type est retiré, sans aucun type pas d'annonce. La facture d'une modification B2 (pas
    /// de cette formalité) : ULT_EHEURTIER\ULT_EHEURTIER_AP\ULT_PM2TYPFACT.cls:99-166.
    ///
    /// CE QUE « Valider la formalité » CONTROLE (avant toute écriture ; un refus met le champ en rouge, toutes les erreurs à la fois) :
    ///   1. la demande, si un numéro est saisi : une B2 du greffe, ni validée, ni refusée, ni supprimée ; la date d'arrivée, pas après le jour ;
    ///   2. le SIREN (ULT_G1SIR02.cls:61-125) et qu'aucun dossier du greffe ne le porte (un établissement de plus d'une société déjà immatriculée ici
    ///      est une modification) ; la date d'immatriculation, pas après le jour ;
    ///   3. l'entreprise (2RIPM_1, obligatoire) : dénomination et forme juridique, la forme connue de FORME_JURIDIQUE_UTI ;
    ///   4. l'immatriculation principale (ETB_SIEGE2 : le siège hors ressort HRM) : le greffe sur quatre chiffres, autre que celui de la base, et
    ///      l'adresse du siège (voie, code postal sur cinq chiffres, commune) ;
    ///   5. l'établissement secondaire (ETB_PCPEC) : son adresse complète, la date de début d'activité (sans borne : 23/04/2026 pour la B2 validée
    ///      le 24/03/2026) ; l'activité déclarée ;
    ///   6. le client à facturer (1CLIENTN, obligatoire) et la facture (FacturationV2.PreparerAsync).
    ///
    /// CE QUE LA VALIDATION ECRIT (9RMJ01), au mot près de la demande 7029120 :
    ///   - les numéros : d'arrivée RA1 (celui de l'action de la demande reçue, sinon nouveau), de gestion RGB (type B2 : 2026B00882), chronologique
    ///     RC1 (F26/009789) ; ni dépôt (0 des 371 B2 validées depuis 2025), ni casier judiciaire, ni dirigeant (2 dirigeants pour 371 B2) ;
    ///   - l'ENTREPRISE (SIREN, PM, dénomination, forme, sigle, NAF, état 3, au siège hors ressort) ; le DOSSIER (type B2, motif 5 -- 369 des 371 --,
    ///     état 1, état info 1, VAX 0101, sans date de première immatriculation) ; l'INSCRIT PM (dénomination, sigle, forme, associé unique, BODACC à
    ///     publier ; ni durée, ni clôture, ni capital : INSCRIT_PM 136474) ;
    ///   - le siège hors ressort HRM (rang 1, catégorie S, sans état CFE, au greffe de l'immatriculation principale, sans action : 369 sur 371) et
    ///     l'établissement secondaire EC (rang 1, catégorie ES, état CFE O, création C, exploitation D, sans NIC, au greffe, lié à l'action, avec son
    ///     activité : 274 des 371 EC sont créés par l'action) ;
    ///   - l'ACTION B2, son inscription S (secondaire, envoi INPI), ses évènements ISCRB « Immatriculation secondaire du <début> » (non objet du dépôt)
    ///     puis OETSC « Ouverture d'un nouvel éts établissement (création) du <début> » (objet du dépôt), et leurs mentions (non diffusables, numéro =
    ///     le chronologique) -- 304 ISCRB et 275 OETSC sur 371 ;
    ///   - la DEMANDE validée (V, dossier, action, numéro indicatif = le numéro de gestion, numéros « chrono- » : « F26/009789- ») ;
    ///   - la FACTURE (RCSIMPMS1) : le titre 21-RCIPM « PM <dénomination> », l'immatriculation secondaire 21-40, la mise à jour des renseignements
    ///     21-47 et la notification 21-49 au greffe principal (347 des 347 B2 validées et facturées depuis 2025, aux codes 24- et 26- de la période) ;
    ///     les frais des réclamations (21-RCREJ et sa composition, 80 sur 347) ;
    ///   - les éditions (RIG_DEV, 371 B2) : EFORMA1_1_IMP (rang 1, différée), FACT_3_IMP (rang 2), KBISXML_1_PDF (rang 4, quatre exemplaires) et la
    ///     notification ANOTIF_1_IMP au greffe de l'immatriculation principale (rang 6, non différée, règle NOTIF_IG : 368 sur 370) ;
    ///   - l'annonce BODACC selon la règle de RIG v2 (ULT_GERBODIMR.cls:505, :529-531), LUE à la validation (AnnoncesB2Async) : ISCRB et OETSC
    ///     n'ont pas de type pour un dossier B2 (R_CODEEVENEM_BODACC_PM2 et _PM2_AP vides dans la copie de RIG_DEV, 10/12/2026), donc pas
    ///     d'annonce -- 0 pour 7029120 ; un greffe dont la table leur en donne un voit « Origine du fonds » en rouge : la V3 n'écrit pas cette
    ///     annonce-là d'une B2, elle ne la tait pas.
    ///
    /// LA RECLAMATION, LA MISE EN ATTENTE ET LE REFUS : ceux d'une B1_C (DeciderAsync), sous le code B2 ; le refus facture le titre RCRET avec sa
    /// composition (24-RCRET, 24-1, 806 et 24-9 : 45, 43, 46 et 33 des 46 B2 refusées depuis 2025), après les frais des réclamations ; ses lettres
    /// sont celles d'une B1_C (ARECLAREJ_9_IMP, ARECLARET_23/22/24_IMP, FACT_3_IMP rang 8, ILRARRET_1_IMP rang 9 : 49 refus B2 depuis 2025).
    ///
    /// PAR LOT : la route /lots joue chaque ligne par ce même écrivain (une ligne, une B2, résultat ligne par ligne). L'écran ne déclare pas de champ
    /// de reprise : la saisie que le guichet unique pose dans une B2 (rcs.SaisieDemande) n'a pas été relevée -- aucune B2 ouverte avec sa saisie dans RIG_DEV ni
    /// dans la copie de dev (requête lot34\q11.sql du 10/12/2026) ; chaque ligne porte donc ses champs obligatoires.
    ///
    /// NON REPRIS (nommés, le message du geste les répète) : l'immatriculation secondaire par ACHAT (ISACB/OETSA et IEPAB, 28 des 371 : l'acte de vente, l'ancien propriétaire,
    /// le prix et les oppositions de son annonce BODACC A0004) -- refusée par son nom à « Origine du fonds ». La LOCATION-GÉRANCE et les autres reprises (ISLGB puis OETSL, 21-55) et
    /// l'ÉTABLISSEMENT PRINCIPAL d'une société dont le siège est ailleurs (IEPCB, IEPLG ; ESM, annonce B0003, taxe 833) : lot 21 du plan-9ec7f16d (23/12/2026). Les 43 annonces des 371 B2 validées de RIG_DEV
    /// viennent de ces cas-là, par le type BODACC B2 de leurs évènements (CODE_EVENEMENT_RCS, copie de RIG_DEV du 04/12/2026) : B0003
    /// « Modification diverses PM » ×24 = le type PM2 d'IEPCB (19) et d'IEPLG (5), l'établissement principal ; A0004 « Achat ou immat par achat
    /// PM » ×16 = celui d'ISACB, OETSA et IEPAB, l'achat ; A0023 « Confirmatif immat achat » ×3 = le PM2_AP d'IEPAB, l'achat après une annonce
    /// préalable (28 actions d'achat pour 19 annonces : le lien annonce par annonce n'est pas relevé dans RIG_DEV). ISLGB et OETSL, la
    /// location-gérance, n'ont pas de type : pas d'annonce. Le passage CFE (étapes RM0) et la réponse au guichet unique ; les mentions libres (2RMOB_1 : NODET 15, AIRM 4, AAAAC 3).
    /// </summary>
    internal sealed class ImmatriculationSecondaire : IEcrivainEcran
    {
        internal const string NomEcranSecondaire = "Immatriculation secondaire d'une société";

        // Les étapes et champs du descripteur PROC_IMMATSEC (Pont/EcransGeneres/Formalites.cs), au mot près. « Demande reçue », « Dossier RCS »,
        // « Entreprise », « Activité », « Facturation », « Éditions » et « Réclamation ou refus » sont celles de l'immatriculation d'une société.
        internal const string EtapePrincipale = "Immatriculation principale", EtapeEtablissement = "Établissement secondaire";
        internal const string ChampGreffePrincipal = "Greffe de l'immatriculation principale", ChampSiegeVoie = "Siège — voie",
                              ChampSiegeCp = "Siège — code postal", ChampSiegeCommune = "Siège — commune", ChampOrigine = "Origine du fonds",
                              OrigineCreation = "Création", OrigineAchat = "Achat", OrigineLocation = "Location-gérance",
                              ChampRole = "Rôle de l'établissement", RoleSecondaire = "Secondaire", RolePrincipal = "Principal (siège dans un autre ressort)",
                              RoleTransfere = "Principal, transféré du siège", ChampAncienNic = "NIC de l'ancien établissement principal";

        /// <summary>L'origine du fonds (ORIGINE_FONDS) : un fonds repris autrement que par achat s'immatricule par ISLGB puis OETSL (TUP, AQF et APAF dans RIG_DEV).</summary>
        private static readonly Dictionary<string, string> CodesOrigine = new(StringComparer.Ordinal)
        {
            [OrigineCreation] = "C", [OrigineLocation] = "LG", ["Apport partiel d'actif"] = "APAF", ["Fusion"] = "AQF", ["Transmission universelle du patrimoine"] = "TUP",
        };

        /// <summary>Les évènements d'une immatriculation secondaire par création (ISCRB, puis OETSC), leurs mentions du même code.</summary>
        internal const string EvenementSecondaire = "ISCRB", EvenementOuverture = "OETSC";

        /// <summary>Ce que le message du geste rappelle de ce que la V3 ne fait pas encore (voir NON REPRIS).</summary>
        internal const string NonReprisSecondaire = "Non repris par la V3 : le passage CFE, la réponse au guichet unique (INPI), l'immatriculation " +
                                                    "secondaire par achat du fonds (et son annonce BODACC A0004 ou A0023).";

        private static readonly HashSet<string> SaisiesLuesSecondaire =
        [
            .. new[] { ChampDemande, ChampArrivee }.Select(c => GesteEcran.Cle(EtapeDemande, c)),
            .. new[] { ChampSiren, ChampImmat }.Select(c => GesteEcran.Cle(EtapeDossier, c)),
            .. new[] { ChampDenomination, ChampSigle, ChampForme, ChampAssocieUnique }.Select(c => GesteEcran.Cle(EtapeEntreprise, c)),
            .. new[] { ChampGreffePrincipal, ChampSiegeVoie, ChampSiegeCp, ChampSiegeCommune }.Select(c => GesteEcran.Cle(EtapePrincipale, c)),
            .. new[] { ChampOrigine, ChampRole, ChampAncienNic, ChampNumeroVoie, ChampTypeVoie, ChampVoie, ChampComplement, ChampCodePostal, ChampCommune, ChampDebut, ChampEnseigne,
                       ChampNomCommercial }.Select(c => GesteEcran.Cle(EtapeEtablissement, c)),
            .. new[] { ChampActivite, ChampNaf, ChampNature }.Select(c => GesteEcran.Cle(EtapeActivite, c)),
            .. Facturation.Select(c => GesteEcran.Cle(FacturationV2.Etape, c)),
            .. EditionsRcsV2.Saisies([SansLettre, SansFacture, SansKbis]),
            .. ReclamationRefusV2.Saisies,
            GesteEcran.Cle(EtapeReclamation, ChampLettreRefus),
        ];

        public string Procedure => "PROC_IMMATSEC";
        public string Ecran => NomEcranSecondaire;
        public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

        public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
        {
            // Ce que la demande reçue porte déjà : sa date de création, la date d'arrivée d'un champ laissé vide (proposée par « Vérifier »).
            var reprises = new Dictionary<string, string>();
            string S(string etape, string champ) => Saisi(geste, etape, champ) is { Length: > 0 } saisi ? saisi : reprises.GetValueOrDefault(GesteEcran.Cle(etape, champ), "");
            Dictionary<string, string> Propositions() => reprises.Where(p => string.IsNullOrWhiteSpace(geste.Demande.Valeurs.GetValueOrDefault(p.Key)))
                                                                .ToDictionary(p => p.Key, p => p.Value);
            // 0. Une saisie non lue.
            if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLuesSecondaire.Contains(v.Key)) is { Key: { } nonLue })
                return IssueGeste.Refuser($"« {nonLue} » n'est pas lu par « Valider la formalité » de la V3 : l'immatriculation l'ignorerait, rien n'est enregistré.");

            // 1. La demande reçue (une B2) ; sans numéro, une formalité neuve du guichet, dont la demande est créée à la validation.
            DemandeRecue? demande = null;
            if (S(EtapeDemande, ChampDemande) is { Length: > 0 } numeroDemande)
            {
                var (lue, refusDemande) = await DemandeAsync(geste, numeroDemande, ct, Secondaire, SecondaireCivile, SecondaireGroupement);
                if (lue is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, refusDemande!));
                demande = lue;
            }
            // Le registre : celui de la demande ; pour une formalité neuve, celui de la forme juridique saisie (« D » société civile, « C » groupement).
            var regle = await RegleFormeAsync(geste, Saisi(geste, EtapeEntreprise, ChampForme).ToUpperInvariant(), ct);
            var formalite = (demande?.Code ?? regle.File switch { "D" => SecondaireCivile.Code, "C" => SecondaireGroupement.Code, _ => Secondaire.Code }) switch
            {
                "D2" => SecondaireCivile, "C2" => SecondaireGroupement, _ => Secondaire,
            };
            // La décision (GNOVALID, puis 9RMJ21) : celle d'une B1_C, sous le code B2 ; la dénomination saisie, sinon le nom de la demande.
            if (ReclamationRefusV2.Decision(geste).Length > 0)
            {
                var nomDecision = Saisi(geste, EtapeEntreprise, ChampDenomination) is { Length: > 0 } saisie ? saisie : demande is null ? "" : NomSansLiaison(demande);
                return await DeciderAsync(geste, demande, formalite, nomDecision, (EtapeEntreprise, ChampDenomination), $"PM {nomDecision}", ct);
            }
            if (Saisi(geste, EtapeReclamation, ChampLettreRefus).Length > 0)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"La lettre de refus ne sert qu'à un refus : choisissez « {ReclamationRefusV2.Refuser} », ou videz-la pour valider la formalité."));
            if (Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampCodeMotif).Length > 0 || Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampMotif).Length > 0)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDecision,
                    $"Un motif est saisi sans décision : choisissez « {ReclamationRefusV2.Reclamer} », « {ReclamationRefusV2.Refuser} » ou « {ReclamationRefusV2.Attendre} », ou videz le motif pour valider la formalité."));
            if (demande?.Creation is { } creation) reprises[GesteEcran.Cle(EtapeDemande, ChampArrivee)] = creation.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            // La réponse à une réclamation (ou à une mise en attente) : la date de réception est obligatoire (VERATTRJ 9VSURVENU).
            var evenementEnAttente = demande is { Etat: "N" or "W" } ? await ReclamationRefusV2.EvenementAsync(geste, demande.Id, TypeEvenementAttendu, ct) : null;
            DateTime? reception = null;
            if (Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampDateReception) is { Length: > 0 } texteReception)
            {
                if (evenementEnAttente is null)
                    return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                        "La demande n'est ni en réclamation ni en attente : la date de réception ne sert qu'à la réponse à une réclamation."));
                if (Date(texteReception) is not { } lueReception || lueReception.Date > geste.Maintenant.Date)
                    return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                        $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour."));
                reception = lueReception.Date;
            }
            else if (evenementEnAttente is not null)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception,
                    $"La demande {demande!.Numero} est {(demande.Etat == "N" ? "en réclamation" : "en attente")} : la date de réception de la réponse est obligatoire pour valider la formalité."));

            var erreurs = new List<ChampEnErreur>();
            void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
            var jour = geste.Maintenant.Date;
            DateTime? LireDate(string etape, string champ, bool obligatoire)
            {
                var texte = S(etape, champ);
                if (texte.Length == 0) { if (obligatoire) Rouge(etape, champ, Obligatoire($"{etape} › {champ}")); return null; }
                if (Date(texte) is { } d) return d.Date;
                Rouge(etape, champ, $"« {etape} › {champ} » : date illisible ({texte}).");
                return null;
            }
            string Requis(string etape, string champ)
            {
                var v = S(etape, champ);
                if (v.Length == 0) Rouge(etape, champ, Obligatoire($"{etape} › {champ}"));
                return v;
            }
            string CodePostal(string etape, string champ)
            {
                var cp = Requis(etape, champ);
                if (cp.Length > 0 && !CodePostalFrancais(cp)) Rouge(etape, champ, $"Le code postal « {cp} » doit compter cinq chiffres.");
                return cp;
            }

            // 1. La date d'arrivée.
            var arrivee = LireDate(EtapeDemande, ChampArrivee, true);
            if (arrivee > jour) Rouge(EtapeDemande, ChampArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour.");

            // 2. Le dossier : SIREN et disponibilité, date d'immatriculation.
            var siren = S(EtapeDossier, ChampSiren).Replace(" ", "", StringComparison.Ordinal);
            if (siren.Length == 0) Rouge(EtapeDossier, ChampSiren, Obligatoire($"{EtapeDossier} › {ChampSiren}"));
            else if (ControleSiren(siren) is { } refusSiren) Rouge(EtapeDossier, ChampSiren, refusSiren);
            else if (await DossierDuSirenAsync(geste, siren, ct, [$"{formalite.TypeRcs[0]}1", formalite.TypeRcs]) is { } existant)
                Rouge(EtapeDossier, ChampSiren, $"Le SIREN {FormeLigne.Siren(siren)} est déjà porté par le dossier {FormeLigne.NumeroGestion(existant)} du greffe : une immatriculation secondaire crée un dossier neuf ; un établissement de plus d'un dossier du greffe est une modification.");
            var immat = S(EtapeDossier, ChampImmat).Length > 0 ? LireDate(EtapeDossier, ChampImmat, false) : jour;
            if (immat > jour) Rouge(EtapeDossier, ChampImmat, "La date d'immatriculation doit être antérieure ou égale à la date du jour.");

            // 3. L'entreprise (2RIPM_1).
            var denomination = Requis(EtapeEntreprise, ChampDenomination);
            var forme = S(EtapeEntreprise, ChampForme).ToUpperInvariant();
            if (forme.Length == 0) Rouge(EtapeEntreprise, ChampForme, Obligatoire($"{EtapeEntreprise} › {ChampForme}"));
            else if (await FormeAsync(geste, forme, ct) is null)
                Rouge(EtapeEntreprise, ChampForme, $"La forme juridique « {forme} » n'existe pas dans RIG v2 (FORME_JURIDIQUE_UTI) : saisissez son code (SAS, SARL, SA…).");
            else if (demande is not null && regle.File is "B" or "C" or "D" && regle.File[0] != formalite.TypeRcs[0])
                Rouge(EtapeEntreprise, ChampForme, $"La forme juridique « {forme} » relève du registre {regle.File} : la demande {demande!.Numero} est une immatriculation secondaire {formalite.Code}.");
            var sigle = NulSiVide(S(EtapeEntreprise, ChampSigle));

            // 4. L'immatriculation principale (ETB_SIEGE2, siège hors ressort HRM), dans un autre greffe.
            var greffe = await BodaccV2.CodeGreffeAsync(geste, ct);
            var greffePrincipal = Requis(EtapePrincipale, ChampGreffePrincipal);
            if (greffePrincipal.Length > 0 && !(greffePrincipal.Length == 4 && greffePrincipal.All(char.IsAsciiDigit)))
                Rouge(EtapePrincipale, ChampGreffePrincipal, $"Le code greffe « {greffePrincipal} » doit compter quatre chiffres.");
            else if (await EtablissementsRcs.GreffeInconnuAsync(geste, greffePrincipal, ct) is { } greffeInconnu) Rouge(EtapePrincipale, ChampGreffePrincipal, greffeInconnu);
            else if (greffePrincipal.Length > 0 && greffePrincipal == greffe)
                Rouge(EtapePrincipale, ChampGreffePrincipal, $"Le greffe {greffePrincipal} est celui de la base : une société immatriculée ici à titre principal ouvre un établissement par une modification, pas par une immatriculation secondaire.");
            var siegeVoie = Requis(EtapePrincipale, ChampSiegeVoie);
            var siegeCp = CodePostal(EtapePrincipale, ChampSiegeCp);
            var siegeCommune = Requis(EtapePrincipale, ChampSiegeCommune);

            // 5. L'établissement secondaire (ETB_PCPEC) et son activité ; l'origine du fonds : seule la création est reprise (voir NON REPRIS).
            // Chaque origine refusée est nommée avec l'annonce BODACC que RIG v2 lui donne pour un B2 (CODE_EVENEMENT_RCS.R_CODEEVENEM_BODACC_PM2
            // et _PM2_AP de la copie de RIG_DEV : ISACB, OETSA et IEPAB A0004, IEPAB A0023 après une annonce préalable ; ISLGB et OETSL aucune).
            var origine = S(EtapeEtablissement, ChampOrigine) is { Length: > 0 } o ? o : OrigineCreation;
            // Un établissement principal transféré d'un autre ressort (TEPPM, 4 des 18 D2) : l'ancien, au siège, ferme au greffe principal (AESM, « SI »).
            var deplace = S(EtapeEtablissement, ChampRole) == RoleTransfere;
            var principal = deplace || S(EtapeEtablissement, ChampRole) == RolePrincipal;
            var registre = formalite.TypeRcs[0];
            if (S(EtapeEtablissement, ChampRole) is not ("" or RoleSecondaire or RolePrincipal or RoleTransfere)) Rouge(EtapeEtablissement, ChampRole, $"« {RoleSecondaire} », « {RolePrincipal} » ou « {RoleTransfere} » attendu.");
            if (deplace && registre == 'B') Rouge(EtapeEtablissement, ChampRole, $"« {RoleTransfere} » : RIG v2 ne l'a validé que pour une société civile ou un groupement.");
            var codeOrigine = CodesOrigine.GetValueOrDefault(origine);
            if (origine == OrigineAchat)
                Rouge(EtapeEtablissement, ChampOrigine, $"« {origine} » : la V3 ne reprend pas l'immatriculation secondaire par achat du fonds (ISACB, OETSA et IEPAB, 28 des 371 B2 de " +
                    "RIG v2 depuis 2025) : son annonce BODACC A0004 publie l'acte de vente, l'ancien propriétaire, le prix et les oppositions, que cet écran ne saisit pas.");
            else if (codeOrigine is null) Rouge(EtapeEtablissement, ChampOrigine, $"« {origine} » n'est pas une origine du fonds de la liste.");
            else if (registre != 'B' && codeOrigine != "C")
                Rouge(EtapeEtablissement, ChampOrigine, $"« {origine} » : l'immatriculation secondaire d'une société civile ou d'un groupement ne se valide que par création.");
            else if (principal && codeOrigine is not ("C" or "LG"))
                Rouge(EtapeEtablissement, ChampOrigine, $"« {origine} » : l'établissement principal d'une société dont le siège est ailleurs s'immatricule par création (IEPCB) ou location-gérance (IEPLG).");
            // Les évènements et leurs textes (RIG_DEV : 7028019, 7014249, 6970664, 6936701, 7019783, 6912436, 6877108, 6878959, 6879022).
            (string Code, bool Objet, string Texte)[] evenements = (principal, codeOrigine) switch
            {
                _ when deplace => [($"ISCR{registre}", false, "Immatriculation secondaire"), ("TEPPM", true, "Transfert de l'établissement principal d'1 personne morale secondaire")],
                (true, "LG") => [("IEPLG", false, "Immatriculation secondaire établissement principal mise en act LG")],
                (true, _) => [($"IEPC{registre}", false, "Immatriculation secondaire établissement principal mise en act CREAT")],
                (false, "C" or null) => [($"ISCR{registre}", false, "Immatriculation secondaire"), (EvenementOuverture, true, "Ouverture d'un nouvel éts établissement (création)")],
                _ => [("ISLGB", false, "Immatriculation secondaire d'une personne morale (LG)"), ("OETSL", true, "Ouverture d'un nouvel établissement")],
            };
            var voie = Requis(EtapeEtablissement, ChampVoie);
            var codePostal = CodePostal(EtapeEtablissement, ChampCodePostal);
            var commune = Requis(EtapeEtablissement, ChampCommune);
            var debut = LireDate(EtapeEtablissement, ChampDebut, true);
            var activite = Requis(EtapeActivite, ChampActivite);
            var nature = CodeDeListe(S(EtapeActivite, ChampNature), CodesNature, "une nature d'activité", out var refusNature);
            if (refusNature is not null) Rouge(EtapeActivite, ChampNature, refusNature);
            var naf = NulSiVide(S(EtapeActivite, ChampNaf).ToUpperInvariant());
            if (await EtablissementsRcs.NafInconnuAsync(geste, naf, ct) is { } nafInconnu) Rouge(EtapeActivite, ChampNaf, nafInconnu);
            // L'annonce BODACC des évènements écrits, par la règle de RIG v2 : leur type pour un dossier B2 (ULT_GERBODIMR.cls:505). Un établissement principal : l'annonce B0003
            // « Mise en activité de la société. » (7019783, 6912436, 6877108, 6878959 et 6879022 de RIG_DEV) ; tout autre type est nommé, jamais tu.
            BodaccV2.Annonce? annonce = null;
            foreach (var (evenement, type) in await AnnoncesB2Async(geste, [.. evenements.Select(e => e.Code)], ct))
                if (!principal || type != "B0003")
                    Rouge(EtapeEtablissement, ChampOrigine, $"La table des évènements du greffe donne à {evenement} l'annonce BODACC {type} pour un dossier B2 " +
                        "(CODE_EVENEMENT_RCS.SecondeRubriqueBodaccMorale) : RIG v2 la publierait (ULT_GERBODIMR.cls:505), la V3 n'écrit pas cette annonce d'une " +
                        "immatriculation secondaire ; rien n'est enregistré.");
                else (annonce, _) = await BodaccV2.EvenementAsync(geste, evenement, ct, colonneDuType: "SecondeRubriqueBodaccMorale");

            // 6. Le client à facturer (1CLIENTN, obligatoire).
            if (Saisi(geste, FacturationV2.Etape, FacturationV2.ChampClient).Length == 0)
                erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampClient,
                    "Le client à facturer est obligatoire : une immatriculation se facture au client choisi à l'étape « Sélection du client » de RIG v2 (son abrégé)."));
            foreach (var etapeVoie in new[] { EtapeEtablissement })
                if (await PersonnesRcs.TypeVoieInconnuAsync(geste, S(etapeVoie, ChampTypeVoie), ct) is { } typeInconnu) Rouge(etapeVoie, ChampTypeVoie, typeInconnu);
            if (erreurs.Count > 0) return (IssueGeste.Refus)IssueGeste.Refuser([.. erreurs]) with { Propositions = Propositions() };
            foreach (var (cle, valeur) in Propositions())
                if (cle.Split(" › ", 2) is [var section, var libelle]) geste.Proposer(section, libelle, valeur);

            // La facture (RCSIMPMS1), tarifée à la date d'arrivée, avant toute écriture : le titre RCIPM, l'immatriculation secondaire 21-40, la mise à
            // jour 21-47 et la notification 21-49 au greffe principal (facture 26-019153 de 7029120 : 26-RCIPM « PM NOW CONNECTED », 26-40, 26-47,
            // 26-49) ; les frais des réclamations.
            var entite = new DepotsRcsV2.EntiteRcs(true, 0, "", formalite.TypeRcs, false, false, denomination, null);
            var articles = new List<FacturationV2.ArticleDemande>
            {
                new("21-RCIPM", 1, $"PM {denomination}"), new("21-40", 1), new("21-47", 1), new("21-49", 1),
            };
            // Après 21-40 : l'extrait 21-55 d'un fonds repris (7014249 : 26-55), ou la taxe 833 de l'annonce d'un établissement principal (7019783 : 833).
            if (codeOrigine != "C" && !principal) articles.Insert(2, new("21-55", 1));
            if (annonce is not null && CodeArticleBodacc(annonce.Tarif) is { Length: > 0 } taxe) articles.Insert(2, new(taxe, 1) { SansPrix = true, TauxGarde = true });
            var reclamee = demande?.Etat == "N" && evenementEnAttente is not null;
            if (reclamee) articles.AddRange(FraisReclamations(await NombreReclamationsAsync(geste, evenementEnAttente!.Value, ct)));
            var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, formalite.Code, articles, arrivee!.Value, demande?.Inpi ?? false, ct);
            if (facturation is null) return refusFacturation!;

            // ------------------------------------------------ LES ECRITURES (9RMJ01)
            var demandeNeuve = demande is null;
            if (demande is null)
            {
                var (creee, refusCreation) = await CreerDemandeAsync(geste, formalite.Code, "A", ct);
                if (creee is null) return IssueGeste.Refuser(refusCreation!);
                demande = new DemandeRecue(creee.Id, creee.Numero, "", creee.IdAffaire, geste.Maintenant, false, Code: formalite.Code);
            }
            var (numArrivee, r1) = demande.IdAction is { } actionArrivee ? (await NumeroArriveeAsync(geste, actionArrivee, ct), null)
                                                                         : await NumeroAsync(geste, "RA1", arrivee.Value.Year, ct);
            if (numArrivee is null) return IssueGeste.Refuser(r1 ?? $"L'action du registre {demande.IdAction} de la demande {demande.Numero} est introuvable.");
            var (gestion, r2) = await NumeroAsync(geste, formalite.SerieGestion, immat!.Value.Year, ct);
            if (gestion is null) return IssueGeste.Refuser(r2!);
            var (chrono, r3) = await NumeroAsync(geste, "RC1", jour.Year, ct);
            if (chrono is null) return IssueGeste.Refuser(r3!);

            // Le siège hors ressort et l'établissement secondaire ; l'entreprise, au siège ; le dossier B2 (motif 5, sans première immatriculation).
            var siege = await AdresseAsync(geste, "", "", siegeVoie, "", siegeCp, siegeCommune, ct);
            var adresseEtablissement = await AdresseAsync(geste, S(EtapeEtablissement, ChampNumeroVoie), S(EtapeEtablissement, ChampTypeVoie), voie,
                                                          S(EtapeEtablissement, ChampComplement), codePostal, commune, ct);
            var idEntreprise = await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Morale, new Dictionary<string, object?>
            {
                ["IdAdresse"] = siege, ["SirenDeclare"] = siren, ["Civilite"] = "PM", ["Denomination"] = denomination, ["FormeJuridique"] = forme,
                ["Sigle"] = sigle, ["CodeNaf"] = naf,
            }, ct);
            var idDossier = await geste.InsererAsync("rcs.Dossier", "Id", new Dictionary<string, object?>
            {
                ["IdIdentite"] = idEntreprise, ["TypeRcs"] = formalite.TypeRcs, ["NumeroGestion"] = gestion, ["Siren"] = siren, ["DateImmatriculation"] = immat,
                ["MotifImmatriculation"] = "5", ["EstSansActivite"] = false, ["ModifieLe"] = jour, ["EtatDossier"] = "1",
                ["DateMajInfogreffe"] = jour, ["DateMajIntergreffe"] = jour, 
                ["EstSirenProvisoire"] = false, ["EstAccre"] = false,
                ["EstAutoEntrepreneur"] = false, ["EstEirl"] = false, ["EstAutoEntrepreneurRegularise"] = false,
            }, ct);
            await PersonnesRcs.InscrireAsync(geste, "rcs.DossierMorale", idDossier, new Dictionary<string, object?>
            {
                ["EstAssocieUnique"] = Coche(S(EtapeEntreprise, ChampAssocieUnique)), ["EstSansDuree"] = false, ["PublicationBodacc"] = 1,
            }, ct);

            // L'action B2 (sans dépôt), son inscription S, ses évènements ISCRB et OETSC et leurs mentions.
            var idInscription = await geste.InsererAsync("rcs.InscriptionRegistre", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.InscriptionRegistre", ct),
                new Dictionary<string, object?>
                {
                    ["NumeroChrono"] = chrono, ["TypeInscription"] = "S", ["DateFormalite"] = geste.Maintenant, ["EstEnvoyeeInpi"] = true,
                    ["EtatInpi"] = "0",
                }), ct);
            int idAction;
            if (demande.IdAction is { } actionExistante)
            {
                idAction = actionExistante;
                await geste.EcrireAsync("""
                    UPDATE rcs.Action SET IdDossier = @dossier, IdInscriptionRegistre = @inscription, EtatAction = COALESCE(NULLIF(EtatAction, ''), '1') WHERE Id = @id
                    """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@inscription", idInscription), new SqlParameter("@id", idAction));
            }
            else
                idAction = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = idDossier, ["IdInscriptionRegistre"] = idInscription, ["NumeroArrivee"] = numArrivee, ["DateArrivee"] = arrivee.Value,
                    ["CodeProcessus"] = formalite.Code, ["EtatAction"] = "1", 
                }, ct);
            // Les textes de RIG v2, tels quels (action 1549749 : « Immatriculation secondaire du 23/04/2026 », « Ouverture d'un nouvel éts établissement
            // (création) du 23/04/2026 »), à la date de début de l'établissement.
            foreach (var (ordre, code, objet, texte) in evenements.Select((e, k) => ((short)(k + 1), e.Code, e.Objet, $"{e.Texte} du {debut:dd/MM/yyyy}")))
                await InsererAsync(geste, "rcs.EvenementRegistre", "Id", new Dictionary<string, object?>
                {
                    ["IdAction"] = idAction, ["Ordre"] = ordre, ["TypeEvenement"] = code, ["DateEffet"] = debut,
                    ["EstObjetDepot"] = objet, ["Texte"] = texte,
                }, ct);
            var jetons = new Dictionary<string, string> { ["[ADR_ETAB_MOD]"] = await AdresseSurUneLigneAsync(geste, adresseEtablissement, ct), ["[ADR_PRI]"] = await AdresseSurUneLigneAsync(geste, adresseEtablissement, ct), ["[DATE_EFFET]"] = DateMention(debut) };
            foreach (var (ordre, code) in evenements.Select((e, k) => (k + 1, e.Code)))
                await EcrireMentionAsync(geste, idDossier, idAction, code, ordre, false, chrono, jour, jetons, null, ct);

            // Le siège hors ressort HRM (au greffe principal, sans action) et l'établissement secondaire EC (au greffe, créé par l'action).
            await geste.InsererAsync("rcs.Etablissement", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["IdAdresse"] = siege, ["Ordre"] = 1, ["TypeAdresse"] = "HRM",
                ["Categorie"] = "S", ["CodeGreffe"] = greffePrincipal, ["EstSupprime"] = false,
                ["EstAdresseIdentique"] = false, ["EstCommercial"] = true,
            }, ct);
            if (deplace)
                await geste.InsererAsync("rcs.Etablissement", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = idDossier, ["IdAdresse"] = siege, ["IdActionFermeture"] = idAction, ["Ordre"] = 100001, ["TypeAdresse"] = "AESM",
                    ["Categorie"] = "EP", ["CodeGreffe"] = greffePrincipal, ["Etat"] = "T", ["Destination"] = "SI", ["Nic"] = NulSiVide(S(EtapeEtablissement, ChampAncienNic)),
                    ["EstSupprime"] = true, ["DateFin"] = geste.Maintenant, ["EstAdresseIdentique"] = false, ["EstCommercial"] = true,
                }, ct);
            var idEtablissement = await geste.InsererAsync("rcs.Etablissement", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["IdAdresse"] = adresseEtablissement, ["IdActionOuverture"] = idAction, ["Ordre"] = 1,
                ["TypeAdresse"] = principal ? "ESM" : "EC", ["CodeAdresseBodacc"] = "SEC" /* 279 EC sur 285 */, ["EstActiviteIdentique"] = false, ["EstAdresseIdentique"] = false,
                ["EstCommercial"] = registre == 'B', ["EstSupprime"] = false, ["CodeGreffe"] = greffe, ["Etat"] = deplace ? null : "O",
                ["Categorie"] = principal ? "EP" : "ES", ["DateDebut"] = debut,
                ["OrigineFonds"] = codeOrigine, ["ModeExploitation"] = codeOrigine == "LG" ? "LG" : "D", ["Enseigne"] = NulSiVide(S(EtapeEtablissement, ChampEnseigne)),
                ["NomCommercial"] = NulSiVide(S(EtapeEtablissement, ChampNomCommercial)),
            }, ct);
            // L'activité de l'établissement (le dossier B2 n'en porte pas : aucune pour le dossier 214673).
            await EtablissementsRcs.AjouterActiviteAsync(geste, idDossier, idEtablissement, new Dictionary<string, object?>
            {
                ["ActiviteDeclaree"] = activite, ["NatureActivite"] = nature, ["CodeNaf"] = naf, ["EstAmbulante"] = false, ["EstForaine"] = false, ["EstReglementee"] = false,
                ["EstPermanente"] = false, ["EstSaisonniere"] = false,
            }, ct);

            if (annonce is not null)
            {
                var idAnnonce = await BodaccV2.EcrireModificationAsync(geste, annonce with
                {
                    Etat = BodaccV2.AEnvoyer, StatutRcs = formalite.TypeRcs[..1], Denomination = denomination.Length > 200 ? denomination[..200] : denomination, Forme = forme, Sigle = sigle, CodeGreffe = greffePrincipal,
                }, idAction, new BodaccV2.Modification("Mise en activité de la société." + (codeOrigine == "LG" ? " Origine : Fonds reçu en location gérance." : ""), null, null, false, null, []), ct);
                if ((await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML", ct)).Contains("BDCRCX_DATE_DEBUT_ACTIVITE"))
                    await geste.EcrireAsync("""
                        UPDATE v2.BODACC_RCS_XML SET BDCRCX_ACTIVITE_DECLAREE = @a, BDCRCX_NOM_COMMERCIAL = @n, BDCRCX_DATE_DEBUT_ACTIVITE = @d WHERE BDCRCX_ID_BDCRC = @b
                        """, ct, new SqlParameter("@a", activite), new SqlParameter("@n", (object?)NulSiVide(S(EtapeEtablissement, ChampNomCommercial)) ?? DBNull.Value),
                        new SqlParameter("@d", debut), new SqlParameter("@b", idAnnonce));
            }

            // La demande validée (« F26/009789- » : le chronologique, sans dépôt), avec son affaire ; son arrivée, sa catégorie et son rapport général.
            var idAffaire = await AffaireAsync(geste, demande, ct);
            await ModifieeAsync(geste, demande.Id, ct);
            await geste.EcrireAsync($"""
                UPDATE rcs.Demande SET Etat = 'V', EstEnCours = 0, NumeroIndicatif = @gestion, Numeros = LEFT(@numeros, 128), ValideeLe = @maintenant,
                    Nom = CASE WHEN NULLIF(LTRIM(RTRIM(Nom)), '') IS NULL THEN LEFT(@nom, 255) ELSE Nom END WHERE Id = @id;{DemandesRcs.Lier("IdDossier", "@dossier", "@id")}{DemandesRcs.Lier("IdAction", "@action", "@id")}
                """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@action", idAction), new SqlParameter("@gestion", gestion),
                new SqlParameter("@numeros", $"{chrono}-"), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@nom", denomination),
                new SqlParameter("@id", demande.Id));
            var refusRapport = await RapportAsync(geste, demande.Id, demandeNeuve, "V", formalite.Code, ct);
            if (refusRapport is not null) return IssueGeste.Refuser(refusRapport);
            if (evenementEnAttente is { } evenementRepondu)
                await ReclamationRefusV2.ReceptionAsync(geste, evenementRepondu, reception!.Value, survenus: true, ct);

            // La facture (RCSIMPMS1 puis 9VALCLI) et les éditions ; pas d'annonce BODACC : ni ISCRB ni OETSC n'a de type pour un B2 (AnnoncesB2Async).
            var (facture, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, idAffaire), ct);
            if (facture is null) return IssueGeste.Refuser(refusFacture!);
            if (reclamee) await FraisReclamationAsync(geste, evenementEnAttente!.Value, facture.Articles, ct);
            var editions = new List<string>();
            foreach (var (code, ordre, nombre, sceau, bac, sans, libelle) in new (string, short, short, string, string, string, string)[]
                     {
                         ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"),
                         ("FACT_3_IMP", 2, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture"),
                         ("KBISXML_1_PDF", 4, 4, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                         (EditionNotification, 6, 1, "sceau-et-signature", "NORMAL", "", "notification au greffe de l'immatriculation principale"),
                     })
                if (sans.Length == 0 || !Coche(Saisi(geste, EditionsRcsV2.Etape, sans)))
                {
                    var notification = code == EditionNotification;
                    var idLigne = await LignesEditionV2.AjouterAsync(geste, demande.Id, code, ordre, null, sceau, ct, nombre, bac, rectoVerso: !notification, differe: !notification);
                    if (notification) await NotificationGreffeAsync(geste, idLigne, ct);
                    editions.Add(libelle);
                }
            // Le Kbis XML regenere sans Kbis edite, si la saisie du moteur porte l'ULT 3MAJKBIS (MessagesBatchV2.KbisApresValidationAsync, lot 51).
            var (kbis, refusKbis) = await MessagesBatchV2.KbisApresValidationAsync(geste, demande.Id, demande.Numero, idDossier, ct);
            if (refusKbis is not null) return IssueGeste.Refuser(refusKbis);
            if (kbis is not null) editions.Add(KbisXmlDemande);

            var codes = string.Join(" et ", evenements.Select(e => e.Code));
            var message = $"Immatriculation secondaire enregistrée dans la base du greffe : dossier {FormeLigne.NumeroGestion(gestion)} de {denomination} " +
                          $"(SIREN {FormeLigne.Siren(siren)}, immatriculation principale au greffe {greffePrincipal}), demande {demande.Numero} validée, " +
                          $"arrivée {numArrivee}, inscription {chrono}, évènement{(principal ? " " : "s ")}{codes} ; {facture.Message()} ; " +
                          $"éditions mises dans la file : {(editions.Count == 0 ? "aucune" : string.Join(", ", editions))} ; " + (annonce is not null
                          ? $"annonce BODACC {annonce.Type} à envoyer. " : $"sans annonce BODACC ({codes} n'ont pas de type BODACC pour un dossier {formalite.TypeRcs} : RIG v2 ne les publie pas). ") + NonReprisSecondaire;
            return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
            [
                new TraceGeste("dossier", $"le dossier RCS {FormeLigne.NumeroGestion(gestion)}", idDossier.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Gestion = gestion, Siren = siren, Denomination = denomination, Forme = forme, GreffePrincipal = greffePrincipal, Demande = demande.Numero,
                          Arrivee = numArrivee, Chrono = chrono }),
                .. facture.Traces(idClientCree),
            ]);
        }

        /// <summary>
        /// Les évènements de <paramref name="evenements"/> que RIG v2 publierait au BODACC pour un dossier B2, avec leur type : il lit le type d'un
        /// évènement dans la colonne de son type RCS -- R_CODEEVENEM_BODACC_PM2 pour un B2 (ULT_GERBODIMR.cls:505) -- et retire l'évènement dont
        /// cette colonne est vide (:529-531). Sans la table ou la colonne, aucun type : pas d'annonce, comme BodaccV2.EvenementAsync.
        /// </summary>
        private static async Task<List<(string Evenement, string Type)>> AnnoncesB2Async(GesteEnCours geste, string[] evenements, CancellationToken ct)
        {
            const string colonne = "SecondeRubriqueBodaccMorale";
            var annonces = new List<(string, string)>();
            if (!(await EditionsV2.ColonnesAsync(geste, "rcs.TypeEvenementRegistre", ct)).Contains(colonne)) return annonces;
            await using var r = await geste.LireAsync($"""
                SELECT RTRIM(e.Code) AS Evenement, RTRIM(e.{colonne}) AS Type FROM rcs.TypeEvenementRegistre AS e
                WHERE e.Code IN ({string.Join(", ", evenements.Select((_, i) => $"@e{i}"))}) AND NULLIF(RTRIM(e.{colonne}), '') IS NOT NULL
                ORDER BY e.Code
                """, ct, [.. evenements.Select((e, i) => new SqlParameter($"@e{i}", e))]);
            while (await r.ReadAsync(ct)) annonces.Add((r.GetString(0), r.GetString(1)));
            return annonces;
        }
    }
}
