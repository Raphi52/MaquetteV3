using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les lignes de « Radiation d'office » (PROC_ROF : demandes ROF et RY) et de « Mention d'office » (PROC_MOF : demandes MOF), comme toute formalité du registre
/// (LecteurDemandesFormalite, LecteurImmatriculation.cs). Une ROF ou une MOF naît validée du geste de l'agent ; une RY arrive en demande du greffe du siège.
/// Lot 9 du plan-9ec7f16d, 23/12/2026.
/// </summary>
internal sealed class LecteurRadiationsOffice() : LecteurDemandesFormalite("PROC_ROF", ["ROF", "RY"], [0, 1], 3, "radiée")
{
    protected override string? Precision(string code) => code == "RY" ? "sur notification" : null;
    protected override bool DateDeLaDemande => true;
}

/// <summary>Voir <see cref="LecteurRadiationsOffice"/>.</summary>
internal sealed class LecteurMentionsOffice() : LecteurDemandesFormalite("PROC_MOF", ["MOF"], [0, 1], 0, "mention inscrite")
{
    protected override bool DateDeLaDemande => true;
}

/// <summary>Les lignes de « Avis préalable au BODACC » (PROC_BOAP, lot 39 du plan-9ec7f16d) : les demandes BOAP ; la réclamation n'est une marche que d'une demande réclamée ou refusée.</summary>
internal sealed class LecteurAvisPrealables() : LecteurDemandesFormalite("PROC_BOAP", ["BOAP"], [0, 1, 2, 3, 4, 5, 6], 7, "avis publié"), IRechercheEcran
{
    protected override bool DateDeLaDemande => true;
    public IReadOnlyCollection<string> Criteres { get; } = [CritereDemande, CritereEntreprise];
    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct) => ChercherLesDemandesAsync(baseGreffe, recherche, plafond, ct);
}

/// <summary>Les lignes de « Radiation d'une entreprise » (PROC_RADIATION) : les demandes RA1, RB1, RB2, RD1 et RADAC ; la facturation n'est pas une marche d'une RA1, gratuite.</summary>
internal sealed class LecteurRadiationsDemandees() : LecteurDemandesFormalite("PROC_RADIATION", ["RA1", "RB1", "RB2", "RD1", "RADAC"], [0, 1, 2, 4], 6, "radiée")
{
    protected override int[] Faites(string code) => code == "RA1" ? [0, 1, 2] : base.Faites(code);
    protected override string? Precision(string code) => code switch { "RA1" => "commerçant", "RB2" => "immatriculation secondaire", "RD1" => "société civile", "RADAC" => "agent commercial", _ => null };
    protected override bool DateDeLaDemande => true;
}
