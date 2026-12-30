using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

internal sealed partial class EcrivainModificationRcs
{
    /// <summary>
    /// « Avis préalable au BODACC » (BOAP) : la vente d'un fonds de commerce s'annonce avant que la formalite de l'acheteur soit inscrite. Lot 39 du plan-9ec7f16d, 25/12/2026. La demande, le client, la facture,
    /// la reclamation et le refus sont ceux d'une modification (meme moteur VB6, memes etapes) ; ici, ce qui en differe.
    ///
    /// SOURCE (ancien RIG) : le processus VB6 BOAP (`RigV3.Repetition modele-processus BOAP` : etapes 1RENQI, 4RBOAP, 9INF_AP), et ce que ses 250 validations ont ecrit dans RIG_DEV depuis 2025 :
    ///   - LE FONDS : un etablissement « non qualifie » (NQ) du dossier de l'acheteur, son activite, sa mutation (l'acte, le prix, les annonces legales, les oppositions) et l'ancien proprietaire (PPRO) ;
    ///   - L'ACTION : code BOAP, etat 2 (1 apres une reclamation : 5 sur 5 des 20 tirees au sort), ni inscription, ni evenement, ni mention ; le dossier ne change pas ;
    ///   - L'ANNONCE : A0002 (personne morale) ou A0001 (personne physique), tarif 0, prealable, numerotee dans la serie RAP (« 26AP00033 ») ; categorie VPMAC ou VPMAS (VPPAC ou VPPAS) selon que l'etablissement
    ///     est principal ou non ; son detail nomme l'ancien proprietaire ;
    ///   - LA FACTURE : 21-BOAP, 0 €, et sa composition (l'avis 140, la remise 902, la lettre 801) ; 21-RCREJ et 21-1 apres une reclamation ; editee tout de suite au rang 1 ;
    /// NON REPRIS : l'acheteur NON INSCRIT au registre du greffe (NON_INSCRIT, 22 validations sur 250) et la branche d'activite (aucune depuis 2025).
    /// </summary>
    internal sealed class AvisPrealable : IEcrivainEcran
    {
        internal const string Code = "BOAP";
        public string Procedure => "PROC_BOAP";
        public string Ecran => "Avis préalable au BODACC";
        public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

        // Les étapes et champs du descripteur (Pont/EcransGeneres/AvisPrealable.cs), au mot près.
        private const string EtapeFonds = "Fonds acheté", EtapeVente = "Vente", EtapeAncien = "Ancien propriétaire", EtapeAnnonce = "Annonce";
        private const string ChampQualite = "Qualité", ChampVoieNumero = "N° de voie", ChampVoieType = "Type de voie", ChampVoieNom = "Voie", ChampComplementAdresse = "Complément d'adresse", ChampCp = "Code postal", ChampVille = "Commune",
                             ChampActiviteFonds = "Activité", ChampDebut = "Début d'activité", ChampAvecSalarie = "Salariés présents";
        private const string ChampNatureActe = "Nature de l'acte", ChampDateActe = "Date de l'acte", ChampPrix = "Prix", ChampBureau = "Enregistré à", ChampEnregistreLe = "Enregistré le", ChampReference = "Dossier d'enregistrement",
                             ChampOppositions = "Oppositions", ChampJal = "Journal d'annonces légales", ChampParution = "Date de parution", ChampLien = "Seconde parution", ChampParution2 = "Date de la seconde parution";
        private const string ChampCiviliteAncien = "Civilité", ChampDenominationAncien = "Dénomination", ChampPatronymeAncien = "Nom de naissance", ChampPrenomsAncien = "Prénoms", ChampUsageAncien = "Nom d'usage", ChampSirenAncien = "SIREN",
                             ChampGreffeAncien = "Code du greffe", ChampGestionAncien = "Numéro de gestion";
        private const string ChampJouissance = "Entrée en jouissance", ChampDescriptif = "Texte de l'annonce", ChampNom = "Nom de la demande";

        private static readonly Dictionary<string, (string Bodacc, string Phrase, bool Principal)> Qualites = new()
        {
            ["Établissement principal"] = ("PRI", "Etablissement principal", true), ["Établissement complémentaire"] = ("CPL", "Etablissement complémentaire", false),
        };

        internal static readonly Dictionary<string, (string Code, string Phrase)> Actes = new() { ["Acte sous seing privé"] = ("SSP", "Acte sous seing privé"), ["Acte authentique"] = ("AUT", "Acte Authentique") };

        private static readonly Dictionary<string, string> Liens = new() { ["Rectificatif"] = "RE", ["Et aussi"] = "ET" };

        private static readonly HashSet<string> Lues =
        [
            .. new[] { ChampDemande, ChampArrivee, ChampNom }.Select(c => GesteEcran.Cle(EtapeDemande, c)), GesteEcran.Cle(EtapeDossier, ChampGestion),
            .. new[] { ChampQualite, ChampVoieNumero, ChampVoieType, ChampVoieNom, ChampComplementAdresse, ChampCp, ChampVille, ChampActiviteFonds, ChampDebut, ChampAvecSalarie }.Select(c => GesteEcran.Cle(EtapeFonds, c)),
            .. new[] { ChampNatureActe, ChampDateActe, ChampJouissance, ChampPrix, ChampBureau, ChampEnregistreLe, ChampReference, ChampOppositions, ChampJal, ChampParution, ChampLien, ChampParution2 }.Select(c => GesteEcran.Cle(EtapeVente, c)),
            .. new[] { ChampCiviliteAncien, ChampDenominationAncien, ChampPatronymeAncien, ChampPrenomsAncien, ChampUsageAncien, ChampSirenAncien, ChampGreffeAncien, ChampGestionAncien, ChampVoieNumero, ChampVoieType, ChampVoieNom,
                ChampComplementAdresse, ChampCp, ChampVille }.Select(c => GesteEcran.Cle(EtapeAncien, c)),
            GesteEcran.Cle(EtapeAnnonce, ChampDescriptif), .. Facturation.Append(FacturationV2.ChampAttention).Select(c => GesteEcran.Cle(FacturationV2.Etape, c)), .. EditionsRcsV2.Saisies([SansLettre, SansFacture]), .. ReclamationRefusV2.Saisies,
            GesteEcran.Cle(EtapeReclamation, ChampLettreRefus), GesteEcran.Cle(EtapeReclamation, EcrivainImmatriculation.ChampCopieCfe),
        ];

        public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
        {
            string S(string etape, string champ) => Saisi(geste, etape, champ);
            if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !Lues.Contains(v.Key)) is { Key: { } nonLue })
                return IssueGeste.Refuser($"« {nonLue} » n'est pas lu par « Valider l'avis » de la V3 : l'avis l'ignorerait, rien n'est enregistré.");
            var jour = geste.Maintenant.Date;
            var erreurs = new List<ChampEnErreur>();
            void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
            DateTime? Jour(string etape, string champ, bool requis = false, bool futur = false)
            {
                var texte = S(etape, champ);
                if (texte.Length == 0) { if (requis) Rouge(etape, champ, Obligatoire($"{etape} › {champ}")); return null; }
                if (Date(texte) is not { } d) { Rouge(etape, champ, $"« {etape} › {champ} » : date illisible ({texte})."); return null; }
                if (!futur && d.Date > jour) Rouge(etape, champ, $"« {champ} » doit être antérieure ou égale à la date du jour.");
                return d.Date;
            }
            string Requis(string etape, string champ)
            {
                if (S(etape, champ) is { Length: > 0 } v) return v;
                Rouge(etape, champ, Obligatoire($"{etape} › {champ}"));
                return "";
            }

            // La demande : reprise par son numero (une reclamation y repond), sinon ouverte par ce geste, comme RIG v2 au lancement de BOAP.
            var numeroDemande = S(EtapeDemande, ChampDemande);
            var arriveeSaisie = Jour(EtapeDemande, ChampArrivee);
            DemandeRecue? demande = null;
            if (numeroDemande.Length > 0)
            {
                (demande, var refusDemande) = await DemandeAsync(geste, numeroDemande, ct, avis: true);
                if (demande is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, refusDemande!));
            }
            var (dossier, refusDossier) = await DossierAsync(geste, demande ?? new DemandeRecue(0, Code, "", "", null, jour, false, "", "", null, null), S(EtapeDossier, ChampGestion), ct);
            if (dossier is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, demande is null && S(EtapeDossier, ChampGestion).Length == 0 ? Obligatoire($"{EtapeDossier} › {ChampGestion}") : refusDossier!));
            var gestion = FormeLigne.NumeroGestion(dossier.Gestion);
            if (await NommeAsync(geste, dossier, ct) is not { } acheteur) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDossier, ChampGestion, $"Le dossier {gestion} n'a pas d'inscrit : son avis ne peut pas nommer l'acheteur."));
            if (ReclamationRefusV2.Decision(geste).Length > 0)
            {
                if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
                (demande, var refusOuverture) = demande is null ? await OuvrirAsync(geste, dossier, acheteur, ct) : (demande, null);
                return demande is null ? IssueGeste.Refuser(refusOuverture!) : await DeciderAsync(geste, demande, dossier with { Denomination = acheteur.Commentaire }, ct);
            }

            var enAttente = demande?.Etat is "N" or "W" ? await ReclamationRefusV2.EvenementAsync(geste, demande.Id, TypeEvenementAttendu, ct) : null;
            var reception = Jour(EtapeReclamation, ReclamationRefusV2.ChampDateReception, requis: enAttente is not null);
            if (reception is not null && enAttente is null) Rouge(EtapeReclamation, ReclamationRefusV2.ChampDateReception, "La demande n'est ni en réclamation ni en attente : la date de réception ne sert qu'à la réponse à une réclamation.");
            if (new[] { ChampLettreRefus, ReclamationRefusV2.ChampCodeMotif, ReclamationRefusV2.ChampMotif, EcrivainImmatriculation.ChampCopieCfe }.FirstOrDefault(c => S(EtapeReclamation, c) is { Length: > 0 } v && v != "false") is { } sansDecision)
                Rouge(EtapeReclamation, sansDecision, "Ce champ ne sert qu'à une réclamation, une mise en attente ou un refus : choisissez la décision, ou videz-le pour valider l'avis.");

            (string Bodacc, string Phrase, bool Principal) qualite = default;
            if (Requis(EtapeFonds, ChampQualite) is { Length: > 0 } q && !Qualites.TryGetValue(q, out qualite)) Rouge(EtapeFonds, ChampQualite, $"« {q} » : choisissez {string.Join(", ", Qualites.Keys)}.");
            AdresseSaisie Adresse(string etape) => new(S(etape, ChampVoieNumero), S(etape, ChampVoieType), Requis(etape, ChampVoieNom), S(etape, ChampComplementAdresse), Requis(etape, ChampCp), Requis(etape, ChampVille));
            var adresseFonds = Adresse(EtapeFonds);
            var activite = Requis(EtapeFonds, ChampActiviteFonds);
            var debut = Jour(EtapeFonds, ChampDebut, futur: true);
            (string Code, string Phrase) acte = default;
            if (Requis(EtapeVente, ChampNatureActe) is { Length: > 0 } n && !Actes.TryGetValue(n, out acte)) Rouge(EtapeVente, ChampNatureActe, $"« {n} » : choisissez {string.Join(", ", Actes.Keys)}.");
            var (dateActe, jouissance) = (Jour(EtapeVente, ChampDateActe, requis: true), Jour(EtapeVente, ChampJouissance, futur: true));
            decimal? prix = null;
            if (Requis(EtapeVente, ChampPrix) is { Length: > 0 } texteMontant)
            {
                if (decimal.TryParse(texteMontant.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var m)) prix = m;
                else Rouge(EtapeVente, ChampPrix, $"« {texteMontant} » n'est pas un montant.");
            }
            var (bureau, enregistreLe, reference) = (S(EtapeVente, ChampBureau), Jour(EtapeVente, ChampEnregistreLe), S(EtapeVente, ChampReference));
            if ((bureau.Length > 0) != (enregistreLe is not null)) Rouge(EtapeVente, bureau.Length > 0 ? ChampEnregistreLe : ChampBureau, "Le bureau d'enregistrement et la date vont ensemble.");
            var oppositions = Requis(EtapeVente, ChampOppositions);
            var (journal, parution, parution2) = (Requis(EtapeVente, ChampJal), Jour(EtapeVente, ChampParution, requis: true, futur: true), Jour(EtapeVente, ChampParution2, futur: true));
            var entree = jouissance ?? debut ?? dateActe;
            string? lien = null;
            if (S(EtapeVente, ChampLien) is { Length: > 0 } l && !Liens.TryGetValue(l, out lien)) Rouge(EtapeVente, ChampLien, $"« {l} » : choisissez {string.Join(", ", Liens.Keys)}.");
            if ((lien is not null) != (parution2 is not null)) Rouge(EtapeVente, lien is null ? ChampLien : ChampParution2, "La seconde parution demande son type et sa date.");
            var titreJournal = journal.Length == 0 ? null : await JournalLuAsync(geste, journal, ct);
            if (journal.Length > 0 && titreJournal is null) Rouge(EtapeVente, ChampJal, $"« {journal} » n'est pas un journal du greffe (JOURNAL_ANNONCES) : son code (AG) ou son nom.");

            var civilite = Requis(EtapeAncien, ChampCiviliteAncien).ToUpperInvariant() switch { "MONSIEUR" or "MR" => "MR", "MADAME" or "MME" => "MME", "SOCIÉTÉ" or "PM" => "PM", "" => "", _ => "?" };
            if (civilite == "?") Rouge(EtapeAncien, ChampCiviliteAncien, "Choisissez Société, Monsieur ou Madame.");
            // Sans civilite choisie, on ne sait pas encore quel nom demander.
            var (denomination, patronyme, prenoms) = civilite is "" or "?" ? ("", "", "") : civilite == "PM" ? (Requis(EtapeAncien, ChampDenominationAncien), "", "") : (S(EtapeAncien, ChampDenominationAncien), Requis(EtapeAncien, ChampPatronymeAncien), Requis(EtapeAncien, ChampPrenomsAncien));
            var siren = S(EtapeAncien, ChampSirenAncien).Replace(" ", "", StringComparison.Ordinal);
            if (siren.Length > 0 && !PersonnesRcs.SirenValide(siren)) Rouge(EtapeAncien, ChampSirenAncien, $"« {siren} » n'est pas un numéro SIREN.");
            var (greffeAncien, gestionAncien) = (S(EtapeAncien, ChampGreffeAncien), S(EtapeAncien, ChampGestionAncien).Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant());
            if (greffeAncien.Length > 0)
                await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM ref.Greffe WHERE Code = @c", ct, new SqlParameter("@c", greffeAncien)))
                    if (!await r.ReadAsync(ct) || r.GetInt32(0) == 0) Rouge(EtapeAncien, ChampGreffeAncien, $"« {greffeAncien} » n'est pas le code d'un greffe (3801 : Grenoble).");
            var adresseAncien = Adresse(EtapeAncien);
            if (S(FacturationV2.Etape, FacturationV2.ChampClient).Length == 0) Rouge(FacturationV2.Etape, FacturationV2.ChampClient, "Le client à facturer est obligatoire (son abrégé, l'étape « Sélection du client » de RIG v2).");
            if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

            // L'annonce : son type, son tarif et sa categorie de la personne qui achete.
            var physique = acheteur.Physique;
            var (annonce, refusBodacc) = await BodaccV2.AvisPrealableAsync(geste, dossier.Entite, physique, qualite.Principal, ct);
            if (annonce is null) return IssueGeste.Refuser(refusBodacc!);
            var idAdresseFonds = await AdresseLigneAsync(geste, adresseFonds, ct);
            var idAdresseAncien = await AdresseLigneAsync(geste, adresseAncien, ct);
            var descriptif = S(EtapeAnnonce, ChampDescriptif);
            if (descriptif.Length == 0)
            {
                var enregistrement = enregistreLe is { } e ? $" enregistré au Service de l'Enregistrement de {bureau} le {e:dd/MM/yyyy}, Dossier {reference}" : ".";
                // L'adresse du nouveau proprietaire : son siege, ou le domicile d'un commercant (8 des 10 derniers) ; a defaut, le fonds.
                var nouveau = (physique ? acheteur.Domicile : annonce.AdresseSiege) ?? idAdresseFonds;
                descriptif = $"{acte.Phrase} en date du {dateActe:dd/MM/yyyy}{enregistrement} Adresse de l'ancien propriétaire : {await EcrivainImmatriculation.AdresseSurUneLigneAsync(geste, idAdresseAncien, ct)}. "
                             + $"Adresse du nouveau propriétaire : {await EcrivainImmatriculation.AdresseSurUneLigneAsync(geste, nouveau, ct)}. "
                             + "Les oppositions seront reçues dans les dix jours suivant la publication prévue à l’article L.141-12 du code de commerce.";
                geste.Proposer(EtapeAnnonce, ChampDescriptif, descriptif);
            }

            var reclamee = demande?.Etat == "N" && enAttente is not null;
            var arrivee = arriveeSaisie ?? demande?.Creation?.Date ?? jour;
            // Le commentaire de la facture : le nom de la demande, sans la civilite d'une societe.
            var nomFacture = (demande?.Nom ?? S(EtapeDemande, ChampNom)) is { Length: > 0 } nomme ? nomme.StartsWith("PM ", StringComparison.Ordinal) ? nomme[3..] : nomme : acheteur.Commentaire;
            // Le titre 21-BOAP n'a pas de composition en base : l'avis, la remise et la lettre le suivent (249, 249 et 237 des 249 avis factures depuis 2025).
            List<FacturationV2.ArticleDemande> articles = [new("21-BOAP", 1, nomFacture), new("21-140", 1), new("21-902", 1), new("801", 1)];
            if (reclamee)
            {
                // La lettre de la reclamation s'affranchit aussi (59 des 75 avis reclames).
                var reclamations = await EcrivainImmatriculation.NombreReclamationsAsync(geste, enAttente!.Value, ct);
                articles.AddRange([.. EcrivainImmatriculation.FraisReclamations(reclamations), new("801", reclamations)]);
            }
            var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, dossier.Entite, Code, articles, arrivee, false, ct);
            if (facturation is null) return refusFacturation!;

            // ------------------------------------------------ LES ÉCRITURES (1RENQI, 4RBOAP, 9INF_AP)
            var ouverte = demande is null;
            (demande, var refusOuverte) = demande is null ? await OuvrirAsync(geste, dossier, acheteur, ct) : (demande, null);
            if (demande is null) return IssueGeste.Refuser(refusOuverte!);
            var (numeroAvis, refusNumero) = await NumeroAsync(geste, "RAP", jour.Year, ct);
            if (numeroAvis is null) return IssueGeste.Refuser(refusNumero!);
            var idAction = demande.IdAction ?? await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["DateArrivee"] = arrivee, ["CodeProcessus"] = Code, ["EtatAction"] = "1",
            }, ct);
            await geste.EcrireAsync("UPDATE rcs.Action SET IdDossier = @d, EtatAction = @e WHERE Id = @a", ct, new SqlParameter("@d", dossier.Id), new SqlParameter("@e", reclamee ? "1" : "2"), new SqlParameter("@a", idAction));

            // Il nait au rang 1, quels que soient les autres etablissements (les 7 fonds que rien n'a touche depuis) : la formalite de l'acheteur le classera.
            var idFonds = await geste.InsererAsync("rcs.Etablissement", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct), new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["Ordre"] = 1, ["TypeAdresse"] = "NQ", ["IdAdresse"] = idAdresseFonds, ["DateDebut"] = debut, ["EstSupprime"] = false, ["OrigineFonds"] = "A", ["ModeExploitation"] = "D",
                ["CodeAdresseBodacc"] = qualite.Bodacc, ["EstActiviteIdentique"] = false, ["EstAdresseIdentique"] = false, ["EstCommercial"] = true, ["EstPremierEnFrance"] = false,
                ["EstAmbulant"] = false, ["EstDejaConnu"] = false, ["ResteEnActivite"] = false, ["CesseActivite"] = false, ["AvecPea"] = false, ["SansPea"] = false, ["AvecSalarie"] = Coche(S(EtapeFonds, ChampAvecSalarie)),
                ["SansSalarie"] = false, ["EstEnAttentePiece"] = false,
            }), ct);
            await geste.InsererAsync("rcs.Activite", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.Activite", ct), new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["IdEtablissement"] = idFonds, ["Niveau"] = EtablissementsRcs.Etablissement, ["ActiviteDeclaree"] = activite, ["DateDebut"] = debut, ["EstAmbulante"] = false, ["EstForaine"] = false,
                ["EstReglementee"] = false, ["EstPermanente"] = false, ["EstSaisonniere"] = false,
            }), ct);
            var personne = civilite == "PM"
                ? await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Morale, new Dictionary<string, object?> { ["Civilite"] = "PM", ["Denomination"] = denomination, ["SirenDeclare"] = NulSiVide(siren) }, ct, entreprise: false)
                : await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Physique, new Dictionary<string, object?>
                {
                    ["Civilite"] = civilite, ["Patronyme"] = patronyme, ["Prenoms"] = prenoms, ["NomUsage"] = S(EtapeAncien, ChampUsageAncien) is { Length: > 0 } usage ? usage : patronyme, ["Denomination"] = NulSiVide(denomination), ["SirenDeclare"] = NulSiVide(siren),
                }, ct, entreprise: false);
            var idAncien = await geste.InsererAsync("rcs.Entourage", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["IdEtablissement"] = idFonds, ["IdIdentite"] = personne, ["IdAdresse"] = idAdresseAncien, ["Role"] = "PPRO", ["Ordre"] = 1, ["CodeGreffe"] = NulSiVide(greffeAncien),
                ["NumeroGestion"] = NulSiVide(gestionAncien), ["EstNonInscrit"] = false, ["EstSupprime"] = false,
            }, ct);
            await geste.InsererAsync("rcs.OrigineFonds", "Id", Present(await EditionsV2.ColonnesAsync(geste, "rcs.OrigineFonds", ct), new Dictionary<string, object?>
            {
                ["IdEtablissement"] = idFonds, ["Nature"] = "Mutation", ["IdEntourage"] = idAncien, ["DateActe"] = dateActe, ["NatureActe"] = acte.Code, ["DateJouissance"] = entree, ["Montant"] = prix, ["EstPrixEvalue"] = false,
                ["Monnaie"] = "EUR", ["ElectionDomicile"] = oppositions, ["JournalAnnonces"] = titreJournal!.Value.Code, ["DateAnnonce"] = parution, ["LienAnnonces"] = lien, ["DateSecondeAnnonce"] = parution2,
                ["DateEnregistrement"] = enregistreLe, ["Perception"] = NulSiVide(bureau), ["Volume"] = enregistreLe is null ? null : NulSiVide(reference), ["ABodaccPrealable"] = true,
            }), ct);

            var idAnnonce = await BodaccV2.EcrireAvisPrealableAsync(geste, annonce, idAction, numeroAvis, new BodaccV2.FondsAchete(activite, entree, idAdresseFonds, qualite.Phrase, titreJournal.Value.Nom, parution!.Value,
                $"{(dossier.TypeRcs.EndsWith('2') ? "Etablissement secondaire" : qualite.Phrase)} acquis par achat au prix stipulé de {prix!.Value.ToString("0.##", CultureInfo.InvariantCulture)} EUR", oppositions, descriptif, acheteur.Patronyme, acheteur.Prenoms, acheteur.Usage,
                new BodaccV2.PrecedentProprietaire(civilite == "PM", NulSiVide(denomination), NulSiVide(patronyme), NulSiVide(prenoms), civilite == "PM" ? null : S(EtapeAncien, ChampUsageAncien) is { Length: > 0 } u2 ? u2 : patronyme,
                    NulSiVide(siren), NulSiVide(greffeAncien), NulSiVide(gestionAncien))), ct);

            await geste.EcrireAsync($"""
                UPDATE rcs.Demande SET Etat = 'V', EstEnCours = 0, NumeroIndicatif = @gestion, ValideeLe = @maintenant, ModifieeLe = @maintenant WHERE Id = @id;
                {DemandesRcs.Lier("IdDossier", "@dossier")}{DemandesRcs.Lier("IdAction", "@action")}
                """, ct, new SqlParameter("@dossier", dossier.Id), new SqlParameter("@action", idAction), new SqlParameter("@gestion", dossier.Gestion), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", demande.Id));
            if (ouverte) await CloreSessionAsync(geste, demande.Id, "V", ct);
            else await LigneRapportAsync(geste, demande.Id, "V", ct);
            if (enAttente is { } repondu) await ReclamationRefusV2.ReceptionAsync(geste, repondu, reception!.Value, survenus: true, ct);
            var (facture, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, await AffaireAsync(geste, demande, ct)), ct);
            if (facture is null) return IssueGeste.Refuser(refusFacture!);
            if (reclamee) await FraisReclamationAsync(geste, enAttente!.Value, facture.Articles, ct);
            var sansFacture = Coche(S(EditionsRcsV2.Etape, SansFacture));
            if (!sansFacture) await LignesEditionV2.AjouterAsync(geste, demande.Id, "FACT_3_IMP", 1, null, "sceau-et-signature", ct, rectoVerso: true);

            var message = $"Avis préalable enregistré dans la base du greffe : achat d'un fonds par {acheteur.Commentaire}, dossier {gestion}, demande {demande.Numero} validée, avis {numeroAvis} ; {facture.Message()} ; "
                          + $"éditions mises dans la file : {(sansFacture ? "aucune" : "facture")} ; {BodaccV2.Message(annonce)}.";
            return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
            [
                new TraceGeste("dossier", $"l'avis préalable du dossier {gestion}", dossier.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Demande = demande.Numero, Avis = numeroAvis, Fonds = idFonds, Prix = prix, Acte = FormeLigne.Date(dateActe), Annonce = idAnnonce, Texte = descriptif }),
                .. facture.Traces(idClientCree),
            ]);
        }

        /// <summary>L'acheteur : son nom au commentaire de la facture et dans l'annonce.</summary>
        private sealed record Acheteur(bool Physique, string Commentaire, string? Denomination, string? Patronyme, string? Prenoms, string? Usage, int? Domicile);

        private static async Task<Acheteur?> NommeAsync(GesteEnCours geste, DossierModifie dossier, CancellationToken ct)
        {
            await using (var r = await geste.LireAsync("SELECT TOP (1) RTRIM(Civilite) AS Civilite, RTRIM(Patronyme) AS Patronyme, RTRIM(NomUsage) AS NomUsage, RTRIM(Prenoms) AS Prenoms, IdAdresseDomicile FROM rcs.InscritPhysique WHERE IdDossier = @d ORDER BY IdInscrit", ct,
                             new SqlParameter("@d", dossier.Id)))
                if (await r.ReadAsync(ct) && FormeLigne.Texte(r, "Patronyme") is { Length: > 0 } patronyme)
                {
                    var (civilite, usage, prenoms) = (FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "NomUsage"), FormeLigne.Texte(r, "Prenoms"));
                    if (usage.Length == 0) usage = patronyme;
                    return new Acheteur(true, $"{civilite} {usage} {prenoms}{(string.Equals(usage, patronyme, StringComparison.OrdinalIgnoreCase) ? "" : $" {(civilite == "MR" ? "né" : "née")} {patronyme}")}".Trim(), null, patronyme, prenoms, usage, r["IdAdresseDomicile"] as int?);
                }
            return dossier.Denomination.Length == 0 ? null : new Acheteur(false, dossier.Denomination, dossier.Denomination, null, null, null, null);
        }

        /// <summary>La demande que RIG v2 ouvre au lancement de BOAP : nommee de l'acheteur, en cours, avec son arrivee et sa ligne du rapport.</summary>
        private static async Task<(DemandeRecue? Demande, string? Refus)> OuvrirAsync(GesteEnCours geste, DossierModifie dossier, Acheteur acheteur, CancellationToken ct)
        {
            var (creee, refus) = await CreerDemandeAsync(geste, Code, EtatQualifiee, ct);
            if (creee is null) return (null, refus);
            var (_, refusArrivee) = await EnregistrerDemandeAsync(geste, creee.Id, Code, null, ct, modeArrivee: "PTT");
            if (refusArrivee is not null) return (null, refusArrivee);
            var nom = Saisi(geste, EtapeDemande, ChampNom);
            await geste.EcrireAsync("UPDATE rcs.Demande SET Nom = LEFT(@n, 255), NumeroIndicatif = LEFT(@g, 14) WHERE Id = @i;" + DemandesRcs.Lier("IdDossier", "@d", "@i"), ct,
                new SqlParameter("@n", nom.Length > 0 ? nom : acheteur.Physique ? acheteur.Commentaire : $"PM {acheteur.Commentaire}"), new SqlParameter("@g", dossier.Gestion), new SqlParameter("@d", dossier.Id), new SqlParameter("@i", creee.Id));
            return (new DemandeRecue(creee.Id, Code, creee.Numero, acheteur.Commentaire, creee.IdAffaire, geste.Maintenant, false, EtatQualifiee, "", null, dossier.Id), null);
        }

        private static Task<int> AdresseLigneAsync(GesteEnCours geste, AdresseSaisie a, CancellationToken ct) => AdresseAsync(geste, a.Numero, a.TypeVoie, a.Voie, a.Complement, a.CodePostal, a.Commune, ct);

        /// <summary>Le journal d'annonces legales, par son code ou son nom.</summary>
        internal static async Task<(string Code, string Nom)?> JournalLuAsync(GesteEnCours geste, string saisi, CancellationToken ct)
        {
            if (!await DemandeClotureeV2.ColonneAsync(geste, "v2.JOURNAL_ANNONCES", "R_JOURNALANN_DEVELOPPE_EDIT", ct)) return (saisi, saisi);
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) RTRIM(R_JOURNALANN_VALEUR) AS Code, ISNULL(NULLIF(RTRIM(R_JOURNALANN_DEVELOPPE_EDIT), ''), RTRIM(R_JOURNALANN_VALEUR)) AS Nom FROM v2.JOURNAL_ANNONCES
                WHERE R_JOURNALANN_VALEUR = @c OR R_JOURNALANN_DEVELOPPE_EDIT = @c ORDER BY CASE WHEN R_JOURNALANN_VALEUR = @c THEN 0 ELSE 1 END, R_JOURNALANN_VALEUR
                """, ct, new SqlParameter("@c", saisi));
            return await r.ReadAsync(ct) ? (r.GetString(0), r.GetString(1)) : null;
        }
    }
}
