using System.Runtime.Serialization;
using System.Xml.Serialization;

namespace RigV3.Serveur.Socle.Echanges;

// LES OBJETS QUE REND L'API DE L'INPI (lot 15 du plan-9ec7f16d), recopies de RIG v2 : Outils\DLL\RigServiceWeb\InpiForma.Json.cs, InpiDas.Json.cs
// et InpiDca.Json.cs, les seules classes atteintes depuis une formalite, un acte, des comptes annuels et un accuse. Memes noms, meme ordre et
// memes types : le XML que la V3 en ecrit (InpiConversion) est alors celui de RIG v2, compare sur de vraies reponses (tests/EchangesCheck/Inpi*).
// Une propriete sans [DataMember] n'est pas lue du JSON ; elle est gardee telle quelle, comme dans la V2.
#pragma warning disable CS8618, IDE1006, CA1707

public static class InpiFormaModele
{
    [DataContract]
    public class Attachment
    {
        [DataMember] public int id { get; set; }
        [DataMember] public int size { get; set; }
        [DataMember] public bool? regularisable { get; set; }
        [DataMember] public string? nomDocument { get; set; }
        [DataMember] public string? typeDocument { get; set; }
        [DataMember] public string? langueDocument { get; set; }
        [DataMember] public string? numeroPiece { get; set; }
        [DataMember] public string? debutValidite { get; set; }
        [DataMember] public string? finValidite { get; set; }
        [DataMember] public string? taciteReconduction { get; set; }
        [DataMember] public string? autoriteDelivrance { get; set; }
        [DataMember] public string? paysLieuDelivrance { get; set; }
        [DataMember] public string? communeLieuDelivrance { get; set; }
        [DataMember] public string? observations { get; set; }
        [DataMember] public string? documentExtension { get; set; }
        [DataMember] public string? created { get; set; }
        [DataMember] public string? status { get; set; }
        [DataMember] public bool? hasValidSignature { get; set; }
        [DataMember] public bool? formatPdf { get; set; }
        [DataMember] public string? compliance { get; set; }
        [DataMember] public string? depositor { get; set; }
        [DataMember] public Partner? depositorPartner { get; set; }
        [DataMember] public PartnerCenter? depositorPartnerCenter { get; set; }
        [DataMember] public string? replacedBy { get; set; }
        [DataMember] public string? replacing { get; set; }
        public string? sousTypeDocument { get; set; }
    }

    [DataContract]
    public class ReponseAcquitmentError
    {
        [DataMember(Order = 1)] public int id { get; set; }
        [DataMember(Order = 2)] public string? message { get; set; }
    }

    [DataContract]
    public class ReponseAcquitment
    {
        [DataMember(Order = 1)] public List<int>? success { get; set; }
        [DataMember(Order = 2)] public List<ReponseAcquitmentError>? errors { get; set; }
    }

    [DataContract]
    public class BeneficiairesEffectifs
    {
        [DataMember] public Individu? beneficiaire { get; set; }
        [DataMember] public Modalite? modalite { get; set; }
        [DataMember] public int? statutPourLaFormalite { get; set; }
        [DataMember] public bool? is38FIdentite { get; set; }
        [DataMember] public bool? is38FAddress { get; set; }
        [DataMember] public bool? is38FModalitesControle { get; set; }
        [DataMember] public bool? isModificationNom { get; set; }
        [DataMember] public bool? isModificationPrenom { get; set; }
        [DataMember] public bool? isModificationAutre { get; set; }
    }

    [DataContract]
    public class Partner
    {
        [DataMember] public string? codifNorme { get; set; }
        [DataMember] public string? libelleCourt { get; set; }
        [DataMember] public string? denomination { get; set; }
        [DataMember] public bool? isInpi { get; set; }
        [DataMember] public string? created { get; set; }
        [DataMember] public string? updated { get; set; }
    }

    [DataContract]
    public class PartnerCenter
    {
        [DataMember] public int id { get; set; }
        [DataMember] public string? code { get; set; }
        [DataMember] public string? name { get; set; }
        [DataMember] public string? created { get; set; }
        [DataMember] public string? updated { get; set; }
    }

    [DataContract]
    public class NatureCreation
    {
        [DataMember] public bool? societeEtrangere { get; set; }
        [DataMember] public string? formeJuridique { get; set; }
        [DataMember] public string? typeExploitation { get; set; }
        [DataMember] public bool? microEntreprise { get; set; }
        [DataMember] public bool? etablieEnFrance { get; set; }
        [DataMember] public bool? salarieEnFrance { get; set; }
        [DataMember] public bool? eirl { get; set; }
    }

    [DataContract]
    public class Entreprise
    {
        [DataMember] public string? roleEntreprise { get; set; }
        [DataMember] public string? pays { get; set; }
        [DataMember] public string? registre { get; set; }
        [DataMember] public string? denomination { get; set; }
        [DataMember] public string? formeJuridique { get; set; }
        [DataMember] public string? dateEffet { get; set; }
        [DataMember] public string? numDetenteur { get; set; }
        [DataMember] public string? numExploitant { get; set; }
        [DataMember] public string? numRna { get; set; }
        [DataMember] public string? lieuRegistre { get; set; }
        [DataMember] public string? numGreffe { get; set; }
        [DataMember] public string? entreeSortieDesChampsDeRegistre { get; set; }
        [DataMember] public string? autreIdentifiantEtranger { get; set; }
        [DataMember] public string? codeApe { get; set; }
        [DataMember] public string? siren { get; set; }
        [DataMember] public string? nicSiege { get; set; }
        [DataMember] public Adresse? adresse { get; set; }
    }

    [DataContract]
    public class Description
    {
        [DataMember] public string? objet { get; set; }
        [DataMember] public string? natureDesActivite { get; set; }
        [DataMember] public string? sigle { get; set; }
        [DataMember] public string? duree { get; set; }
        [DataMember] public string? dateClotureExerciceSocial { get; set; }
        [DataMember] public string? datePremiereCloture { get; set; }
        [DataMember] public bool? ess { get; set; }
        [DataMember] public bool? societeMission { get; set; }
        [DataMember] public bool? capitalVariable { get; set; }
        [DataMember] public string? deviseCapital { get; set; }
        [DataMember] public bool? operationEntrainantUneAugmentationDeCapital { get; set; }
        [DataMember] public string? statutLegalParticulier { get; set; }
        [DataMember] public string? dateAgrementGAEC { get; set; }
        [DataMember] public string? typeDeStatuts { get; set; }
        [DataMember] public bool? indicateurOrigineFusionScission { get; set; }
        [DataMember] public string? origineFusionScission { get; set; }
        [DataMember] public bool? indicateurEtablissementsEtrangers { get; set; }
        [DataMember] public bool? indicateurAssocieUnique { get; set; }
        [DataMember] public bool? depotDemandeAccre { get; set; }
        [DataMember] public bool? indicateurAssocieUniqueDirigeant { get; set; }
        [DataMember] public string? natureGerance { get; set; }
        [DataMember] public string? dateEffet { get; set; }
        [DataMember] public bool? formeCooperative { get; set; }
        [DataMember] public string? numeroAgrementGAEC { get; set; }
        [DataMember] public string? capitalMinimum { get; set; }
        [DataMember] public string? montantCapital { get; set; }
        [DataMember] public bool? capitalDisponible { get; set; }
        [DataMember] public string? capitalMinimumCentime { get; set; }
        [DataMember] public string? montantCapitalCentime { get; set; }
    }

    [DataContract]
    public class NomsDeDomaine
    {
        [DataMember] public string? natureDomaine { get; set; }
        [DataMember] public string? statutDomaine { get; set; }
        [DataMember] public string? nomDomaine { get; set; }
        [DataMember] public string? dateEffet { get; set; }
    }

    [DataContract]
    public class PieceJointe
    {
        [DataMember] public string? nomDocument { get; set; }
        [DataMember] public string? typeDocument { get; set; }
        [DataMember] public string? langueDocument { get; set; }
        [DataMember] public string? numeroPiece { get; set; }
        [DataMember] public string? debutValidite { get; set; }
        [DataMember] public string? finValidite { get; set; }
        [DataMember] public string? taciteReconduction { get; set; }
        [DataMember] public string? autoriteDelivrance { get; set; }
        [DataMember] public string? paysLieuDelivrance { get; set; }
        [DataMember] public string? communeLieuDelivrance { get; set; }
        [DataMember] public string? observations { get; set; }
        [DataMember] public string? documentBase64 { get; set; }
        [DataMember] public string? documentExtension { get; set; }
        [DataMember] public string? path { get; set; }
    }

    [DataContract]
    public class PublicationLegale
    {
        [DataMember] public string? rolePublication { get; set; }
        [DataMember] public string? typePublication { get; set; }
        [DataMember] public string? datePublication { get; set; }
        [DataMember] public string? journalPublication { get; set; }
        [DataMember] public string? lieuPublication { get; set; }
        [DataMember] public string? dateEffetPublication { get; set; }
    }

    [DataContract]
    public class Statut
    {
        [DataMember] public string? nomDocument { get; set; }
        [DataMember] public string? typeDocument { get; set; }
        [DataMember] public string? langueDocument { get; set; }
        [DataMember] public string? numeroPiece { get; set; }
        [DataMember] public string? debutValidite { get; set; }
        [DataMember] public string? finValidite { get; set; }
        [DataMember] public string? taciteReconduction { get; set; }
        [DataMember] public string? autoriteDelivrance { get; set; }
        [DataMember] public string? paysLieuDelivrance { get; set; }
        [DataMember] public string? communeLieuDelivrance { get; set; }
        [DataMember] public string? observations { get; set; }
        [DataMember] public string? documentExtension { get; set; }
        [DataMember] public string? path { get; set; }
    }

    [DataContract]
    public class Entrepreneur
    {
        [DataMember] public Contact? contact { get; set; }
    }

    [DataContract]
    public class Identite
    {
        [DataMember] public Entreprise? entreprise { get; set; }
        [DataMember] public Description? description { get; set; }
        [DataMember] public List<NomsDeDomaine>? nomsDeDomaine { get; set; }
        [DataMember] public PublicationLegale? publicationLegale { get; set; }
        [DataMember] public List<Statut>? statuts { get; set; }
        [DataMember] public List<PieceJointe>? comptes { get; set; }
        [DataMember] public Entrepreneur? entrepreneur { get; set; }
    }

    [DataContract]
    public class Caracteristiques
    {
        [DataMember] public bool? ambulant { get; set; }
        [DataMember] public bool? domiciliataire { get; set; }
        [DataMember] public bool? indicateurDomicileEntrepreneur { get; set; }
    }

    [DataContract]
    public class Adresse
    {
        [DataMember] public string? roleAdresse { get; set; }
        [DataMember] public string? pays { get; set; }
        [DataMember] public string? codePays { get; set; }
        [DataMember] public string? codePostal { get; set; }
        [DataMember] public string? commune { get; set; }
        [DataMember] public string? codeInseeCommune { get; set; }
        [DataMember] public string? typeVoie { get; set; }
        [DataMember] public string? voie { get; set; }
        [DataMember] public string? voieCodifiee { get; set; }
        [DataMember] public string? numVoie { get; set; }
        [DataMember] public string? indiceRepetition { get; set; }
        [DataMember] public string? distributionSpeciale { get; set; }
        [DataMember] public string? communeAncienne { get; set; }
        [DataMember] public string? rgpd { get; set; }
        [DataMember] public string? datePriseEffetAdresse { get; set; }
        [DataMember] public string? complementLocalisation { get; set; }
    }

    [DataContract]
    public class AdresseEntreprise
    {
        [DataMember] public Caracteristiques? caracteristiques { get; set; }
        [DataMember] public Adresse? adresse { get; set; }
    }

    [DataContract]
    public class DescriptionPersonne
    {
        [DataMember] public string? role { get; set; }
        [DataMember] public string? dateEffetRoleDeclarant { get; set; }
        [DataMember] public string? numeroSecu { get; set; }
        [DataMember] public string? nom { get; set; }
        [DataMember] public string? ancienNom { get; set; }
        [DataMember] public List<string>? prenoms { get; set; }
        [DataMember] public List<string>? anciensPrenoms { get; set; }
        [DataMember] public string? genre { get; set; }
        [DataMember] public string? titre { get; set; }
        [DataMember] public string? nomUsage { get; set; }
        [DataMember] public string? pseudonyme { get; set; }
        [DataMember] public string? dateDeNaissance { get; set; }
        [DataMember] public string? paysNaissance { get; set; }
        [DataMember] public string? lieuDeNaissance { get; set; }
        [DataMember] public string? codeInseeGeographique { get; set; }
        [DataMember] public string? nationalite { get; set; }
        [DataMember] public string? codeNationalite { get; set; }
        [DataMember] public string? situationMatrimoniale { get; set; }
        [DataMember] public string? optionRgpd { get; set; }
        [DataMember] public string? qualiteDeNonSedentarite { get; set; }
        [DataMember] public string? statutVisAVisFormalite { get; set; }
    }

    [DataContract]
    public class AdresseDomicile
    {
        [DataMember] public string? roleAdresse { get; set; }
        [DataMember] public string? pays { get; set; }
        [DataMember] public string? codePays { get; set; }
        [DataMember] public string? codePostal { get; set; }
        [DataMember] public string? commune { get; set; }
        [DataMember] public string? codeInseeCommune { get; set; }
        [DataMember] public string? typeVoie { get; set; }
        [DataMember] public string? voie { get; set; }
        [DataMember] public string? voieCodifiee { get; set; }
        [DataMember] public string? numVoie { get; set; }
        [DataMember] public string? indiceRepetition { get; set; }
        [DataMember] public string? distributionSpeciale { get; set; }
        [DataMember] public string? communeAncienne { get; set; }
        [DataMember] public string? rgpd { get; set; }
        [DataMember] public string? datePriseEffetAdresse { get; set; }
        [DataMember] public string? complementLocalisation { get; set; }
    }

    [DataContract]
    public class Contact
    {
        [DataMember] public string? roleDonneesContact { get; set; }
        [DataMember] public string? mail { get; set; }
        [DataMember] public string? telephone { get; set; }
        [DataMember] public string? telecopie { get; set; }
        [DataMember] public string? optionRgpd { get; set; }
        [DataMember] public string? dateEffet { get; set; }
        [DataMember] public string? phoneCode { get; set; }
    }

    [DataContract]
    public class Compte
    {
        [DataMember] public string? idCompte { get; set; }
        [DataMember] public string? login { get; set; }
        [DataMember] public string? referenceCompteClient { get; set; }
        [DataMember] public string? dateCreation { get; set; }
    }

    [DataContract]
    public class Individu
    {
        [DataMember] public string? roleConjoint { get; set; }
        [DataMember] public Individu? conjoint { get; set; }
        [DataMember] public DescriptionPersonne? descriptionPersonne { get; set; }
        [DataMember] public AdresseDomicile? adresseDomicile { get; set; }
        [DataMember] public Contact? contact { get; set; }
        [DataMember] public Compte? compte { get; set; }
        [DataMember] public string? descriptionEntrepreneur { get; set; }
        [DataMember] public string? dateEffet { get; set; }
    }

    [DataContract]
    public class Representant
    {
    }

    [DataContract]
    public class Pouvoir
    {
        [DataMember] public Individu? individu { get; set; }
        [DataMember] public string? roleEntreprise { get; set; }
        [DataMember] public string? statutPourLaFormalite { get; set; }
        [DataMember] public string? dateEffet { get; set; }
        [DataMember] public string? typeDePersonne { get; set; }
        [DataMember] public string? capaciteEngagement { get; set; }
        [DataMember] public bool? exonerationDesDettesAnterieures { get; set; }
        [DataMember] public string? montantsDesParticipation { get; set; }
        [DataMember] public string? perimetre { get; set; }
        [DataMember] public bool? beneficiaireEffectif { get; set; }
        [DataMember] public Representant? representant { get; set; }
    }

    [DataContract]
    public class Composition
    {
        [DataMember] public List<Pouvoir>? pouvoirs { get; set; }
        [DataMember] public List<PieceJointe>? rbe { get; set; }
    }

    [DataContract]
    public class DescriptionEtablissement
    {
        [DataMember] public string? rolePourEntreprise { get; set; }
        [DataMember] public bool? indicateurEtranger { get; set; }
        [DataMember] public string? pays { get; set; }
        [DataMember] public string? autreIdentifiantEtranger { get; set; }
        [DataMember] public bool? indicateurDomiciliataire { get; set; }
        [DataMember] public bool? indicateurEtablissementSiegeEntreprise { get; set; }
        [DataMember] public bool? activiteNonSedentaire { get; set; }
        [DataMember] public string? enseigne { get; set; }
        [DataMember] public string? nomCommercial { get; set; }
        [DataMember] public bool? autonomieJuridique { get; set; }
        [DataMember] public string? greffeImmatriculation { get; set; }
        [DataMember] public string? lieuImmatriculation { get; set; }
        [DataMember] public string? dateFinToutEffectifSalarie { get; set; }
        [DataMember] public string? destinationEtablissement { get; set; }
        [DataMember] public string? autreDestination { get; set; }
        [DataMember] public bool? sansActiviteAutreActiviteSiege { get; set; }
        [DataMember] public string? statutPourFormalite { get; set; }
        [DataMember] public string? dateEffet { get; set; }
    }

    [DataContract]
    public class EffectifSalarie
    {
        [DataMember] public bool? presenceSalarie { get; set; }
        [DataMember] public string? nombreSalarie { get; set; }
        [DataMember] public string? nombreApprenti { get; set; }
        [DataMember] public string? nombreVrp { get; set; }
        [DataMember] public bool? emploiPremierSalarie { get; set; }
        [DataMember] public bool? finEmploiSalarie { get; set; }
        [DataMember] public string? dateEffetFinEmploiSalarie { get; set; }
        [DataMember] public string? nombreSaisonnier { get; set; }
        [DataMember] public string? nombreSalariesMarin { get; set; }
    }

    [DataContract]
    public class AncienExploitant
    {
        [DataMember] public string? nom { get; set; }
        [DataMember] public string? nomUsage { get; set; }
        [DataMember] public List<string>? prenoms { get; set; }
        [DataMember] public string? roleEntreprise { get; set; }
        [DataMember] public string? pays { get; set; }
        [DataMember] public string? registre { get; set; }
        [DataMember] public string? denomination { get; set; }
        [DataMember] public string? formeJuridique { get; set; }
        [DataMember] public string? dateEffet { get; set; }
        [DataMember] public string? numDetenteur { get; set; }
        [DataMember] public string? numExploitant { get; set; }
        [DataMember] public string? numRna { get; set; }
        [DataMember] public string? lieuRegistre { get; set; }
        [DataMember] public string? numGreffe { get; set; }
        [DataMember] public string? entreeSortieDesChampsDeRegistre { get; set; }
        [DataMember] public string? autreIdentifiantEtranger { get; set; }
        [DataMember] public string? codeApe { get; set; }
    }

    [DataContract]
    public class Publication
    {
        [DataMember] public string? rolePublication { get; set; }
        [DataMember] public string? typePublication { get; set; }
        [DataMember] public string? datePublication { get; set; }
        [DataMember] public string? journalPublication { get; set; }
        [DataMember] public string? lieuPublication { get; set; }
        [DataMember] public string? dateEffetPublication { get; set; }
        [DataMember] public List<PieceJointe>? piecesJointes { get; set; }
    }

    [DataContract]
    public class Origine
    {
        [DataMember] public string? typeOrigine { get; set; }
        [DataMember] public string? autreOrigine { get; set; }
        [DataMember] public AncienExploitant? ancienExploitant { get; set; }
        [DataMember] public Publication? publication { get; set; }
    }

    [DataContract]
    public class Activite
    {
        [DataMember] public string? rolePourEtablissement { get; set; }
        [DataMember] public bool? rolePrincipalPourEntreprise { get; set; }
        [DataMember] public string? dateEffet { get; set; }
        [DataMember] public string? statutFormalite { get; set; }
        [DataMember] public bool? indicateurPrincipal { get; set; }
        [DataMember] public bool? indicateurProlongement { get; set; }
        [DataMember] public string? dateDebut { get; set; }
        [DataMember] public string? dateFin { get; set; }
        [DataMember] public string? exerciceActivite { get; set; }
        [DataMember] public string? dateDebutPeriode { get; set; }
        [DataMember] public string? dateFinPeriode { get; set; }
        [DataMember] public bool? indicateurNonSedentaire { get; set; }
        [DataMember] public string? qualiteNonSedentaire { get; set; }
        [DataMember] public string? formeExercice { get; set; }
        [DataMember] public string? categorisationActivite1 { get; set; }
        [DataMember] public string? precisionAutreCategorie1 { get; set; }
        [DataMember] public string? categorisationActivite2 { get; set; }
        [DataMember] public string? precisionAutreCategorie2 { get; set; }
        [DataMember] public string? categorisationActivite3 { get; set; }
        [DataMember] public string? precisionAutreCategorie3 { get; set; }
        [DataMember] public string? categorisationActivite4 { get; set; }
        [DataMember] public string? precisionAutreCategorie4 { get; set; }
        [DataMember] public bool? indicateurActiviteViticole { get; set; }
        [DataMember] public bool? indicateurActiviteElevage { get; set; }
        [DataMember] public string? codeAprm { get; set; }
        [DataMember] public string? codeApe { get; set; }
        [DataMember] public string? descriptionDetaillee { get; set; }
        [DataMember] public string? precisionActivite { get; set; }
        [DataMember] public string? precisionAutre { get; set; }
        [DataMember] public int surface { get; set; }
        [DataMember] public string? autreMotifModification { get; set; }
        [DataMember] public string? totalitePartie { get; set; }
        [DataMember] public string? locationDpb { get; set; }
        [DataMember] public string? indicateurArtisteAuteur { get; set; }
        [DataMember] public string? soumissionAuPrecompte { get; set; }
        [DataMember] public string? indicateurMarinProfessionnel { get; set; }
        [DataMember] public Adresse? ancienneAdresse { get; set; }
        [DataMember] public Origine? origine { get; set; }
    }

    [DataContract]
    public class NomDomaine
    {
        [DataMember] public string? natureDomaine { get; set; }
        [DataMember] public string? statutDomaine { get; set; }
        [DataMember] public string? nomDomaine { get; set; }
        [DataMember] public string? dateEffet { get; set; }
    }

    [DataContract]
    public class EtablissementPrincipal
    {
        [DataMember] public DescriptionEtablissement? descriptionEtablissement { get; set; }
        [DataMember] public Adresse? adresseDomiciliataire { get; set; }
        [DataMember] public EffectifSalarie? effectifSalarie { get; set; }
        [DataMember] public Adresse? adresse { get; set; }
        [DataMember] public Activite? activite { get; set; }
        [DataMember] public NomDomaine? nomDomaine { get; set; }
    }

    [DataContract]
    public class OptionsFiscales
    {
        [DataMember] public string? indicateurMembreExploitation { get; set; }
        [DataMember] public string? regimeImpositionBenefices { get; set; }
        [DataMember] public string? optionParticuliereRegimeBenefice { get; set; }
        [DataMember] public string? regimeImpositionTVA { get; set; }
        [DataMember] public string? periodiciteEtOptionsParticulieresTVA { get; set; }
        [DataMember] public string? conditionVersementTVA { get; set; }
        [DataMember] public string? dateClotureExerciceComptable { get; set; }
        [DataMember] public string? optionVersementLiberatoire { get; set; }
        [DataMember] public string? lieuImposition { get; set; }
        [DataMember] public string? dateEnregistrementStatuts { get; set; }
        [DataMember] public string? dateEffetFiscalite { get; set; }
        [DataMember] public string? periodiciteVersement { get; set; }
    }

    [DataContract]
    public class Modalite
    {
        [DataMember] public string? dateEffet { get; set; }
        [DataMember] public string? detentionPartDirecte { get; set; }
        [DataMember] public string? partsDirectesPleinePropriete { get; set; }
        [DataMember] public string? partsDirectesNuePropriete { get; set; }
        [DataMember] public string? detentionPartIndirecte { get; set; }
        [DataMember] public string? partsIndirectesIndivision { get; set; }
        [DataMember] public string? partsIndirectesIndivisionPleinePropriete { get; set; }
        [DataMember] public string? partsIndirectesIndivisionNuePropriete { get; set; }
        [DataMember] public string? partsIndirectesPersonnesMorales { get; set; }
        [DataMember] public string? partsIndirectesPmoralesPleinePropriete { get; set; }
        [DataMember] public string? partsIndirectesPmoralesNuePropriete { get; set; }
        [DataMember] public string? detentionPartTotale { get; set; }
        [DataMember] public string? detentionVoteDirecte { get; set; }
        [DataMember] public string? voteDirectePleinePropriete { get; set; }
        [DataMember] public string? voteDirecteNuePropriete { get; set; }
        [DataMember] public string? voteDirecteUsufruit { get; set; }
        [DataMember] public string? detentionVoteIndirecte { get; set; }
        [DataMember] public string? voteIndirecteIndivision { get; set; }
        [DataMember] public string? voteIndirecteIndivisionPleinePropriete { get; set; }
        [DataMember] public string? voteIndirecteIndivisionNuePropriete { get; set; }
        [DataMember] public string? voteIndirecteIndivisionUsufruit { get; set; }
        [DataMember] public string? detentionVoteIndirectePersonnesMorales { get; set; }
        [DataMember] public string? voteIndirectePmoralesPleinePropriete { get; set; }
        [DataMember] public string? voteIndirectePmoralesNuePropriete { get; set; }
        [DataMember] public string? voteIndirectePmoralesUsufruit { get; set; }
        [DataMember] public string? vocationTitulaireDirectePleinePropriete { get; set; }
        [DataMember] public string? vocationTitulaireDirecteNuePropriete { get; set; }
        [DataMember] public string? vocationTitulaireIndirecteIndivision { get; set; }
        [DataMember] public string? vocationTitulaireIndirectePleinePropriete { get; set; }
        [DataMember] public string? vocationTitulaireIndirecteNuePropriete { get; set; }
        [DataMember] public string? vocationTitulaireIndirectePersonnesMorales { get; set; }
        [DataMember] public string? vocationTitulaireIndirectePmoralesPleinePropriete { get; set; }
        [DataMember] public string? vocationTitulaireIndirectePmoralesNuePropriete { get; set; }
        [DataMember] public string? detentionVoteTotal { get; set; }
        [DataMember] public string? detentionPouvoirDecisionAG { get; set; }
        [DataMember] public string? detentionPouvoirNommageMembresConseilAdmin { get; set; }
        [DataMember] public string? detentionAutresMoyensControle { get; set; }
        [DataMember] public string? beneficiaireRepresentantLegal { get; set; }
        [DataMember] public string? gestionDelegueeSocieteGestion { get; set; }
        [DataMember] public string? representantLegalPlacementSansGestionDelegue { get; set; }
        [DataMember] public Entreprise? societeGestion { get; set; }
        [DataMember] public Adresse? adresse { get; set; }
        [DataMember] public List<string>? modalitesDeControle { get; set; }
        [DataMember] public string? detention25pCapital { get; set; }
        [DataMember] public string? detention25pDroitVote { get; set; }
        [DataMember] public string? detentionCapitalIndirecteIndivision { get; set; }
        [DataMember] public string? detentionCapitalIndirectesPersonnesMorales { get; set; }
        [DataMember] public string? detentionVoteIndirecteIndivision { get; set; }
        [DataMember] public string? voteIndirectePersonnesMorales { get; set; }
        [DataMember] public string? indexPouvoir { get; set; }
    }

    [DataContract]
    public class PersonnePhysique
    {
        [DataMember] public Identite? identite { get; set; }
        [DataMember] public AdresseEntreprise? adresseEntreprise { get; set; }
        [DataMember] public EtablissementPrincipal? etablissementPrincipal { get; set; }
        [DataMember] public List<object>? autresEtablissements { get; set; }
        [DataMember] public OptionsFiscales? optionsFiscales { get; set; }
        [DataMember] public object? detailCessationEntreprise { get; set; }
    }

    [DataContract]
    public class PersonneMorale
    {
        [DataMember] public Identite? identite { get; set; }
        [DataMember] public AdresseEntreprise? adresseEntreprise { get; set; }
        [DataMember] public Composition? composition { get; set; }
        [DataMember] public EtablissementPrincipal? etablissementPrincipal { get; set; }
        [DataMember] public OptionsFiscales? optionsFiscales { get; set; }
        [DataMember] public List<BeneficiairesEffectifs>? beneficiairesEffectifs { get; set; }
        [DataMember] public int? mode38F { get; set; }
        [DataMember] public int? modeSaisieBeneficiairesEffectifs { get; set; }
        [DataMember] public string? dateEffet38F { get; set; }
    }

    [DataContract]
    public class LienEntreprise
    {
        [DataMember] public string? roleEntreprise { get; set; }
        [DataMember] public string? statutPourLaFormalite { get; set; }
        [DataMember] public string? dateEffet { get; set; }
        [DataMember] public string? etablissementConcerne { get; set; }
        [DataMember] public string? typeDePersonne { get; set; }
        [DataMember] public string? capaciteEngagement { get; set; }
        [DataMember] public string? exonerationDesDettesAnterieures { get; set; }
        [DataMember] public string? montantsDesParticipation { get; set; }
        [DataMember] public string? perimetre { get; set; }
        [DataMember] public string? beneficiaireEffectif { get; set; }
        [DataMember] public string? indicateurSecondRoleEntreprise { get; set; }
        [DataMember] public string? secondRoleEntreprise { get; set; }
        [DataMember] public string? autreRoleEntreprise { get; set; }
    }

    [DataContract]
    public class EntrepriseMandataire
    {
        [DataMember] public string? roleEntreprise { get; set; }
        [DataMember] public string? pays { get; set; }
        [DataMember] public string? registre { get; set; }
        [DataMember] public string? denomination { get; set; }
        [DataMember] public string? objet { get; set; }
        [DataMember] public string? formeJuridique { get; set; }
        [DataMember] public string? formeJuridiqueEtrangere { get; set; }
        [DataMember] public string? dateEffet { get; set; }
        [DataMember] public string? numDetenteur { get; set; }
        [DataMember] public string? numExploitant { get; set; }
        [DataMember] public string? numRna { get; set; }
        [DataMember] public string? lieuRegistre { get; set; }
        [DataMember] public string? numGreffe { get; set; }
        [DataMember] public string? entreeSortieDesChampsDeRegistre { get; set; }
        [DataMember] public string? autreIdentifiantEtranger { get; set; }
        [DataMember] public string? nomCommercial { get; set; }
        [DataMember] public string? typeRepresentant { get; set; }
        [DataMember] public string? entrepriseRepresentant { get; set; }
        [DataMember] public string? adresseEntrepriseRepresentant { get; set; }
        [DataMember] public string? role { get; set; }
        [DataMember] public string? statutPourLaFormalite { get; set; }
        [DataMember] public string? codeApe { get; set; }
        [DataMember] public string? indicateurAssocieUnique { get; set; }
        [DataMember] public string? nomExploitation { get; set; }
    }

    [DataContract]
    public class Declarant
    {
        [DataMember] public Individu? individu { get; set; }
        [DataMember] public Entreprise? entreprise { get; set; }
        [DataMember] public EntrepriseMandataire? entrepriseMandataire { get; set; }
        [DataMember] public LienEntreprise? lienEntreprise { get; set; }
    }

    [DataContract]
    public class Content
    {
        [DataMember] public string? evenementCessation { get; set; }
        [DataMember] public string? natureCessation { get; set; }
        [DataMember] public string? formeExerciceActivitePrincipale { get; set; }
        [DataMember] public string? succursaleOuFiliale { get; set; }
        [DataMember] public NatureCreation? natureCreation { get; set; }
        [DataMember] public PersonnePhysique? personnePhysique { get; set; }
        [DataMember] public PersonneMorale? personneMorale { get; set; }
        [DataMember] public string? tvaIntraCommunautaire { get; set; }
        [DataMember] public Declarant? declarant { get; set; }
    }

    [DataContract]
    public class UserModified
    {
        [DataMember] public UserModified? partner { get; set; }
        [DataMember] public string? created { get; set; }
        [DataMember] public string? updated { get; set; }
    }

    [DataContract]
    public class FormalityStatusHistory
    {
        [DataMember] public int id { get; set; }
        [DataMember] public UserModified? userModified { get; set; }
        [DataMember] public List<string>? reason { get; set; }
        [DataMember] public string? status { get; set; }
        [DataMember] public string? created { get; set; }
        [DataMember] public string? updated { get; set; }
    }

    [DataContract]
    public class Rate
    {
        [DataMember] public int id { get; set; }
        [DataMember] public int? amount { get; set; }
        [DataMember] public string? code { get; set; }
        [DataMember] public string? label { get; set; }
    }

    [DataContract]
    public class CartRate
    {
        [DataMember] public int id { get; set; }
        [DataMember] public Rate? rate { get; set; }
        [DataMember] public int quantity { get; set; }
        [DataMember] public int? amount { get; set; }
        [DataMember] public int? subTotal { get; set; }
        [DataMember] public int? htAmount { get; set; }
        [DataMember] public bool? isForcedManually { get; set; }
    }

    [DataContract]
    public class Cart
    {
        [DataMember] public int id { get; set; }
        [DataMember] public List<CartRate>? cartRates { get; set; }
        [DataMember] public double total { get; set; }
        [DataMember] public string? mipOrderNum { get; set; }
        [DataMember] public string? paymentDate { get; set; }
        [DataMember] public string? paymentType { get; set; }
        [DataMember] public string? status { get; set; }
        [DataMember] public string? created { get; set; }
        [DataMember] public string? updated { get; set; }
    }

    [DataContract]
    public class DatasInsee
    {
        [DataMember] public string? dateReception { get; set; }
        [DataMember] public string? dateTraitement { get; set; }
    }

    [DataContract]
    public class References
    {
        [DataMember] public string? siren { get; set; }
        [DataMember] public string? nicSiege { get; set; }
        [DataMember] public string? nafSiege { get; set; }
        [DataMember] public string? nicEtablissementPrincipal { get; set; }
        [DataMember] public string? nafEtablissementPrincipal { get; set; }
        [DataMember] public string? dateDebutActivite { get; set; }
    }

    [DataContract]
    public class GreffesCarts
    {
        [DataMember] public string? numNat { get; set; }
        [DataMember] public int total { get; set; }
        [DataMember] public List<Cart>? carts { get; set; }
    }

    [DataContract]
    public class Formality
    {
        [DataMember] public int id { get; set; }
        [DataMember] public string? liasseNumber { get; set; }
        [DataMember] public string? companyName { get; set; }
        [DataMember] public string? status { get; set; }
        [DataMember] public Content? content { get; set; }
        [DataMember] public List<DatasInsee>? datasInsee { get; set; }
        [DataMember] public List<Attachment>? attachments { get; set; }
        [DataMember] public string? referenceMandataire { get; set; }
        [DataMember] public string? nomDossier { get; set; }
        [DataMember] public string? signedDate { get; set; }
        [DataMember] public string? signedPlace { get; set; }
        [DataMember] public string? statusDate { get; set; }
        [DataMember] public string? typeFormalite { get; set; }
        [DataMember] public string? typeLiasse { get; set; }
        [DataMember] public string? observationSignature { get; set; }
        [DataMember] public string? diffusionINSEE { get; set; }
        [DataMember] public bool? indicateurEntreeSortieRegistre { get; set; }
        [DataMember] public string? typePersonne { get; set; }
        [DataMember] public string? numeroLiasseFormaliteAnterieur { get; set; }
        [DataMember] public List<FormalityStatusHistory>? formalityStatusHistories { get; set; }
        [DataMember] public string? numNat { get; set; }
        [DataMember] public List<Cart>? carts { get; set; }
        [DataMember] public string? created { get; set; }
        [DataMember] public string? updated { get; set; }
        [DataMember] public List<string>? events { get; set; }
        [DataMember] public string? declarationNf { get; set; }
        [DataMember] public string? declarationNf_erreur { get; set; }
        [DataMember] public int mandataireId { get; set; }
        [DataMember] public string? premierNumeroLiasseFormalite { get; set; }
        [DataMember] public string? codeApe { get; set; }
        [DataMember] public References? references { get; set; }
        [DataMember] public GreffesCarts? greffesCarts { get; set; }
    }

    [DataContract]
    public class FormaliteInpi
    {
        [DataMember] public string? Context { get; set; }
        [DataMember] public string? Type { get; set; }
        [DataMember] public int id { get; set; }
        [DataMember] public int validationNumber { get; set; }
        [DataMember] public string? status { get; set; }
        [DataMember] public string? validationObservation { get; set; }
        [DataMember] public List<string>? rejectionReasons { get; set; }
        [DataMember] public string? validationDate { get; set; }
        [DataMember] public Formality? formality { get; set; }
        [DataMember] public Partner? partner { get; set; }
        [DataMember] public Supervisor? supervisor { get; set; }
        [DataMember] public bool? ongoingCheck { get; set; }
        [DataMember] public PartnerCenter? partnerCenter { get; set; }
        [DataMember] public string? created { get; set; }
        [DataMember] public string? updated { get; set; }
        [DataMember] public string? closestRegularizationRequestExpirationDate { get; set; }
    }

    [DataContract]
    public class Supervisor
    {
        [DataMember] public int id { get; set; }
        [DataMember] public List<PartnerCenter>? partnerCenters { get; set; }
        [DataMember] public Partner? partner { get; set; }
        [DataMember] public string? name { get; set; }
        [DataMember] public string? firstname { get; set; }
        [DataMember] public string? created { get; set; }
        [DataMember] public string? updated { get; set; }
    }

    [DataContract]
    public class FormaliteInpiNF
    {
        public string? JsonComplet { get; set; }
        [DataMember] public string? Context { get; set; }
        [DataMember] public string? Id { get; set; }
        [DataMember] public string? Type { get; set; }
        [DataMember] public int id { get; set; }
        [DataMember] public int validationNumber { get; set; }
        [DataMember] public string? status { get; set; }
        [DataMember] public string? validationObservation { get; set; }
        [DataMember] public List<string>? rejectionReasons { get; set; }
        [DataMember] public string? validationDate { get; set; }
        [DataMember] public Formality? formality { get; set; }
        [DataMember] public Partner? partner { get; set; }
        [DataMember] public string? userBo { get; set; }
        [DataMember] public Supervisor? supervisor { get; set; }
        [DataMember] public bool? ongoingCheck { get; set; }
        [DataMember] public string? msaSpecificFields { get; set; }
        [DataMember] public string? cmaSpecificFields { get; set; }
        [DataMember] public PartnerCenter? partnerCenter { get; set; }
        [DataMember] public List<string>? attachments { get; set; }
        [DataMember] public string? lastAcknowledgeDate { get; set; }
        [DataMember] public string? created { get; set; }
        [DataMember] public string? updated { get; set; }
        [DataMember] public string? declarationNf { get; set; }
        [DataMember] public string? declarationNf_erreur { get; set; }
    }

    [DataContract]
    public class User
    {
        [DataMember] public int id { get; set; }
        [DataMember] public string? name { get; set; }
        [DataMember] public string? firstname { get; set; }
        [DataMember] public string? created { get; set; }
    }

    [DataContract]
    public class RegularizationObject
    {
        [DataMember] public int id { get; set; }
        [DataMember] public string? type { get; set; }
        [DataMember] public string? observation { get; set; }
        [DataMember] public string? fieldName { get; set; }
        [DataMember] public string? fileName { get; set; }
        [DataMember] public string? created { get; set; }
    }

    [DataContract]
    public class RegularizationRequest
    {
        [DataMember] public int id { get; set; }
        [DataMember] public string? status { get; set; }
        [DataMember] public User? user { get; set; }
        [DataMember] public List<RegularizationObject>? regularizationObjects { get; set; }
        [DataMember] public string? deadline { get; set; }
        [DataMember] public List<Attachment>? attachments { get; set; }
        [DataMember] public string? created { get; set; }
    }
}

public static class InpiDasModele
{
    [DataContract]
    public class ActeDeposit
    {
        [DataMember(Order = 1)] public int id { get; set; }
        [DataMember(Order = 2)] public string? acteNumber { get; set; }
        [DataMember(Order = 3)] public string? companyName { get; set; }
        [DataMember(Order = 4)] public string? referenceMandataire { get; set; }
        [DataMember(Order = 5)] public string? nomDossier { get; set; }
        [DataMember(Order = 6)] public string? siren { get; set; }
        [DataMember(Order = 7)] public string? status { get; set; }
        [DataMember(Order = 8)] public string? numNat { get; set; }
        [DataMember(Order = 9)] public Content? content { get; set; }
        [DataMember(Order = 10)] public List<InpiFormaModele.Cart>? carts { get; set; }
        [DataMember(Order = 11)] public string? typePersonne { get; set; }
        [DataMember(Order = 12)] public string? typeFormalite { get; set; }
        [DataMember(Order = 13)] public bool? isFromIhm { get; set; }
        [DataMember(Order = 14)] public string? created { get; set; }
        [DataMember(Order = 15)] public string? updated { get; set; }
        [DataMember(Order = 16)] public string? liasseNumber { get; set; }
        [DataMember(Order = 17)] public InpiFormaModele.GreffesCarts? greffesCarts { get; set; }
    }

    [DataContract]
    public class Content
    {
        [DataMember(Order = 1)] public InpiFormaModele.Declarant? declarant { get; set; }
        [DataMember(Order = 2)] public DepotActes? depotActes { get; set; }
        [DataMember(Order = 3)] public InpiFormaModele.NatureCreation? natureCreation { get; set; }
        [DataMember(Order = 4)] public InpiFormaModele.PersonnePhysique? personnePhysique { get; set; }
        [DataMember(Order = 5)] public InpiFormaModele.PersonneMorale? personneMorale { get; set; }
    }

    [DataContract]
    public class DepotActes
    {
        [DataMember(Order = 1)] public List<string>? codesDepotActes { get; set; }
        [DataMember(Order = 2)] public bool? isAugmentationCapitalSocial { get; set; }
        [DataMember(Order = 3)] public bool? isReductionCapitalSocial { get; set; }
        [DataMember(Order = 4)] public bool? isCessionParts { get; set; }
        [DataMember(Order = 5)] public bool? isTransformation { get; set; }
        [DataMember(Order = 6)] public bool? isFusionScission { get; set; }
        [DataMember(Order = 7)] public bool? isFusionTransfrontaliere { get; set; }
        [DataMember(Order = 8)] public bool? isApportPartiel { get; set; }
        [DataMember(Order = 9)] public bool? isCessation { get; set; }
        [DataMember(Order = 10)] public bool? isContratAppui { get; set; }
        [DataMember(Order = 11)] public bool? isInformationConjoint { get; set; }
        [DataMember(Order = 12)] public bool? isAffectationPatrimoine { get; set; }
    }

    [DataContract]
    public class DasInpi
    {
        public string? JsonComplet { get; set; }
        [DataMember(Order = 1)] public int id { get; set; }
        [DataMember(Order = 2)] public ActeDeposit? acteDeposit { get; set; }
        [DataMember(Order = 3)] public InpiFormaModele.Partner? partner { get; set; }
        [DataMember(Order = 4)] public InpiFormaModele.PartnerCenter? partnerCenter { get; set; }
        [DataMember(Order = 5)] public string? status { get; set; }
        [DataMember(Order = 6)] public string? validationObservation { get; set; }
        [DataMember(Order = 7)] public string? validationDate { get; set; }
        [DataMember(Order = 8)] public List<string>? rejectionReasons { get; set; }
        [DataMember(Order = 9)] public string? lastAcknowledgeDate { get; set; }
        [DataMember(Order = 10)] public string? statusDate { get; set; }
        [DataMember(Order = 11)] public string? closestRegularizationRequestExpirationDate { get; set; }
        [DataMember(Order = 12)] public string? lastInternalObservation { get; set; }
        [DataMember(Order = 13)] public string? created { get; set; }
        [DataMember(Order = 14)] public string? updated { get; set; }
    }
}

public static class InpiDcaModele
{
    [DataContract]
    public class CompteBilan
    {
        [DataMember(Order = 1)] public bool confidentiel { get; set; }
    }

    [DataContract]
    public class CompteResultat
    {
        [DataMember(Order = 1)] public bool confidentiel { get; set; }
    }

    [DataContract]
    public class ModeExpert
    {
        [DataMember(Order = 1)] public string? compteType { get; set; }
        [DataMember(Order = 2)] public bool? depotRectificatif { get; set; }
        [DataMember(Order = 3)] public bool? confidentialityStatement { get; set; }
        [DataMember(Order = 4)] public bool? confidentialityIncomeStatement { get; set; }
        [DataMember(Order = 5)] public bool? depotSimplifie { get; set; }
    }

    [DataContract]
    public class ComptesAnnuels
    {
        [DataMember(Order = 1)] public bool? interventionCAC { get; set; }
        [DataMember(Order = 2)] public bool? comptesConsolides { get; set; }
        [DataMember(Order = 3)] public int? nbSalarie { get; set; }
        [DataMember(Order = 4)] public string? dateCloture { get; set; }
        [DataMember(Order = 5)] public string? dateDebutExerciceComptable { get; set; }
        [DataMember(Order = 6)] public string? dateFinExerciceComptable { get; set; }
        [DataMember(Order = 7)] public bool? dispenseDepotAnnexes { get; set; }
        [DataMember(Order = 8)] public bool? declarationAffectationPatrimoine { get; set; }
        [DataMember(Order = 9)] public bool? depotSimplifie { get; set; }
        [DataMember(Order = 10)] public bool? nouveauDepot { get; set; }
        [DataMember(Order = 11)] public string? niveauConfidentialite { get; set; }
        [DataMember(Order = 12)] public bool? depotModeExpert { get; set; }
        [DataMember(Order = 13)] public ModeExpert? modeExpert { get; set; }
        [DataMember(Order = 14)] public CompteBilan? compteBilan { get; set; }
        [DataMember(Order = 15)] public CompteResultat? compteResultat { get; set; }
    }

    [DataContract]
    public class Content
    {
        [DataMember(Order = 1)] public InpiFormaModele.Declarant? declarant { get; set; }
        [DataMember(Order = 2)] public ComptesAnnuels? comptesAnnuels { get; set; }
    }

    [DataContract]
    public class AccountValidationRequestStatusHistory
    {
        [DataMember(Order = 1)] public int id { get; set; }
        [DataMember(Order = 2)] public string? status { get; set; }
        [DataMember(Order = 3)] public string? comment { get; set; }
        [DataMember(Order = 4)] public string? created { get; set; }
        [DataMember(Order = 5)] public string? updated { get; set; }
    }

    [DataContract]
    public class AnnualAccount
    {
        [DataMember(Order = 1)] public int id { get; set; }
        [DataMember(Order = 2)] public string? liasseNumber { get; set; }
        [DataMember(Order = 3)] public string? companyName { get; set; }
        [DataMember(Order = 4)] public string? referenceMandataire { get; set; }
        [DataMember(Order = 5)] public string? siren { get; set; }
        [DataMember(Order = 6)] public string? status { get; set; }
        [DataMember(Order = 7)] public string? numNat { get; set; }
        [DataMember(Order = 8)] public string? statusDate { get; set; }
        [DataMember(Order = 9)] public string? signedDate { get; set; }
        [DataMember(Order = 10)] public int year { get; set; }
        [DataMember(Order = 11)] public Content? content { get; set; }
        [DataMember(Order = 12)] public List<InpiFormaModele.Cart>? carts { get; set; }
        [DataMember(Order = 13)] public string? created { get; set; }
        [DataMember(Order = 14)] public InpiFormaModele.GreffesCarts? greffesCarts { get; set; }
        [DataMember(Order = 15)] public string? updated { get; set; }
    }

    [DataContract]
    public class DcaInpi
    {
        public string? JsonComplet { get; set; }
        [DataMember(Order = 1)] public int id { get; set; }
        [DataMember(Order = 2)] public AnnualAccount? annualAccount { get; set; }
        [DataMember(Order = 3)] public InpiFormaModele.Partner? partner { get; set; }
        [DataMember(Order = 4)] public InpiFormaModele.PartnerCenter? partnerCenter { get; set; }
        [DataMember(Order = 5)] public string? status { get; set; }
        [DataMember(Order = 6)] public string? validationObservation { get; set; }
        [DataMember(Order = 7)] public string? validationDate { get; set; }
        [DataMember(Order = 8)] public List<string>? rejectionReasons { get; set; }
        [DataMember(Order = 9)] public string? lastAcknowledgeDate { get; set; }
        [DataMember(Order = 10)] public string? statusDate { get; set; }
        [DataMember(Order = 11)] public List<AccountValidationRequestStatusHistory>? accountValidationRequestStatusHistories { get; set; }
        [DataMember(Order = 12)] public List<InpiFormaModele.RegularizationRequest>? regularizationRequests { get; set; }
        [DataMember(Order = 13)] public string? created { get; set; }
        [DataMember(Order = 14)] public string? updated { get; set; }
    }
}
