// Conserver le nom complet des deux types déjà exposés par TraitementCommandes.
namespace RigV3Desktop
{
    public enum IssueDelivrance { Delivrance, Reserve, Rejet }
    public sealed record ControleDelivrance(IssueDelivrance Issue, DateOnly? DerniereFormalite, int? Jours,
        string? Motif, int Seuil);
}

namespace RigV3.Contrats.EcransMain
{
    /// <summary>Valeurs du geste Valider. Le serveur calcule la décision pour le choix courant,
    /// sans tenir compte de la confirmation ni de la version reçues.</summary>
    public static class ChampsDecisionCommandeWeb
    {
        public const string Version = "VersionDecision";
        /// <summary>« 1 » seulement après accord explicite sur ce choix et cette version.</summary>
        public const string Confirmation = "ConfirmationDecision";
        /// <summary>Codes produit séparés par des virgules (CNO-RC, CNO-FS, CNO-TUP).</summary>
        public const string SousTypes = "SousTypesCno";
        public const string Opposition = "CertificatDOpposition";
        /// <summary>« JAL » ou « BODACC » pour la transmission universelle.</summary>
        public const string Publication = "PublicationTup";
        public const string Projet = "ProjetFusion";
        public const string Etablissement = "Etablissement";
    }

    public sealed record LectureDecisionCommandeWeb(int Commande, Dictionary<string, string> Valeurs)
    {
        public const string Route = "/ecrans-main/{greffe}/commandes-web/decision";
    }

    public sealed record ProjetFusionLu(string Cle, string Code, DateOnly? DateEffet, string? Numero, DateOnly? DateFormalite);
    public sealed record EtablissementCertificatLu(int Id, string Type);
    public sealed record PieceCertificatLue(string Libelle, string Maquette, int Exemplaires, bool Lettre, bool AvantImpression,
        string Papier = "SECURISE");

    /// <summary>Refus interdit l'écriture. Une réserve ou un contrôle manuel exige une confirmation
    /// du choix explicite. Une version différente impose de présenter le contrôle à nouveau.</summary>
    public sealed record DecisionCommandeWebLue
    {
        public string Version { get; init; } = "";
        public string? Refus { get; init; }
        public string? Reserve { get; init; }
        public bool FailliteAveree { get; init; }
        public bool FaillitePossible { get; init; }
        public bool CertificatsRcsActifs { get; init; }
        public bool ControleManuel { get; init; }
        public bool OppositionPossible { get; init; }
        public int QuantiteCno { get; init; }
        public bool ConfirmationRequise { get; init; }
        public DateOnly DateTravail { get; init; }
        public DateOnly? DerniereFormalite { get; init; }
        public int? Jours { get; init; }
        public int? Seuil { get; init; }
        public string[] SousTypes { get; init; } = [];
        public ProjetFusionLu[] Projets { get; init; } = [];
        public EtablissementCertificatLu[] Etablissements { get; init; } = [];
        public PieceCertificatLue[] Pieces { get; init; } = [];
    }
}
