using System.Globalization;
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

    /// <summary>Les micro-entrepreneurs que la liste annuelle de l'INSEE dit sortis du dispositif (Echanges/InseeListeAnnuelle.cs), à radier ou à retirer de la liste ; lot 30 du plan-9ec7f16d.</summary>
    internal const string MicroEntrepreneurs = "Micro-entrepreneurs (INSEE)";

    /// <summary>FrmProcROFSurveillances._requete90P : un avis reçu pendant la vie du dossier, ni écarté ni traité ; pas un établissement secondaire (AC). Un dossier par ligne, son avis le plus récent.</summary>
    private const string RequeteMicro = """
        SELECT TOP (@plafond) s.Id, s.NumeroGestion, s.Siren, e.Denomination, e.Patronyme, e.Prenom, a.AVSIR_DATEEVT, a.AVSIR_DATERECU, a.AVSIR_MOTIFS_EMETTEUR, COUNT(*) OVER () AS Total
        FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        CROSS APPLY (SELECT TOP (1) x.AVSIR_DATEEVT, x.AVSIR_DATERECU, x.AVSIR_MOTIFS_EMETTEUR FROM v2.AVISIR AS x
                     WHERE x.AVSIR_SIREN = s.Siren AND x.AVSIR_EVENEMENT LIKE '%90P%' AND x.AVSIR_INHIBE_EVENEMENT = 0 AND x.AVSIR_DATERECU >= '20200101' AND x.AVSIR_DATERECU >= s.DateImmatriculation
                     ORDER BY x.AVSIR_DATERECU DESC, x.AVSIR_ID_AVSIR DESC) AS a
        WHERE s.Genre = 'Rcs' AND s.DateRadiation IS NULL AND s.TypeRcs <> 'AC'
        ORDER BY s.NumeroGestion, s.Id
        """;

    public override async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var demandes = await base.LireAsync(baseGreffe, aujourdhui, plafond, ct);
        var micro = await LectureEcran.LireAsync(baseGreffe, RequeteMicro, Micro, ct, new SqlParameter("@plafond", plafond));
        if (micro.Total == 0) return demandes;
        // Chaque groupe a son plafond : les demandes déjà faites ne masquent pas la liste à traiter.
        var parGroupe = new Dictionary<string, int> { [MicroEntrepreneurs] = micro.Total };
        await using (var r = await Greffes.LectureV2.LireAsync(baseGreffe, """
            SELECT CASE WHEN NumeroLiaison LIKE 'J%' THEN 1 ELSE 0 END, COUNT(*) FROM rcs.Demande WHERE CodeFonction IN ('ROF', 'RY') AND Etat <> 'X' GROUP BY CASE WHEN NumeroLiaison LIKE 'J%' THEN 1 ELSE 0 END
            """, ct))
            while (await r.ReadAsync(ct)) parGroupe[LecteurImmatriculation.Origine(r.GetInt32(0) == 1 ? "J" : "")] = r.GetInt32(1);
        return new LignesLues([.. micro.Lignes, .. demandes.Lignes], parGroupe.Values.Sum()) { TotalParGroupe = parGroupe };
    }

    private static LigneLue Micro(SqlDataReader r)
    {
        var numero = FormeLigne.Texte(r, "NumeroGestion");
        var gestion = FormeLigne.NumeroGestion(numero);
        var nom = FormeLigne.Texte(r, "Denomination") is { Length: > 0 } d ? d : $"{FormeLigne.Texte(r, "Patronyme")} {FormeLigne.Texte(r, "Prenom")}".Trim();
        var brut = FormeLigne.Texte(r, "AVSIR_DATEEVT");
        DateTime? effet = DateTime.TryParseExact(brut, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var le) ? le : null;
        return new LigneLue(nom.Length > 0 ? nom : $"Dossier {gestion}",
            FormeLigne.Joindre($"Dossier {gestion}", $"SIREN {FormeLigne.Siren(FormeLigne.Texte(r, "Siren"))}", FormeLigne.Texte(r, "AVSIR_MOTIFS_EMETTEUR"),
                effet is null ? null : $"effet au {FormeLigne.Date(effet)}", $"liste reçue le {FormeLigne.Date(FormeLigne.DateDe(r, "AVSIR_DATERECU"))}"), MicroEntrepreneurs, "AFaire", [])
        {
            Saisies = new Dictionary<string, string>
            {
                [GesteEcran.Cle(EcrivainFormaliteOffice.EtapeDossier, EcrivainFormaliteOffice.ChampGestion)] = numero,
                [GesteEcran.Cle(EcrivainFormaliteOffice.EtapeFormalite, EcrivainFormaliteOffice.ChampEffet)] = effet?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
            },
        };
    }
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

/// <summary>Les lignes de « Radiation d'une entreprise » (PROC_RADIATION) : les demandes de radiation que l'écrivain joue (RA1, RB1, RB2, RD1, RADAC et leurs formes rares) ; la facturation n'est pas une marche d'une RA1, gratuite.</summary>
internal sealed class LecteurRadiationsDemandees() : LecteurDemandesFormalite("PROC_RADIATION", [.. EcrivainModificationRcs.Radiation.Processus.Keys], [0, 1, 2, 4], 6, "radiée")
{
    protected override int[] Faites(string code) => code is "RA1" or "RI1" ? [0, 1, 2] : base.Faites(code);
    protected override string? Precision(string code) => code switch { "RA1" => "commerçant", "RB2" => "immatriculation secondaire", "RD1" => "société civile", "RC1" => "groupement", "RC2" => "secondaire d'un groupement", "RD2" => "secondaire d'une société civile", "RA2" => "secondaire d'un commerçant", "RI1" => "EIRL", "RADAC" => "agent commercial", _ => null };
    protected override bool DateDeLaDemande => true;
}
