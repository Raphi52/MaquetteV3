namespace RigV3.Serveur.Socle.EcransGeneres;

internal sealed partial class EcrivainImmatriculation
{
    /// <summary>
    /// « Immatriculation d'un agent commercial » (PROC_IMMATAC) : « Valider la formalité » d'une immatriculation au registre spécial des agents
    /// commerciaux (processus IAC de RIG v2, MODELE_PROCESSUS 1077 ; lot 3 du plan-9ec7f16d, 22/12/2026). Le geste est celui d'un commerçant
    /// (EcrivainImmatriculation.Commercant.cs) : mêmes contrôles, même identité, même décision. Ici, ce qui en diffère.
    ///
    /// SOURCE (ancien RIG) : les étapes du modèle 1077 (1RAC, 2RIPP_S, 2RPAC_3, ETB_PCPEC, 4R1_AC, RCSIAC1, RCSIACR), et ce que les 429 IAC
    /// validées depuis 2025 ont écrit dans RIG_DEV (référence : la demande 7028020, facture 26-019162) :
    ///   - le dossier AC (2026AC0095, série RGAC), chronologique de la série des agents commerciaux (RC6 : F26/000174), caduc cinq ans après
    ///     (DSSRC_DATE_MAJ_CADUCITE, 429 sur 429), sans date de première immatriculation ;
    ///   - l'évènement et la mention IAC, sans dépôt ; l'adresse professionnelle APA, non commerciale ; l'activité du dossier avec son texte ;
    ///   - le casier judiciaire au motif IRAC (426 sur 429) ; aucune annonce BODACC (429 sur 429) ;
    ///   - la facture 21-RCIAC, 21-61, 21-63 x 5, 803, due même par un micro-entrepreneur ; l'extrait au rang 5, quatre exemplaires ;
    ///   - la lettre de réclamation ARECLAREJ_10_IMP.
    /// NON REPRIS (nommé au message) : le contrat d'agence déposé (2RDASAC) et le contrôle du fichier national des interdits de gérer (4FNIG), qui a son écran.
    /// </summary>
    internal sealed class ImmatriculationAgentCommercial : ImmatriculationCommercant
    {
        internal const string NomEcranAgent = "Immatriculation d'un agent commercial", EtapeAgent = "Agent commercial";
        internal const string NonReprisAgent = "Non repris par la V3 : la réponse au guichet unique (INPI), le dépôt de son contrat, " +
                                               "la vérification au fichier des interdits de gérer.";

        public override string Procedure => "PROC_IMMATAC";
        public override string Ecran => NomEcranAgent;
        internal override bool AgentCommercial => true;
        internal override string EtapePersonne => EtapeAgent;
    }
}
