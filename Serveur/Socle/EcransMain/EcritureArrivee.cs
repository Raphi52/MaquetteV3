using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Arrivees;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Arrivée du courrier » (PROC_ARRIVEE, écran fait main web/src/ecrans/EcranArrivee.tsx) : le geste ENREGISTRER UNE ARRIVÉE, la
/// saisie OPE_ARRIVEE de RIG v2. Joué par la route POST RoutesArrivee.Enregistrer (ModuleArrivee.cs) dans la transaction et le journal
/// des gestes du socle (EcrivainsEcrans.JouerAsync, sa version pour un écran fait main) : mêmes gardes d'écriture (v2.* seulement).
/// Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 7, 28/11/2026 ; la lecture : LectureArrivees.cs.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - RIG\DLL\Processus\PROC_ARRIVEE\OPE_ARRIVEE.cs : au chargement de la saisie, l'arrivée est CRÉÉE en base, mode « PTT »
///     (DoChargerDonnees, :54-57 ; mode et date proposés : DoInitZoneSaisie, :50-53) ; sa case courrier vaut « A » (:28-31) ; le mode
///     et la date choisis la mettent à jour (ultModeArrivee_ChangementValeur, :58-66 ; ultDateArrivee_ChangementValeur, :67-75) ;
///     PROC_ARRIVEE.DoSauveAfterEtape la sauve à la validation (PROC_ARRIVEE.cs:131-135, _SauverArrivees :167-170) ;
///   - Outils\DLL\RigMetier\Demande\Arrivee.cs, CreateArrivee (:28-42) : ARRV_MODE_ARRIVEE, ARRV_DATEHEURE = maintenant, et le
///     numéro ARRV_NUM_ARRIVEE = Numerotation.Generer(greffe, « ARRD », année, quantième de ARRV_DATEHEURE) -- ici num.Attribuer de la
///     base V3 (geste.AttribuerNumeroAsync, série ARRD par jour, NUM-005_reprise.sql:986), dans la transaction : un geste refusé ne
///     consomme aucun numéro ;
///   - le combo du mode (Rig_Ult_Metier\COMBO\RCS\ULT_COMBO_MODE_ARRIVEE.cs:8-10, Outils.makeSqlStandard :3-18) liste MODE_ARRIVEE
///     avec sa colonne SAISIE = R_MODEARRIVE_UTILISABLE_SAISIE : un mode absent ou non utilisable en saisie n'est pas offert, la V3
///     le refuse (RIG v2 n'a pas de message : la valeur n'est pas dans la liste).
/// LA DATE : celle de la saisie à minuit quand l'agent en choisit une autre que le jour (le Ult_Date de RIG v2 porte une date seule,
/// :52, :67-75) ; le jour même, l'instant de la création (CreateArrivee, :33). Le numéro est toujours celui du jour de la saisie (:34).
/// L'ARRIVÉE SEULE : la demande du processus ARRIVEE, l'affaire du pli, les demandes saisies sous l'arrivée et leurs éditions sont le
/// geste « Enregistrer un pli » (TRA-004, lot 6 du plan-78e3a1ea : Serveur/Socle/Arrivees/PlisArrivee.cs, route RoutesArrivees.Plis), que
/// l'écran emploie ; ce geste-ci reste pour ses bancs (EcransMainBaseCheck lot 7, sonde PROC_ARRIVEE du parcours complet) et partage
/// avec le pli le mode, la date et le numéro (PlisArrivee.ModeAsync, Instant, CreerArriveeAsync).
/// TRACE : famille « demande », « a cree ».
/// </summary>
public static class EcritureArrivee
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Arrivée du courrier";

    /// <summary>Le mode proposé par RIG v2 (OPE_ARRIVEE.DoInitZoneSaisie, :51).</summary>
    public const string ModeParDefaut = "PTT";

    /// <summary>La case courrier d'une arrivée saisie (OPE_ARRIVEE.cs:30).</summary>
    public const string CaseCourrier = "A";

    /// <summary>La série des numéros d'arrivée (Arrivee.cs:34).</summary>
    public const string Serie = "ARRD";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Creer];

    /// <summary>Enregistre l'arrivée du mode et de la date saisis (Valeurs du geste), par les règles du pli (Socle/Arrivees/PlisArrivee.cs :
    /// mode, date, numéro ARRD du jour) -- la saisie complète, avec ses demandes, est RoutesArrivees.Plis (TRA-004).</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        DateOnly? date = null;
        if (Valeur(geste, RoutesArrivee.ChampDate) is { Length: > 0 } texte)
        {
            if (!DateOnly.TryParseExact(texte, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return IssueGeste.Refuser($"« {RoutesArrivee.ChampDate} » n'est pas une date : {texte}.");
            date = d;
        }
        var (mode, libelle, refus) = await PlisArrivee.ModeAsync(geste, Valeur(geste, RoutesArrivee.ChampMode), ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        var instant = PlisArrivee.Instant(geste.Maintenant, date);
        var (arrivee, refusNumero) = await PlisArrivee.CreerArriveeAsync(geste, mode!, instant, ct);
        if (arrivee is null) return IssueGeste.Refuser(refusNumero!);

        var apres = new { arrivee.Numero, Mode = mode, DateHeure = instant.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), Case = CaseCourrier };
        return IssueGeste.Ecrit($"Arrivée n°{arrivee.Numero} enregistrée ({libelle}, {instant:dd/MM/yyyy}).", [arrivee.Numero],
            new TraceGeste("demande", $"l'arrivée {arrivee.Numero}", arrivee.Id.ToString(CultureInfo.InvariantCulture), "a cree", null, apres));
    }

    private static string? Valeur(GesteEnCours geste, string cle)
        => geste.Demande.Valeurs.TryGetValue(cle, out var v) ? v?.Trim() : null;
}
