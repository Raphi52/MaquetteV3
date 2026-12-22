namespace RigV3.Bancs;

/// <summary>
/// L'HORLOGE D'UN BANC (SED-015 CA05, lot 35 du plan-78e3a1ea) : posee dans le serveur du banc a la place de TimeProvider.System
/// (ModuleExploitation l'inscrit par TryAdd : celle du banc, posee avant les modules, passe devant). Sans <see cref="Fixe"/>, c'est l'heure de
/// la machine et les autres controles du banc ne changent pas ; fixee, elle joue un instant choisi. Le controle SED-015 CA05 d'un banc
/// (arrivees, courriers, recommandes) passe son greffe au fuseau de Mayotte, fixe l'horloge a <see cref="SoireeUtc"/> et exige que la route
/// ecrive <see cref="LendemainMayotte"/> : l'heure du greffe, ni celle du serveur, ni UTC.
/// </summary>
internal sealed class HorlogeBanc : TimeProvider
{
    /// <summary>Le fuseau du catalogue pour Mayotte (Mamoudzou ; IANA Indian/Mayotte, UTC+3 sans heure d'ete) : le nom Windows que
    /// sys.time_zone_info connait et que Fuseaux.ParDefaut donne aux greffes « 976 ».</summary>
    public const string FuseauMayotte = "E. Africa Standard Time";

    /// <summary>Le fuseau de la metropole, celui des greffes des bancs.</summary>
    public const string FuseauParis = "Romance Standard Time";

    /// <summary>L'instant du controle : lundi 21/12/2026 21:30 UTC (22:30 a Paris), deja mardi 22/12 00:30 a Mayotte.</summary>
    public static readonly DateTimeOffset SoireeUtc = new(2026, 12, 21, 21, 30, 0, TimeSpan.Zero);

    /// <summary>Ce que la V3 doit ecrire pour un greffe de Mayotte a cet instant (CONVERT(varchar(16), date, 120)).</summary>
    public const string LendemainMayotte = "2026-12-22 00:30";

    /// <summary>Le SQL qui pose le fuseau @f sur la fiche du greffe @c du catalogue commun, avec son auteur et sa date (SOC-007 CA06).</summary>
    public const string PoserFuseau = "UPDATE soc.Greffe SET Fuseau = @f, ModifiePar = 'banc', ModifieLe = SYSDATETIME() WHERE CodeGreffe = @c;";

    /// <summary>L'instant fixe ; null : l'heure de la machine.</summary>
    public DateTimeOffset? Fixe { get; set; }

    public override DateTimeOffset GetUtcNow() => Fixe ?? base.GetUtcNow();
}
