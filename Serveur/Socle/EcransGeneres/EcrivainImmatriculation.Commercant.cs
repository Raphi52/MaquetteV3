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
    /// « Immatriculation d'un commerçant » (PROC_IMMATPP) : « Valider la formalité » d'une immatriculation principale de PERSONNE PHYSIQUE par
    /// création (processus A1_C de RIG v2, MODELE_PROCESSUS 875, 35 étapes) depuis une demande reçue -- au guichet ou du guichet unique (INPI) --
    /// ou comme une formalité neuve du guichet ; sa réclamation, sa mise en attente et son refus. Plan-0b5d53ce, lot 29 (08/12/2026). Classe
    /// imbriquée de EcrivainImmatriculation : elle en reprend les contrôles (SIREN, adresses), la demande reçue, la réponse à une réclamation et
    /// la décision (DeciderAsync), sous le code A1_C.
    ///
    /// SOURCE (ancien RIG) : les étapes du modèle 875 (extrait RIG_DEV du chef conv-687, 07/12/2026 : 1GDMN1, 1CLIENTN, 1RA1, 2RIPP_S
    /// obligatoire, 2RPAC_PP, ETB_PCPEC, 4R1, 4RBOD, 5RCR_1, 9RMJ01, 9RMJ21, RCSIMPPP, REJETRCS, RCSIMPPR, CTRFACTMIC...) ; ce qu'une A1_C
    /// VALIDEE a écrit, table par table, relevé dans RIG_DEV le 08/12/2026 (relevés du chef, scripts lot29b\q-a1c.sql et q-a1c-2.sql) : la
    /// demande 7035488 (D2619900502, Lais ZEGHOUBI, micro-entrepreneur du guichet unique, dossier 214710, action 1550498) et la demande 7028686
    /// (D2608300090, Jordan DOS REIS, hors micro-entreprise, facture 26-019280), avec le profil des 914 A1_C validées en 2026 ; la règle des
    /// émoluments d'un micro-entrepreneur : Bin Ult Dot Net\ULT_RCS_ADMIN_NET\ULT\ULTA\ULT_ART_MICROE.cs:14-66 ; l'article de la création :
    /// ULT_ADD_CREA.cs:18-62 (le code « bis » si l'établissement EPP est une création, origine du fonds C).
    ///
    /// CE QUE « Valider la formalité » CONTROLE (avant toute écriture ; un refus met le champ en rouge, toutes les erreurs à la fois) :
    ///   1. la demande, si un numéro est saisi : une A1_C du greffe, ni validée, ni refusée, ni supprimée ; la date d'arrivée, pas après le jour ;
    ///   2. le SIREN (ULT_G1SIR02.cls:61-125) et qu'aucun dossier du greffe ne le porte ; la date d'immatriculation, pas après le jour ; le motif
    ///      (MOTIF_IMMAT : 1 « nouveau commerçant », 2 « reprise après cessation » -- 794 et 120 des A1_C validées en 2026) ;
    ///   3. le commerçant (2RIPP_S, obligatoire) : civilité MR ou MME, nom, prénoms, date et lieu de naissance, domicile ; la naissance avant
    ///      le jour (ULT_VRFAGEPP.cls:67-71, bloquant), moins de 18 ou plus de 90 ans signalé sans bloquer (:73-80) ;
    ///   4. l'établissement principal (ETB_PCPEC) : son adresse complète ou vide (le domicile), le code postal sur cinq chiffres, le NIC sur
    ///      cinq chiffres (celui de l'INSEE, saisi ou repris ; sans NIC, rien : 15 EPP sans NIC dans RIG_DEV en 2026), la date de début obligatoire ;
    ///      l'activité déclarée (2RPAC_PP), obligatoire ;
    ///   5. le client à facturer (1CLIENTN, obligatoire), la facture (FacturationV2.PreparerAsync) quand il y en a une ;
    ///   6. l'annonce BODACC de l'évènement (ICRE ou IRCRE : A0010, catégorie CPP, BodaccV2.EvenementAsync en personne physique).
    ///
    /// CE QUE LA VALIDATION ECRIT (9RMJ01), au mot près de RIG_DEV :
    ///   - les numéros : d'arrivée RA1 (celui de l'action de la demande reçue, sinon nouveau), de gestion RGA (type A1 : 2026A00932), chronologique
    ///     RC1 (F26/009935), du casier RCJN (2026CJ02699) ; pas de dépôt (76 des 914 A1_C de 2026 en ont un : non repris, voir plus bas) ;
    ///   - l'adresse du domicile et celle de l'établissement (le domicile s'il n'en a pas d'autre : 797 sur 914) ; l'ENTREPRISE (rcs.Identite :
    ///     SIREN, civilité, désignation « NOM Prénom » -- « ZEGHOUBI Lais », « DOS REIS Jordan » --, patronyme, prénom, naissance, forme PP, nom
    ///     commercial en complément de désignation, NAF, état 3, à l'adresse de l'établissement) ; le DOSSIER (rec.DossierRcs : type A1, motif 1 ou
    ///     2, micro-entrepreneur, état 1, VAX 0101, première immatriculation) ;
    ///   - l'INSCRIT PP (v2.INSCRIT_PP : identité, nom d'usage -- le patronyme sans autre --, prénom d'usage -- le premier --, sans nom commercial,
    ///     naissance, pays et nationalité, au domicile ; ni conjoint collaborateur, ni tutelle, ni curatelle) ;
    ///   - l'activité du dossier (v2.ACTIVITE : le NAF seul, l'activité déclarée vide -- 807 sur 807 --, non permanente) et celle de
    ///     l'établissement (l'activité déclarée et son NAF) ; l'établissement principal EPP (v2.ETABLISSEMENT : rang 1, début, origine C,
    ///     exploitation D, NIC, catégorie EP, état CFE O, permanent, commercial, enseigne, nom commercial, greffe) ;
    ///   - l'ACTION A1_C (sans dépôt), son inscription I (envoi INPI), son évènement ICRE « Immatriculation d'une personne physique (création) du
    ///     <début> » ou IRCRE « Reprise de l'activité non salariée du <début> » (objet du dépôt), sa mention ICRE ou IRCRE (non diffusable, numéro
    ///     = le chronologique) ; le CASIER JUDICIAIRE du commerçant (914 A1_C sur 914 : état 1 « à envoyer », motif IRC) ;
    ///   - la DEMANDE validée (V, dossier, action, numéro indicatif = le numéro de gestion, numéros « chrono- » sans dépôt : « F26/009935- ») ;
    ///   - la FACTURE (RCSIMPPP) : le titre 21-RCIPP commenté « PP <NOM> <nom commercial> » (« PP DOS REIS » suivi d'une espace, nom commercial
    ///     vide : convention relevée sur deux factures, la seconde partie à confirmer), l'immatriculation par création 21-41 (le 201 BIS de RIG v2)
    ///     hors micro-entreprise, les frais des réclamations (21-RCREJ x le nombre de réclamations : 26-RCREJ x 4 de D2606500902). Un
    ///     MICRO-ENTREPRENEUR ne paie pas les émoluments (ULT_ART_MICROE.cs) : sans réclamation, il n'a pas de facture (302 sur 302 en 2026) ;
    ///   - les éditions « lot un », différées (RIG_DEV, 2026) : EFORMA1_1_IMP (rang 1), FACT_3_IMP (rang 2, avec la facture), KBISXML_1_PDF
    ///     (rang 4 : 1 exemplaire pour un micro-entrepreneur -- 866 sur 867 --, 4 sinon -- 47 sur 47) ;
    ///   - l'annonce BODACC A0010 (BodaccV2.EcrireImmatriculationAsync, en personne physique : statut A, identité, nom commercial, activité,
    ///     début, adresse de l'établissement, catégorie CPP ; comme l'annonce 743901 de RIG_DEV).
    ///
    /// LA RECLAMATION, LA MISE EN ATTENTE ET LE REFUS : ceux d'une B1_C (EcrivainImmatriculation.DeciderAsync), sous le code A1_C, la facture du
    /// refus commentée « PP <NOM> <nom commercial> » (RIG_DEV, refus D2607900022 : 26-RCRET « PP  », 26-1, 806 ; ses lettres ARECLARET_22_IMP rang 3,
    /// FACT_3_IMP rang 8, ILRARRET_1_IMP rang 9 ; 1 704 A1_C refusées depuis 2025, mêmes lettres qu'une B1_C).
    ///
    /// NON REPRIS (nommés, le message du geste les répète) : le passage CFE (PSSCF, étapes RM0) et la réponse au guichet unique ; la pièce
    /// d'identité du commerçant ; le dépôt d'actes joint à l'immatriculation (76 des 914 A1_C de 2026 : 26-52 et certificat CDAS_1_IMP) ; la
    /// déclaration d'affectation du patrimoine (2RDAP, inactive au modèle) ; le conjoint collaborateur et l'information du conjoint commun en biens
    /// (évènement ACONJ, 2 sur 914) ; les mentions AIRM, AAAAC et NODET que RIG_DEV porte en plus sur certaines A1_C (2RMOB_1, saisie libre de
    /// l'agent).
    ///
    /// PAR LOT : la route /lots joue chaque ligne par ce même écrivain ; une ligne qui porte le numéro de sa demande (RepriseParLigne) part sans
    /// les champs obligatoires, l'écrivain prend ceux que le guichet unique a posés dans SA saisie (ReprisePpAsync) et met en rouge, sur la
    /// ligne, ce qu'elle ne porte pas.
    /// </summary>
    internal sealed class ImmatriculationCommercant : IEcrivainEcran
    {
        internal const string NomEcranCommercant = "Immatriculation d'un commerçant";

        // Les étapes et champs du descripteur PROC_IMMATPP (Pont/EcransGeneres/Formalites.cs), au mot près. « Demande reçue », « Dossier RCS »,
        // « Activité », « Facturation », « Éditions » et « Réclamation ou refus » sont celles de l'immatriculation d'une société.
        internal const string EtapeCommercant = "Commerçant", EtapeEtablissement = "Établissement principal";
        internal const string ChampMotif = "Motif", ChampMicro = "Micro-entrepreneur", ChampNic = "NIC",
                              MotifNouveau = "Nouveau commerçant", MotifReprise = "Reprise après cessation";

        /// <summary>Les évènements de l'immatriculation d'un commerçant : ICRE (motif 1, « nouveau commerçant ») et IRCRE (motif 2, « reprise après
        /// cessation »), relevés dans RIG_DEV (794 et 120 A1_C validées en 2026, leur mention du même code).</summary>
        internal const string EvenementCreationPp = "ICRE", EvenementReprisePp = "IRCRE";

        /// <summary>Ce que le message du geste rappelle de ce que la V3 ne fait pas encore (voir NON REPRIS).</summary>
        internal const string NonReprisCommercant = "Non repris par la V3 : le passage CFE, la réponse au guichet unique (INPI), la pièce d'identité " +
                                                    "du commerçant, le dépôt d'actes joint, le conjoint collaborateur.";

        private static readonly HashSet<string> SaisiesLuesCommercant =
        [
            .. new[] { ChampDemande, ChampArrivee }.Select(c => GesteEcran.Cle(EtapeDemande, c)),
            .. new[] { ChampSiren, ChampImmat, ChampMotif, ChampMicro }.Select(c => GesteEcran.Cle(EtapeDossier, c)),
            .. new[] { ChampCivilite, ChampNom, ChampPrenoms, ChampNomUsage, ChampNaissance, ChampLieu, ChampDepartement, ChampPays, ChampNationalite,
                       ChampDomVoie, ChampDomCp, ChampDomCommune, ChampNomCommercial }.Select(c => GesteEcran.Cle(EtapeCommercant, c)),
            .. new[] { ChampNumeroVoie, ChampTypeVoie, ChampVoie, ChampComplement, ChampCodePostal, ChampCommune, ChampDebut, ChampEnseigne, ChampNic }
                .Select(c => GesteEcran.Cle(EtapeEtablissement, c)),
            .. new[] { ChampActivite, ChampNaf }.Select(c => GesteEcran.Cle(EtapeActivite, c)),
            .. Facturation.Select(c => GesteEcran.Cle(FacturationV2.Etape, c)),
            .. EditionsRcsV2.Saisies([SansLettre, SansFacture, SansKbis]),
            .. ReclamationRefusV2.Saisies,
            GesteEcran.Cle(EtapeReclamation, ChampLettreRefus),
        ];

        public string Procedure => "PROC_IMMATPP";
        public string Ecran => NomEcranCommercant;
        public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

        public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
        {
            // Ce que la demande reçue porte déjà : sa date d'arrivée (la valeur d'un champ que l'agent laisse vide, proposée par « Vérifier »).
            var reprises = new Dictionary<string, string>();
            string S(string etape, string champ) => Saisi(geste, etape, champ) is { Length: > 0 } saisi ? saisi : reprises.GetValueOrDefault(GesteEcran.Cle(etape, champ), "");
            Dictionary<string, string> Propositions() => reprises.Where(p => string.IsNullOrWhiteSpace(geste.Demande.Valeurs.GetValueOrDefault(p.Key)))
                                                                .ToDictionary(p => p.Key, p => p.Value);
            // 0. Une saisie non lue.
            if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLuesCommercant.Contains(v.Key)) is { Key: { } nonLue })
                return IssueGeste.Refuser($"« {nonLue} » n'est pas lu par « Valider la formalité » de la V3 : l'immatriculation l'ignorerait, rien n'est enregistré.");

            // 1. La demande reçue (une A1_C) ; sans numéro, une formalité neuve du guichet, dont la demande est créée à la validation.
            DemandeRecue? demande = null;
            if (S(EtapeDemande, ChampDemande) is { Length: > 0 } numeroDemande)
            {
                var (lue, refusDemande) = await DemandeAsync(geste, numeroDemande, ct, FormaliteCommercant);
                if (lue is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, refusDemande!));
                demande = lue;
            }
            // La décision (GNOVALID, puis 9RMJ21) : celle d'une B1_C, sous le code A1_C ; le nom saisi du commerçant, sinon celui de la demande.
            if (ReclamationRefusV2.Decision(geste).Length > 0)
            {
                var nomSaisi = string.Join(" ", new[] { Saisi(geste, EtapeCommercant, ChampNom).ToUpperInvariant(), Saisi(geste, EtapeCommercant, ChampPrenoms) }
                    .Where(p => p.Length > 0));
                var nomDecision = nomSaisi.Length > 0 ? nomSaisi : demande is null ? "" : NomSansLiaison(demande);
                return await DeciderAsync(geste, demande, FormaliteCommercant, nomDecision, (EtapeCommercant, ChampNom),
                    CommentaireFacture(Saisi(geste, EtapeCommercant, ChampNom), Saisi(geste, EtapeCommercant, ChampNomCommercial)), ct);
            }
            if (Saisi(geste, EtapeReclamation, ChampLettreRefus).Length > 0)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ChampLettreRefus,
                    $"La lettre de refus ne sert qu'à un refus : choisissez « {ReclamationRefusV2.Refuser} », ou videz-la pour valider la formalité."));
            if (Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampCodeMotif).Length > 0 || Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampMotif).Length > 0)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDecision,
                    $"Un motif est saisi sans décision : choisissez « {ReclamationRefusV2.Reclamer} », « {ReclamationRefusV2.Refuser} » ou « {ReclamationRefusV2.Attendre} », ou videz le motif pour valider la formalité."));
            if (demande is not null) reprises = await ReprisePpAsync(geste, demande, ct);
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

            // 1. La date d'arrivée.
            var arrivee = LireDate(EtapeDemande, ChampArrivee, true);
            if (arrivee > jour) Rouge(EtapeDemande, ChampArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour.");

            // 2. Le dossier : SIREN et disponibilité, date d'immatriculation, motif, micro-entrepreneur.
            var siren = S(EtapeDossier, ChampSiren).Replace(" ", "", StringComparison.Ordinal);
            if (siren.Length == 0) Rouge(EtapeDossier, ChampSiren, Obligatoire($"{EtapeDossier} › {ChampSiren}"));
            else if (ControleSiren(siren) is { } refusSiren) Rouge(EtapeDossier, ChampSiren, refusSiren);
            else if (await DossierDuSirenAsync(geste, siren, ct) is { } existant)
                Rouge(EtapeDossier, ChampSiren, $"Le SIREN {FormeLigne.Siren(siren)} est déjà porté par le dossier {FormeLigne.NumeroGestion(existant)} du greffe : une immatriculation principale crée un dossier neuf.");
            var immat = S(EtapeDossier, ChampImmat).Length > 0 ? LireDate(EtapeDossier, ChampImmat, false) : jour;
            if (immat > jour) Rouge(EtapeDossier, ChampImmat, "La date d'immatriculation doit être antérieure ou égale à la date du jour.");
            var motif = S(EtapeDossier, ChampMotif) is { Length: > 0 } m ? m : MotifNouveau;
            if (motif is not (MotifNouveau or MotifReprise))
                Rouge(EtapeDossier, ChampMotif, $"« {motif} » n'est pas un motif d'immatriculation d'un commerçant : « {MotifNouveau} » ou « {MotifReprise} ».");
            var micro = Coche(S(EtapeDossier, ChampMicro));

            // 3. Le commerçant (2RIPP_S) : identité, naissance (VRFAGEPP), domicile.
            var avertissements = new List<string>();
            var civilite = Requis(EtapeCommercant, ChampCivilite).ToUpperInvariant();
            if (civilite.Length > 0 && civilite is not ("MR" or "MME"))
                Rouge(EtapeCommercant, ChampCivilite, $"La civilité « {civilite} » n'est pas celle d'un commerçant dans RIG v2 : MR ou MME.");
            var nom = Requis(EtapeCommercant, ChampNom).ToUpperInvariant();
            var prenoms = Requis(EtapeCommercant, ChampPrenoms);
            var naissance = LireDate(EtapeCommercant, ChampNaissance, true);
            if (naissance >= jour) Rouge(EtapeCommercant, ChampNaissance, "La date de naissance doit être inférieure à la date du jour.");
            else if (naissance is { } ne && Age(ne, jour) is var age && (age >= 90 || age < 18))
                avertissements.Add(age >= 90 ? "Ce commerçant a plus de 90 ans." : "Ce commerçant a moins de 18 ans.");
            var lieu = Requis(EtapeCommercant, ChampLieu);
            var domVoie = Requis(EtapeCommercant, ChampDomVoie);
            var domCp = Requis(EtapeCommercant, ChampDomCp);
            if (domCp.Length > 0 && !CodePostalFrancais(domCp)) Rouge(EtapeCommercant, ChampDomCp, $"Le code postal « {domCp} » doit compter cinq chiffres.");
            var domCommune = Requis(EtapeCommercant, ChampDomCommune);
            var nomUsage = NulSiVide(S(EtapeCommercant, ChampNomUsage))?.ToUpperInvariant();
            var nomCommercial = NulSiVide(S(EtapeCommercant, ChampNomCommercial));
            var departement = NulSiVide(S(EtapeCommercant, ChampDepartement));
            var pays = S(EtapeCommercant, ChampPays) is { Length: > 0 } p ? p.ToUpperInvariant() : "FRA";
            var nationalite = S(EtapeCommercant, ChampNationalite) is { Length: > 0 } nat ? nat.ToUpperInvariant() : "FRA";

            // 4. L'établissement principal (ETB_PCPEC) : son adresse, complète ou vide (le domicile) ; le NIC ; le début ; l'activité (2RPAC_PP).
            var adresseEtab = new[] { ChampVoie, ChampCodePostal, ChampCommune }.Select(c => S(EtapeEtablissement, c)).ToArray();
            var auDomicile = adresseEtab.All(v => v.Length == 0) && S(EtapeEtablissement, ChampNumeroVoie).Length == 0 && S(EtapeEtablissement, ChampTypeVoie).Length == 0
                             && S(EtapeEtablissement, ChampComplement).Length == 0;
            if (!auDomicile)
            {
                foreach (var champ in new[] { ChampVoie, ChampCodePostal, ChampCommune }.Where(c => S(EtapeEtablissement, c).Length == 0))
                    Rouge(EtapeEtablissement, champ, $"« {EtapeEtablissement} › {champ} » est obligatoire quand l'établissement n'est pas au domicile (videz son adresse pour l'y mettre).");
                if (adresseEtab[1].Length > 0 && !CodePostalFrancais(adresseEtab[1]))
                    Rouge(EtapeEtablissement, ChampCodePostal, $"Le code postal « {adresseEtab[1]} » doit compter cinq chiffres.");
            }
            var nic = NulSiVide(S(EtapeEtablissement, ChampNic));
            if (nic is not null && !(nic.Length == 5 && nic.All(char.IsAsciiDigit)))
                Rouge(EtapeEtablissement, ChampNic, $"Le NIC « {nic} » compte cinq chiffres (le SIRET moins le SIREN).");
            var debut = LireDate(EtapeEtablissement, ChampDebut, true);
            var activite = Requis(EtapeActivite, ChampActivite);
            var naf = NulSiVide(S(EtapeActivite, ChampNaf).ToUpperInvariant());

            // 5. Le client à facturer (1CLIENTN, obligatoire).
            if (Saisi(geste, FacturationV2.Etape, FacturationV2.ChampClient).Length == 0)
                erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampClient,
                    "Le client à facturer est obligatoire : une immatriculation se rattache au client choisi à l'étape « Sélection du client » de RIG v2 (son abrégé)."));
            foreach (var etapeVoie in new[] { EtapeEtablissement })
                if (await PersonnesRcs.TypeVoieInconnuAsync(geste, S(etapeVoie, ChampTypeVoie), ct) is { } typeInconnu) Rouge(etapeVoie, ChampTypeVoie, typeInconnu);
            if (erreurs.Count > 0) return (IssueGeste.Refus)IssueGeste.Refuser([.. erreurs]) with { Propositions = Propositions() };

            // 6. L'annonce BODACC de l'évènement, en personne physique (A0010, catégorie CPP), avant toute écriture.
            var evenement = motif == MotifReprise ? EvenementReprisePp : EvenementCreationPp;
            var (annonce, refusBodacc) = await BodaccV2.EvenementAsync(geste, evenement, ct, personnePhysique: true);
            if (annonce is null) return IssueGeste.Refuser(refusBodacc!);
            foreach (var (cle, valeur) in Propositions())
                if (cle.Split(" › ", 2) is [var section, var libelle]) geste.Proposer(section, libelle, valeur);

            // La facture (RCSIMPPP), tarifée à la date d'arrivée, avant toute écriture : le titre RCIPP, la création 21-41 hors micro-entreprise,
            // les frais des réclamations. Un micro-entrepreneur sans réclamation n'a pas de facture (ULT_ART_MICROE.cs : processus non facturable),
            // sauf les articles que l'agent saisit lui-même ; son client est contrôlé.
            var designation = $"{nom} {prenoms.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]}";
            var entite = new DepotsRcsV2.EntiteRcs(true, 0, "", FormaliteCommercant.TypeRcs, false, true, designation, null);
            var articles = new List<FacturationV2.ArticleDemande> { new("21-RCIPP", 1, CommentaireFacture(nom, nomCommercial)) };
            if (!micro) articles.Add(new FacturationV2.ArticleDemande("21-41", 1));
            var reclamee = demande?.Etat == "N" && evenementEnAttente is not null;
            if (reclamee) articles.AddRange(FraisReclamations(await NombreReclamationsAsync(geste, evenementEnAttente!.Value, ct)));
            var facturable = !micro || reclamee || Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length > 0;
            FacturationV2.Preparation? facturation = null;
            if (facturable)
            {
                var (preparee, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, FormaliteCommercant.Code, articles, arrivee!.Value, demande?.Inpi ?? false, ct);
                if (preparee is null) return refusFacturation!;
                facturation = preparee;
            }
            else
            {
                var (client, _, refusClient) = await FacturationV2.ClientsAsync(geste, entite, FormaliteCommercant.Code, ct);
                if (client is null) return refusClient!;
            }

            // ------------------------------------------------ LES ECRITURES (9RMJ01)
            var demandeNeuve = demande is null;
            if (demande is null)
            {
                var (creee, refusCreation) = await CreerDemandeAsync(geste, FormaliteCommercant.Code, "A", ct);
                if (creee is null) return IssueGeste.Refuser(refusCreation!);
                demande = new DemandeRecue(creee.Id, creee.Numero, "", creee.IdAffaire, geste.Maintenant, false, Code: FormaliteCommercant.Code);
            }
            var (numArrivee, r1) = demande.IdAction is { } actionArrivee ? (await NumeroArriveeAsync(geste, actionArrivee, ct), null)
                                                                         : await NumeroAsync(geste, "RA1", arrivee!.Value.Year, ct);
            if (numArrivee is null) return IssueGeste.Refuser(r1 ?? $"L'action du registre {demande.IdAction} de la demande {demande.Numero} est introuvable.");
            var (gestion, r2) = await NumeroAsync(geste, "RGA", immat!.Value.Year, ct);
            if (gestion is null) return IssueGeste.Refuser(r2!);
            var (chrono, r3) = await NumeroAsync(geste, "RC1", jour.Year, ct);
            if (chrono is null) return IssueGeste.Refuser(r3!);
            var (numCasier, r4) = await NumeroAsync(geste, "RCJN", jour.Year, ct);
            if (numCasier is null) return IssueGeste.Refuser(r4!);

            // Le domicile et l'établissement (le domicile s'il n'a pas d'autre adresse).
            var domicile = await AdresseAsync(geste, "", "", domVoie, "", domCp, domCommune, ct);
            var adresseEtablissement = auDomicile ? domicile
                : await AdresseAsync(geste, S(EtapeEtablissement, ChampNumeroVoie), S(EtapeEtablissement, ChampTypeVoie), adresseEtab[0],
                                     S(EtapeEtablissement, ChampComplement), adresseEtab[1], adresseEtab[2], ct);
            var premierPrenom = prenoms.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            var idEntreprise = await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Physique, new Dictionary<string, object?>
            {
                ["IdAdresse"] = adresseEtablissement, ["SirenDeclare"] = siren, ["Civilite"] = civilite, ["Denomination"] = designation, ["Patronyme"] = nom,
                ["Prenom"] = premierPrenom, ["DateNaissance"] = naissance, ["FormeJuridique"] = "PP", ["ComplementDenomination"] = nomCommercial,
                ["CodeNaf"] = naf,
            }, ct);
            var idDossier = await geste.InsererAsync("rec.DossierRcs", "Id", new Dictionary<string, object?>
            {
                ["IdEntreprise"] = idEntreprise, ["TypeRcs"] = FormaliteCommercant.TypeRcs, ["NumeroGestion"] = gestion, ["Siren"] = siren, ["DateImmatriculation"] = immat,
                ["MotifImmatriculation"] = motif == MotifReprise ? "2" : "1", ["ProvisoirementSans"] = false, ["CompteurMaj"] = (short)0, ["DateMaj"] = jour,
                ["EtatDossier"] = "1", ["EtatInfo"] = "1", ["EtatVax"] = "0101", ["DateMajInfogreffe"] = jour, ["DateMajIntergreffe"] = jour,
                ["InscritRegistreMetiers"] = false, ["EtatInfogreffeAnterieur"] = (byte)0, ["ModificationInterne"] = false, ["SirenProvisoire"] = false,
                ["Accre"] = false, ["AutoEntrepreneur"] = micro, ["Eirl"] = false, ["DatePremiereImmatriculation"] = immat, ["AutoEntrepreneurRegularise"] = false,
            }, ct);
            // Le nom commercial n'est pas sur l'inscrit (INSPP_NOM_COMMERCIAL NULL pour 7035488 de RIG_DEV, « Livreur flash ») : il est en complément
            // de désignation, sur l'établissement et dans l'annonce.
            await InsererAsync(geste, "v2.INSCRIT_PP", "INSPP_ID_INSPP", Present(await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PP", ct), new Dictionary<string, object?>
            {
                ["INSPP_ID_DSRCS"] = idDossier, ["INSPP_ID_ADRBS"] = domicile, ["INSPP_CIVILITE"] = civilite, ["INSPP_PATRONYME"] = nom,
                ["INSPP_PRENOMS_ETAT_CIVIL"] = prenoms, ["INSPP_NOM_USAGE"] = nomUsage ?? nom, ["INSPP_PRENOM_USAGE"] = premierPrenom,
                ["INSPP_DATE_NAISSANCE"] = naissance, ["INSPP_LIEU_NAISSANCE"] = lieu,
                ["INSPP_DEPARTEMENT_NAISS"] = departement, ["INSPP_PAYS"] = pays, ["INSPP_NATIONALITE"] = nationalite, ["INSPP_CONJOINT_COLLABO"] = false,
                ["INSPP_ETAT_INFO"] = "1", ["INSPP_CESS_DECES"] = false, ["INSPP_TUTELLE"] = false, ["INSPP_CURATELLE"] = false,
                ["INSPP_CONJOINT_SALARIE"] = false, ["INSPP_FORAIN"] = false,
            }), ct);

            // Les activités : celle du dossier (le NAF seul) et celle de l'établissement (l'activité déclarée).
            var colActivite = await EditionsV2.ColonnesAsync(geste, "v2.ACTIVITE", ct);
            Dictionary<string, object?> Activite(int? dossier) => new()
            {
                ["ACTVT_ID_DSRCS"] = dossier, ["ACTVT_ACTIVITE_DECLAREE"] = dossier is null ? activite : null, ["ACTVT_CODE_NAF"] = naf,
                ["ACTVT_ACTIVITE_AMBULANTE"] = false, ["ACTVT_ACTIVITE_FORAINE"] = false, ["ACTVT_ACTIVITE_REGLEMENTEE"] = false, ["ACTVT_ETAT_INFO"] = "1",
                ["ACTVT_PERMANENTE"] = false, ["ACTVT_SAISONNIERE"] = false,
            };
            await geste.InsererAsync("v2.ACTIVITE", "ACTVT_ID_ACTVT", Present(colActivite, Activite(idDossier)), ct);
            var idActiviteEtab = await geste.InsererAsync("v2.ACTIVITE", "ACTVT_ID_ACTVT", Present(colActivite, Activite(null)), ct);

            // L'action A1_C (sans dépôt), son inscription I, son évènement et sa mention.
            var idInscription = await geste.InsererAsync("v2.INSCRIPTION_RCS", "INSRC_ID_INSRC", Present(await EditionsV2.ColonnesAsync(geste, "v2.INSCRIPTION_RCS", ct),
                new Dictionary<string, object?>
                {
                    ["INSRC_NUM_CHRONO"] = chrono, ["INSRC_TYPE_INS_RCS"] = "I", ["INSRC_DATE_FORMALITE"] = geste.Maintenant, ["INSRC_ENVOI_INPI"] = true,
                    ["INSRC_ETAT_INFO"] = "1", ["INSRC_INPI_ETAT"] = "0",
                }), ct);
            int idAction;
            if (demande.IdAction is { } actionExistante)
            {
                idAction = actionExistante;
                await geste.EcrireAsync("""
                    UPDATE rec.ActionRegistre SET IdDossier = @dossier, IdInscriptionRegistre = @inscription, EtatInfo = '1', EtatAction = '1' WHERE Id = @id
                    """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@inscription", idInscription), new SqlParameter("@id", idAction));
            }
            else
                idAction = await geste.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = idDossier, ["IdInscriptionRegistre"] = idInscription, ["NumeroArrivee"] = numArrivee, ["DateArrivee"] = arrivee!.Value,
                    ["CodeProcessus"] = FormaliteCommercant.Code, ["EtatInfo"] = "1", ["EtatAction"] = "1", ["SurNotification"] = false,
                }, ct);
            await InsererAsync(geste, "v2.EVENEMENT_RCS", "EVNRC_ID_EVNRC", new Dictionary<string, object?>
            {
                ["EVNRC_ID_ACTRC"] = idAction, ["EVNRC_NUM_ORDRE"] = (short)1, ["EVNRC_CODE_EVENEMENT_RCS"] = evenement, ["EVNRC_DATE_EFFET"] = debut,
                ["EVNRC_OBJET_DEPOT"] = true,
                ["EVNRC_TEXTE_EVENEMENT"] = evenement == EvenementReprisePp ? $"Reprise de l'activité non salariée du {debut:dd/MM/yyyy}"
                                                                            : $"Immatriculation d'une personne physique (création) du {debut:dd/MM/yyyy}",
            }, ct);
            if (await DemandeClotureeV2.TableAsync(geste, "v2.MENTION_OBSERVATION", ct))
                await geste.InsererAsync("v2.MENTION_OBSERVATION", "MNTOB_ID_MNOBS", Present(await EditionsV2.ColonnesAsync(geste, "v2.MENTION_OBSERVATION", ct),
                    new Dictionary<string, object?>
                    {
                        ["MNTOB_ID_DSRCS"] = idDossier, ["MNTOB_ID_ACTRC"] = idAction, ["MNTOB_DIFFUSABLE"] = false, ["MNTOB_NUM_ORDRE"] = (short)1,
                        ["MNTOB_DATE_MENTION"] = jour, ["MNTOB_CODE_MENTION"] = evenement, ["MNTOB_NUM_MENTION"] = chrono, ["MNTOB_ETAT_INFO"] = "1",
                        ["MNTOB_DIFFUSABLE_HISTO"] = true, ["MNTOB_ARTICLE60_A_ENVOYER"] = true,
                    }), ct);

            // L'établissement principal EPP (rang 1, création, exploitation directe, catégorie EP, état CFE O) ; le NIC saisi ou repris, sans valeur d'office.
            var greffe = await BodaccV2.CodeGreffeAsync(geste, ct);
            await InsererAsync(geste, "v2.ETABLISSEMENT", "ETBLS_ID_ETBLS", Present(await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT", ct), new Dictionary<string, object?>
            {
                ["ETBLS_ID_DSRCS"] = idDossier, ["ETBLS_ID_ADRBS"] = adresseEtablissement, ["ETBLS_ID_ACTRC"] = idAction, ["ETBLS_NUM_ORDRE"] = 1,
                ["ETBLS_TYPE_ADRESSE"] = "EPP", ["ETBLS_ACTIVITE_IDEM"] = false, ["ETBLS_NIC"] = nic, ["ETBLS_ETAT_INFO"] = "1", ["ETBLS_ADRESSE_IDEM"] = false,
                ["ETBLS_COMMERCIAL"] = true, ["ETBLS_SUPPRIME"] = false, ["ETBLS_CODE_GREFFE"] = greffe, ["ETBLS_ETAT_ETBLS_CFE"] = "O",
                ["ETBLS_CATEGORIE_ETBLS_CFE"] = "EP", ["ETBLS_PERMANENT"] = true, ["ETBLS_ID_ACTVT"] = idActiviteEtab, ["ETBLS_DATE_DEBUT"] = debut,
                ["ETBLS_ORIGINE_FONDS"] = "C", ["ETBLS_MODE_EXPLOITATION"] = "D", ["ETBLS_ENSEIGNE"] = NulSiVide(S(EtapeEtablissement, ChampEnseigne)),
                ["ETBLS_NOM_COMMERCIAL"] = nomCommercial,
            }), ct);

            // Le casier judiciaire du commerçant (RCJU : état 1 « à envoyer », motif IRC, comme la demande 7028686 de RIG_DEV).
            var colCasier = await EditionsV2.ColonnesAsync(geste, "v2.CASIER_JUDICIAIRE", ct);
            if (colCasier.Contains("CSRJD_ID_ACTRC"))
                await InsererAsync(geste, "v2.CASIER_JUDICIAIRE", "CSRJD_ID_CSRJD", Present(colCasier, new Dictionary<string, object?>
                {
                    ["CSRJD_ID_ACTRC"] = idAction, ["CSRJD_NUM_ORDRE"] = (short)1, ["CSRJD_SEXE"] = civilite == "MR" ? "M" : "F", ["CSRJD_PATRONYME"] = nom,
                    ["CSRJD_PRENOMS_ETAT_CIVIL"] = prenoms, ["CSRJD_NOM_USAGE"] = nomUsage ?? nom, ["CSRJD_DATE_NAISSANCE"] = naissance,
                    ["CSRJD_DATE_NAISS_FORCEE"] = false, ["CSRJD_LIEU_NAISSANCE"] = lieu, ["CSRJD_DEPARTEMENT_NAISS"] = departement, ["CSRJD_PAYS"] = pays,
                    ["CSRJD_NOM_PERE"] = nom, ["CSRJD_ETAT_CJN"] = "1", ["CSRJD_ETAT_INFO"] = "1", ["CSRJD_NATIONALITE"] = nationalite,
                    ["CSRJD_NUM_CHRONO"] = numCasier, ["CSRJD_DATE_HEURE_CREATION"] = geste.Maintenant, ["CSRJD_CODE_MOTIF"] = "IRC",
                }), ct);

            // La demande validée (« F26/009935- » : le chronologique, sans dépôt), avec son affaire ; son arrivée, sa catégorie et son rapport général.
            var idAffaire = await AffaireAsync(geste, demande, ct);
            await geste.EcrireAsync("""
                UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V', DMND_EN_COURS = 0, DMND_ID_DSRCS = @dossier, DMND_ID_ACTRC = @action,
                       DMND_NUM_INDICATIF = @gestion, DMND_LES_NUMEROS = LEFT(@numeros, 128), DMND_DATE_VALIDATION = @maintenant,
                       DMND_NOM = CASE WHEN NULLIF(LTRIM(RTRIM(DMND_NOM)), '') IS NULL THEN LEFT(@nom, 255) ELSE DMND_NOM END
                WHERE DMND_ID_DMND = @id
                """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@action", idAction), new SqlParameter("@gestion", gestion),
                new SqlParameter("@numeros", $"{chrono}-"), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@nom", designation),
                new SqlParameter("@id", demande.Id));
            var refusRapport = await RapportAsync(geste, demande.Id, demandeNeuve, "V", FormaliteCommercant.Code, ct);
            if (refusRapport is not null) return IssueGeste.Refuser(refusRapport);
            if (evenementEnAttente is { } evenementRepondu)
                await ReclamationRefusV2.ReceptionAsync(geste, evenementRepondu, reception!.Value, survenus: true, ct);

            // La facture (RCSIMPPP puis 9VALCLI), les éditions « lot un », l'annonce BODACC A0010.
            FacturationV2.Facturation? facture = null;
            int? idClientCree = null;
            if (facturation is not null)
            {
                var (ecrite, cree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, idAffaire), ct);
                if (ecrite is null) return IssueGeste.Refuser(refusFacture!);
                (facture, idClientCree) = (ecrite, cree);
                if (reclamee) await FraisReclamationAsync(geste, evenementEnAttente!.Value, ecrite.Articles, ct);
            }
            var editions = new List<string>();
            foreach (var (code, ordre, nombre, sceau, bac, sans, libelle) in new (string, short, short, string, string, string, string)[]
                     {
                         ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"),
                         ("FACT_3_IMP", 2, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture"),
                         ("KBISXML_1_PDF", 4, (short)(micro ? 1 : 4), "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
                     })
                if (!Coche(Saisi(geste, EditionsRcsV2.Etape, sans)) && (code != "FACT_3_IMP" || facture is not null))
                {
                    await LignesEditionV2.AjouterAsync(geste, demande.Id, code, ordre, null, sceau, ct, nombre, bac, rectoVerso: true, differe: true);
                    editions.Add(libelle);
                }
            // Le Kbis XML regenere sans Kbis edite, si la saisie du moteur porte l'ULT 3MAJKBIS (MessagesBatchV2.KbisApresValidationAsync, lot 51).
            var (kbis, refusKbis) = await MessagesBatchV2.KbisApresValidationAsync(geste, demande.Id, demande.Numero, idDossier, ct);
            if (refusKbis is not null) return IssueGeste.Refuser(refusKbis);
            if (kbis is not null) editions.Add(KbisXmlDemande);
            var annonceEcrite = annonce with
            {
                Etat = BodaccV2.AEnvoyer, StatutRcs = "A", Denomination = null, Forme = null, Sigle = null, AdresseSiege = null, CodeGreffe = greffe,
            };
            var idAnnonce = await BodaccV2.EcrireImmatriculationAsync(geste, annonceEcrite, idAction,
                new BodaccV2.Immatriculation(null, null, false, activite, debut, []), ct, null,
                new BodaccV2.Commercant(nom, prenoms, nomUsage ?? nom, nomCommercial, adresseEtablissement));

            var message = $"Immatriculation enregistrée dans la base du greffe : dossier {FormeLigne.NumeroGestion(gestion)} de {designation} " +
                          $"(SIREN {FormeLigne.Siren(siren)}), demande {demande.Numero} validée, arrivée {numArrivee}, inscription {chrono}, " +
                          $"évènement {evenement}, casier judiciaire à interroger : {numCasier} ; " +
                          (facture is not null ? facture.Message() : "sans facture (micro-entrepreneur, émoluments non dus)") +
                          $" ; éditions mises dans la file : {(editions.Count == 0 ? "aucune" : string.Join(", ", editions))} ; " +
                          $"{BodaccV2.Message(annonceEcrite)}. {NonReprisCommercant}";
            if (avertissements.Count > 0) message += " Attention : " + string.Join(" ", avertissements);
            return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
            [
                new TraceGeste("dossier", $"le dossier RCS {FormeLigne.NumeroGestion(gestion)}", idDossier.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Gestion = gestion, Siren = siren, Designation = designation, Demande = demande.Numero, Arrivee = numArrivee, Chrono = chrono,
                          Evenement = evenement, MicroEntrepreneur = micro, Casier = numCasier }),
                .. (facture?.Traces(idClientCree) ?? []),
                new TraceGeste("dossier", $"l'annonce BODACC {annonce.Type} du dossier {FormeLigne.NumeroGestion(gestion)}", idAnnonce.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new { annonce.Type, Etat = annonceEcrite.Etat, Action = idAction }),
            ]);
        }

        /// <summary>
        /// CE QUE LA DEMANDE RECUE PORTE DEJA, clé « Section › Libellé » de l'écran : sa date d'arrivée, et ce que le flux du guichet unique a posé
        /// dans SA saisie du moteur VB6 (UltsAsync) -- relevé dans RIG_DEV le 08/12/2026 sur l'A1_C D2608300073 (7028670, Thomas MORALES, non validée,
        /// lot29b\q-a1c-3.sql) : 1RA1 (ACTION_RCS.DATE_ARRIVEE, DOSSIER_RCS.SIREN, MOTIF_IMMAT, AUTO_ENTREPRENEUR), 2RIPP_S (INSCRIT_PP : CIVILITE,
        /// PATRONYME, PRENOMS_ETAT_CIVIL, NOM_USAGE, NOM_COMMERCIAL, DATE_NAISSANCE, LIEU_NAISSANCE, DEPARTEMENT_NAISS, PAYS, NATIONALITE ; le domicile
        /// ADRESSE_BASE.ID_ADRBS « id@lignes »), ETB_PCPEC (ETABLISSEMENT : DATE_DEBUT, ENSEIGNE, NOM_COMMERCIAL, NIC ; son adresse, laissée vide si
        /// c'est le domicile ; RAEE_1C : l'activité déclarée et son NAF), 2RPAC_PP (ACTIVITE.CODE_NAF). Une demande sans saisie ne rend que sa date.
        /// </summary>
        private static async Task<Dictionary<string, string>> ReprisePpAsync(GesteEnCours geste, DemandeRecue demande, CancellationToken ct)
        {
            var reprises = new Dictionary<string, string>();
            void Poser(string etape, string champ, string? valeur) { if (!string.IsNullOrWhiteSpace(valeur)) reprises.TryAdd(GesteEcran.Cle(etape, champ), valeur.Trim()); }
            var ults = await UltsAsync(geste, demande.Id, ct);
            string? V(string etape, string table, string attribut, string? operation = null) =>
                ults.FirstOrDefault(u => u.Etape == etape && u.Occurrence == 1 && u.Table == table && u.Attribut == attribut
                                         && (operation is null || u.Operation == operation))?.Valeur is { } v && v.Trim().Length > 0 ? v.Trim() : null;
            Poser(EtapeDemande, ChampArrivee, JourUlt(V("1RA1", "ACTION_RCS", "DATE_ARRIVEE")) ?? demande.Creation?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (ults.Count == 0) return reprises;
            Poser(EtapeDossier, ChampSiren, V("1RA1", "DOSSIER_RCS", "SIREN"));
            Poser(EtapeDossier, ChampMotif, V("1RA1", "DOSSIER_RCS", "MOTIF_IMMAT") switch { "1" => MotifNouveau, "2" => MotifReprise, _ => null });
            Poser(EtapeDossier, ChampMicro, V("1RA1", "DOSSIER_RCS", "AUTO_ENTREPRENEUR") is "1" ? "true" : null);
            string? P(string attribut) => V("2RIPP_S", "INSCRIT_PP", attribut);
            Poser(EtapeCommercant, ChampCivilite, P("CIVILITE"));
            Poser(EtapeCommercant, ChampNom, P("PATRONYME"));
            Poser(EtapeCommercant, ChampPrenoms, P("PRENOMS_ETAT_CIVIL"));
            // Le nom d'usage n'est repris que s'il differe du patronyme (RIG v2 y recopie le patronyme : « MORALES », « MORALES »).
            if (P("NOM_USAGE") is { } usage && !string.Equals(usage, P("PATRONYME"), StringComparison.OrdinalIgnoreCase)) Poser(EtapeCommercant, ChampNomUsage, usage);
            Poser(EtapeCommercant, ChampNaissance, JourUlt(P("DATE_NAISSANCE")));
            Poser(EtapeCommercant, ChampLieu, P("LIEU_NAISSANCE"));
            Poser(EtapeCommercant, ChampDepartement, P("DEPARTEMENT_NAISS"));
            Poser(EtapeCommercant, ChampPays, P("PAYS"));
            Poser(EtapeCommercant, ChampNationalite, P("NATIONALITE"));
            Poser(EtapeCommercant, ChampNomCommercial, P("NOM_COMMERCIAL") ?? V("ETB_PCPEC", "ETABLISSEMENT", "NOM_COMMERCIAL"));
            var adresseDomicile = V("2RIPP_S", "ADRESSE_BASE", "ID_ADRBS");
            if (await AdresseRepriseAsync(geste, adresseDomicile, ct) is { } domicile)
            {
                Poser(EtapeCommercant, ChampDomVoie, string.Join(" ", new[] { domicile.Numero, domicile.Type, domicile.Voie }.Where(p => !string.IsNullOrWhiteSpace(p))));
                Poser(EtapeCommercant, ChampDomCp, domicile.CodePostal);
                Poser(EtapeCommercant, ChampDomCommune, domicile.Commune);
            }
            // L'établissement : son adresse s'il n'est pas au domicile (meme identifiant d'adresse : 147818 pour D2608300073, laissée vide).
            var adresseEtab = V("ETB_PCPEC", "ADRESSE_BASE", "ID_ADRBS");
            static string? Id(string? valeur) => valeur?.Split('@', 2)[0];
            if (adresseEtab is not null && Id(adresseEtab) != Id(adresseDomicile) && await AdresseRepriseAsync(geste, adresseEtab, ct) is { } etab)
            {
                Poser(EtapeEtablissement, ChampNumeroVoie, etab.Numero);
                Poser(EtapeEtablissement, ChampTypeVoie, etab.Type);
                Poser(EtapeEtablissement, ChampVoie, etab.Voie);
                Poser(EtapeEtablissement, ChampComplement, etab.Complement);
                Poser(EtapeEtablissement, ChampCodePostal, etab.CodePostal);
                Poser(EtapeEtablissement, ChampCommune, etab.Commune);
            }
            Poser(EtapeEtablissement, ChampDebut, JourUlt(V("ETB_PCPEC", "ETABLISSEMENT", "DATE_DEBUT")));
            Poser(EtapeEtablissement, ChampEnseigne, V("ETB_PCPEC", "ETABLISSEMENT", "ENSEIGNE"));
            Poser(EtapeEtablissement, ChampNic, V("ETB_PCPEC", "ETABLISSEMENT", "NIC"));
            Poser(EtapeActivite, ChampActivite, V("ETB_PCPEC", "ACTIVITE", "ACTIVITE_DECLAREE", "RAEE_1C"));
            Poser(EtapeActivite, ChampNaf, V("2RPAC_PP", "ACTIVITE", "CODE_NAF") ?? V("ETB_PCPEC", "ACTIVITE", "CODE_NAF", "RAEE_1C"));
            return reprises;
        }

        /// <summary>Le commentaire du titre de la facture d'un commerçant (RDOS 0COMFACT de RIG v2) : « PP <NOM> <nom commercial> » -- « PP DOS REIS »
        /// et « PP BERAUD » suivis d'une espace (validations D2608300090 et D2606500902), « PP » et deux espaces au refus D2607900022 (rien de saisi).
        /// La saisie de l'A1_C D2608300073 le prépare de même (RDOS_1C, « #FACTURATION #COMMENTAIRE » = « PP MORALES » et une espace, sans nom
        /// commercial). La seconde partie, vide partout, est tenue pour le nom commercial : à confirmer sur une demande qui en porte un.</summary>
        private static string CommentaireFacture(string nom, string? nomCommercial) => $"PP {nom.Trim().ToUpperInvariant()} {nomCommercial?.Trim()}";
    }
}
