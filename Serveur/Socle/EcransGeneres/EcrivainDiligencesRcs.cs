using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurDiligencesRcs;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Diligences RCS » (PROC_MDIL) : ENREGISTRER une diligence corrigee dans sa fiche. Mode d'emploi : EcrivainEcran.cs ; la
/// fiche : LecteurDiligencesRcs.cs. Plan « RIG v3 100 % fonctionnel », lot 3, 26/11/2026.
///
/// SOURCE (ancien RIG) : OPE_DILIGENCE_RCS (PROC_MDIL\OPE_DILIGENCE_RCS.cs:28-34, zones liees aux colonnes DLGRC_*), sauvee
/// par ETP_DILIGENCE_RCS.DoSauveAfterOperation -> DiligenceRcs.Sauve (ETP_DILIGENCE_RCS.cs:47-58 ; DiligenceRcs.cs:410-430,
/// qui n'ecrit rien d'autre que la diligence, ses relances et ses parametres inchanges).
///
/// CONTROLES DE RIG v2, dans l'ordre, avant toute ecriture (un refus n'ecrit rien) :
///   1. la diligence existe et a un dossier (sinon « Diligence introuvable ») ; seuls les champs des sections Diligence, État
///      et Régularisation se modifient (les parametres et les relances sont des sous-listes en lecture ici) ;
///   2. « Nature de la diligence » est obligatoire (ultComboNatureDiligence.MetierObligatoire, OPE_DILIGENCE_RCS.Designer.cs:96) ;
///   3. la taille de la colonne borne la saisie (RIG_DEV : origine 3, nature 10, motif 5, etats 1 caractere). ECART VOULU (lot 16 du plan-ed72ac5b,
///      22/12/2026) : la nature, le motif et les deux etats doivent aussi etre dans leur liste ; RIG v2 ne l'exigeait pas (MetierValeurInexistanteErreur =
///      false, Designer :98, :107, :116, :125), et la base de la V3 le tient par des cles etrangeres et des CHECK (RCS-002). Une valeur deja en place reste ;
///   4. la date de regularisation est une date.
///
///   5. L'ACTION RCS de la diligence (OPE_ACTION_RCS, lot 12 du plan-0b5d53ce, 04/12/2026) : son code processus (ultTextCodeProc,
///      ACTRC_CODE_PROSS, 40 caracteres) et son etat (ultComboEtatAction, ACTRC_ETAT_ACTION, 1 caractere), obligatoires
///      (OPE_ACTION_RCS.Designer.cs:74, :83), l'etat hors referentiel admis (MetierValeurInexistanteErreur = false, :85) ; une diligence
///      sans action n'en a pas a modifier. CHAMPS EN ROUGE : chaque controle nomme son champ, tous a la fois.
///
/// CE QUI S'ECRIT (v2.DILIGENCE_RCS) : les colonnes des champs modifies ; l'action (rcs.Action = ACTION_RCS) si l'un de ses
/// champs change (« if (_operationActionRcs.IsChanged()) DiligenceRcs.ActionRcs.Sauve(cnx) », ETP_DILIGENCE_RCS.cs:54-56). Trace :
/// famille « dossier », « a modifie », avant et apres.
///
/// « SUPPRIMER LA DILIGENCE » (l'operation supprimee, ETP_DILIGENCE_RCS.cs:50-52 : DiligenceRcs.Delete(cnx, true), puis son action) --
/// DiligenceRcs.cs:352-376 et ActionRcs.cs:798-836 : ses exercices rendus a la surveillance (EXRCC_DATE_RELANCE vide, EXRCC_ETAT_DCA
/// « 00 », EXRCC_ID_DLGRC vide), ses relances, la diligence, ses parametres (apres elle : DLGRC_ID_DLGPA est sa cle etrangere dans
/// RIG_DEV), puis son action : les demandes, evenements, notes, autres diligences et divergences qui la citent sont detaches, l'action
/// est supprimee -- SAUF si elle porte d'autres diligences (une SDCA : une par exercice) : elle reste alors intacte (DiligenceRcs.cs:377-382,
/// _IsActionPartagee :392-403 ; lot 56). Une action qu'une autre table cite encore (mention, casier, lettre recommandee, liasse CFE... : cles etrangeres NO
/// ACTION de RIG_DEV, lues le 04/12/2026) est refusee : la base de RIG v2 refuserait la suppression. Trace : « a supprime ».
///
/// NON REPRIS (nommes) : la demande MDIL (« Modification des diligences … », PROC_MDIL.cs:28-30), non facturee
/// (MetierFacture = false, PROC_MDIL.Designer.cs:64) : une trace, remplacee par le journal des gestes.
/// </summary>
internal sealed class EcrivainDiligencesRcs : IEcrivainEcran
{
    /// <summary>Le nom de l'ecran au journal des gestes (le titre du descripteur) : le lecteur le relit pour l'etat.</summary>
    internal const string NomEcran = "Diligences RCS";

    public string Procedure => "PROC_MDIL";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    /// <summary>Le geste nomme du descripteur (ModifierAffaire.cs, PROC_MDIL), au mot pres.</summary>
    internal const string Supprimer = "Supprimer la diligence";

    /// <summary>Les champs de l'action RCS : leur colonne de rcs.Action (ACTION_RCS) et sa taille dans RIG_DEV.</summary>
    private static readonly (string Champ, string Colonne, int Taille)[] ColonnesAction =
        [(ChampCodeProcessus, "CodeProcessus", 40), (ChampEtatAction, "EtatAction", 1)];

    /// <summary>Les tables qui citent une action RCS par une cle etrangere NO ACTION de RIG_DEV (lues le 04/12/2026) et qu'ActionRcs.Delete ne
    /// detache pas (ActionRcs.cs:798-836) : une action qu'elles citent ne se supprime pas.</summary>
    private static readonly (string Table, string Colonne, string Libelle)[] CitentAction =
    [
        ("rcs.Mention", "IdAction", "une mention"), ("rcs.DemandeCasier", "IdAction", "une demande au casier judiciaire"),
        // Le modele neuf tient par une cle ce que RIG v2 laissait orphelin : ce qu'une action a inscrit ou ferme au registre.
        ("rcs.Etablissement", "IdActionOuverture", "un établissement"), ("rcs.Etablissement", "IdActionFermeture", "un établissement"),
        ("rcs.NomDomaine", "IdAction", "un nom de domaine"), ("rcs.Dirigeant", "IdAction", "un dirigeant"),
        ("v2.LETTRE_RECOMMANDEE", "LTREC_ID_ACTRC", "une lettre recommandée"), ("v2.ACTION_RCS_GED_ANNEXES", "ACRGA_ID_ACTRC", "une annexe GED"),
        ("v2.CFE_LOT_ACTION", "LOTAC_ID_ACTRC", "un lot CFE"), ("v2.CFE_LIASSE_XML_FILE", "LIAFILE_ID_ACTRC", "une liasse CFE"),
        ("rcs.PatrimoineAffecte", "IdActionDebut", "une affectation de patrimoine"),
        ("rcs.PatrimoineAffecte", "IdActionFin", "une affectation de patrimoine"),
        ("v2.NOTIFICATION_RCS", "NTFRC_ID_ACTRC", "une notification"), ("v2.NOTIFICATION_RCS_XML", "NTFXML_ID_ACTRC", "une notification"),
        ("rcs.SaisineJuge", "IdAction", "une procédure du juge"),
    ];

    /// <summary>Ce qu'ActionRcs.Delete detache avant de supprimer l'action (ActionRcs.cs:800-834).</summary>
    private static readonly (string Table, string Colonne)[] Detachees =
    [
        ("rcs.EvenementRegistre", "IdAction"), ("rcs.Note", "IdAction"),
        ("rcs.Diligence", "IdActionRcs"), ("rcs.Divergence", "IdAction"),
    ];

    /// <summary>Les champs ecrits : leur section, leur colonne de v2.DILIGENCE_RCS et sa taille dans RIG_DEV (0 : sans borne).</summary>
    private static readonly (string Section, string Champ, string Colonne, int Taille)[] Colonnes =
    [
        (SectionDiligence, ChampOrigine, "OrigineInformation", 3), (SectionDiligence, ChampNature, "NatureDiligence", 10),
        (SectionDiligence, ChampMotif, "MotifDiligence", 5), (SectionEtat, ChampEtatDiligence, "EtatDiligence", 1),
        (SectionEtat, ChampEtatRelance, "EtatRelance", 1), (SectionRegularisation, ChampDateRegularisation, "DateRegularisation", 0),
        (SectionRegularisation, ChampValeurAttendue, "ValeurAttendue", 0),
    ];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // 1. La diligence, verrouillee en ecriture jusqu'a la fin de la transaction ; les champs qui s'enregistrent.
        if (geste.Demande.Ids is not [var id] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            || await LireDiligenceAsync(geste.Base, geste.Transaction, n, ct) is not { } d)
            return IssueGeste.Refuser($"Diligence introuvable dans la base du greffe ({string.Join(", ", geste.Demande.Ids)}).");
        if (geste.Demande.Nom == Supprimer) return await SupprimerAsync(geste, d, ct);
        if (geste.Demande.Nom is { Length: > 0 } geste2) return IssueGeste.Refuser($"Geste inconnu de l'écran « {NomEcran} » : {geste2}.");
        var saisis = new Dictionary<string, string>(StringComparer.Ordinal);
        var saisisAction = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (cle, valeur) in geste.Demande.Valeurs)
        {
            if (ColonnesAction.FirstOrDefault(c => GesteEcran.Cle(SectionAction, c.Champ) == cle) is { Champ: not null } action)
            {
                saisisAction[action.Champ] = valeur.Trim();
                continue;
            }
            var colonne = Colonnes.FirstOrDefault(c => GesteEcran.Cle(c.Section, c.Champ) == cle);
            if (colonne.Champ is null) return IssueGeste.Refuser($"« {cle} » ne se modifie pas dans une diligence de RIG v2.");
            saisis[colonne.Champ] = colonne.Champ == ChampValeurAttendue ? valeur : valeur.Trim();
        }

        // 2. a 5. Les controles, chacun sur son champ (en rouge), tous a la fois : la nature est obligatoire ; la taille des colonnes ;
        // la date ; l'action RCS (code processus et etat obligatoires, une diligence sans action n'en a pas).
        var erreurs = new List<ChampEnErreur>();
        if (saisis.TryGetValue(ChampNature, out var nature) && nature.Length == 0)
            erreurs.Add(IssueGeste.Champ(SectionDiligence, ChampNature, $"« {ChampNature} » est obligatoire."));
        foreach (var (section, champ, _, taille) in Colonnes.Where(c => saisis.ContainsKey(c.Champ)))
        {
            var v = saisis[champ];
            if (taille > 0 && v.Length > taille)
                erreurs.Add(IssueGeste.Champ(section, champ, $"« {champ} » : {taille} caractère{(taille > 1 ? "s" : "")} au plus ({v.Length} saisis)."));
            if (champ == ChampDateRegularisation && v.Length > 0
                && !DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                erreurs.Add(IssueGeste.Champ(section, champ, $"« {champ} » : date illisible ({v})."));
            // Un code hors de sa liste (en-tete, 3).
            if (v.Length > 0 && v.Length <= taille && v != d.Valeurs[champ] && await HorsListeAsync(geste, champ, v, ct) is { } motif)
                erreurs.Add(IssueGeste.Champ(section, champ, motif));
        }
        foreach (var (champ, _, taille) in ColonnesAction.Where(c => saisisAction.ContainsKey(c.Champ)))
        {
            var v = saisisAction[champ];
            if (d.IdAction is null)
                erreurs.Add(IssueGeste.Champ(SectionAction, champ, $"La diligence {d.Nature} du dossier {d.Dossier} n'a pas d'action RCS : « {champ} » ne se saisit pas."));
            else if (v.Length == 0) erreurs.Add(IssueGeste.Champ(SectionAction, champ, $"« {champ} » est obligatoire."));
            else if (v.Length > taille)
                erreurs.Add(IssueGeste.Champ(SectionAction, champ, $"« {champ} » : {taille} caractère{(taille > 1 ? "s" : "")} au plus ({v.Length} saisis)."));
            else if (await HorsListeAsync(geste, champ, v, ct) is { } motif) erreurs.Add(IssueGeste.Champ(SectionAction, champ, motif));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // Ce qui change vraiment (une valeur egale a celle de la base ne s'ecrit pas).
        var avant = d.Valeurs;
        var changes = saisis.Where(s => avant[s.Key] != s.Value).ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        var changesAction = saisisAction.Where(s => avant[s.Key] != s.Value).ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        if (changes.Count == 0 && changesAction.Count == 0)
            return IssueGeste.Refuser($"Aucun champ n'est modifié : la diligence {d.Nature} du dossier {d.Dossier} garde ses valeurs.");

        var affectations = new List<string>();
        var parametres = new List<SqlParameter> { new("@id", n) };
        foreach (var (_, champ, colonne, _) in Colonnes.Where(c => changes.ContainsKey(c.Champ)))
        {
            affectations.Add($"{colonne} = @{colonne}");
            var v = changes[champ];
            object valeur = v.Length == 0 ? DBNull.Value
                : champ == ChampDateRegularisation ? DateTime.ParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture) : v;
            parametres.Add(new SqlParameter($"@{colonne}", valeur));
        }
        if (affectations.Count > 0)
        {
            var touchees = await geste.EcrireAsync($"UPDATE rcs.Diligence SET {string.Join(", ", affectations)} WHERE Id = @id",
                                                   ct, [.. parametres]);
            if (touchees != 1) throw new InvalidOperationException($"Diligence {n} : {touchees} ligne(s) mise(s) a jour au lieu d'une.");
        }
        if (changesAction.Count > 0)
        {
            var parametresAction = new List<SqlParameter> { new("@action", d.IdAction!.Value) };
            var affectationsAction = ColonnesAction.Where(c => changesAction.ContainsKey(c.Champ)).Select(c =>
            {
                parametresAction.Add(new SqlParameter($"@{c.Colonne}", changesAction[c.Champ]));
                return $"{c.Colonne} = @{c.Colonne}";
            }).ToList();
            await geste.EcrireAsync($"UPDATE rcs.Action SET {string.Join(", ", affectationsAction)} WHERE Id = @action", ct, [.. parametresAction]);
        }
        foreach (var (cle, valeur) in changesAction) changes[cle] = valeur;

        var nom = $"la diligence {changes.GetValueOrDefault(ChampNature, d.Nature)} du dossier {d.Dossier}";
        return IssueGeste.Ecrit($"Diligence {changes.GetValueOrDefault(ChampNature, d.Nature)} du dossier {d.Dossier} enregistrée dans la base du greffe : " +
                                $"{string.Join(", ", Colonnes.Select(c => c.Champ).Concat(ColonnesAction.Select(c => c.Champ)).Where(changes.ContainsKey).Select(c => $"« {c} »"))}.",
            [id], new TraceGeste("dossier", nom, id, "a modifie", changes.Keys.ToDictionary(c => c, c => avant[c]), changes));
    }
    /// <summary>Le refus d'un code que la liste de son champ n'a pas ; null s'il y est, ou si le champ n'est pas un code.</summary>
    private static async Task<string?> HorsListeAsync(GesteEnCours geste, string champ, string code, CancellationToken ct)
    {
        if (champ is ChampEtatDiligence or ChampEtatRelance or ChampEtatAction)
        {
            var liste = champ == ChampEtatDiligence ? EtatsDiligence : champ == ChampEtatRelance ? EtatsRelance : EtatsAction;
            return liste.Any(e => e.Code == code) ? null
                : $"« {champ} » : « {code} » n'est pas un état connu ({string.Join(", ", liste.Select(e => $"{e.Code} {e.Libelle}"))}).";
        }
        if (champ is not (ChampNature or ChampMotif)) return null;
        var table = champ == ChampNature ? "rcs.NatureDiligence" : "rcs.MotifDiligence";
        await using var r = await geste.LireAsync($"SELECT 1 FROM {table} WHERE Code = @code", ct, new SqlParameter("@code", code));
        return await r.ReadAsync(ct) ? null : $"« {champ} » : « {code} » n'est pas dans la liste du greffe.";
    }

    /// <summary>« Supprimer la diligence » (en-tete) : DiligenceRcs.Delete(cnx, true) puis ActionRcs.Delete (ETP_DILIGENCE_RCS.cs:50-52).</summary>
    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, DiligenceLue d, CancellationToken ct)
    {
        if (geste.Demande.Valeurs.Count > 0)
            return IssueGeste.Refuser($"« {Supprimer} » ne s'accompagne d'aucune modification : enregistrez-les à part, ou supprimez la diligence sans rien changer.");
        // Une action qui porte d'autres diligences (une SDCA : une diligence par exercice) reste, intacte : RIG v2 ne la supprime qu'avec sa
        // DERNIERE diligence (DiligenceRcs.Delete, DiligenceRcs.cs:377-382 ; _IsActionPartagee :392-403, lue AVANT la suppression).
        // fix-ok: cause mesuree (lot 56, 12/12/2026) -- la V3 detachait les autres diligences de l'action (Detachees) puis la supprimait :
        // une diligence SDCA voisine perdait son action, donc son dossier dans la liste (LecteurDiligencesRcs.Dossier).
        var actionPartagee = false;
        if (d.IdAction is { } actionLue)
            await using (var r = await geste.LireAsync("SELECT TOP (1) 1 FROM rcs.Diligence WHERE IdActionRcs = @a AND Id <> @d", ct,
                             new SqlParameter("@a", actionLue), new SqlParameter("@d", d.Id)))
                actionPartagee = await r.ReadAsync(ct);
        // Une action qu'une autre table cite encore : la base de RIG v2 refuserait sa suppression (cle etrangere NO ACTION).
        if (d.IdAction is { } action && !actionPartagee)
            foreach (var (table, colonne, libelle) in CitentAction)
                if (await DemandeClotureeV2.ColonneAsync(geste, table, colonne, ct))
                {
                    await using var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM {table} WHERE {colonne} = @a", ct, new SqlParameter("@a", action));
                    if (await r.ReadAsync(ct))
                        return IssueGeste.Refuser(IssueGeste.Champ(SectionAction, ChampCodeProcessus,
                            $"L'action RCS de la diligence {d.Nature} du dossier {d.Dossier} est citée par {libelle} ({table}) : la base de RIG v2 refuse de la supprimer."));
                }

        // Ecritures : les exercices rendus a la surveillance, les relances, la diligence, ses parametres, puis son action.
        var id = new SqlParameter("@id", d.Id);
        if (await DemandeClotureeV2.ColonneAsync(geste, "rcs.Exercice", "IdDiligence", ct))
            await geste.EcrireAsync("UPDATE rcs.Exercice SET DateRelance = NULL, EtatDca = '00', IdDiligence = NULL WHERE IdDiligence = @id", ct,
                new SqlParameter("@id", d.Id));
        var relances = await DemandeClotureeV2.TableAsync(geste, "rcs.Relance", ct)
            ? await geste.EcrireAsync("DELETE FROM rcs.Relance WHERE IdDiligence = @id", ct, new SqlParameter("@id", d.Id)) : 0;
        var supprimees = await geste.EcrireAsync("DELETE FROM rcs.Diligence WHERE Id = @id", ct, id);
        if (supprimees != 1) throw new InvalidOperationException($"Diligence {d.Id} : {supprimees} ligne(s) supprimée(s) au lieu d'une.");
        if (d.IdParametre is { } parametre)
            await geste.EcrireAsync("DELETE FROM rcs.ParametreDiligence WHERE Id = @p", ct, new SqlParameter("@p", parametre));
        if (d.IdAction is { } idAction && !actionPartagee)
        {
            foreach (var (table, colonne) in Detachees)
                if (await DemandeClotureeV2.ColonneAsync(geste, table, colonne, ct))
                    await geste.EcrireAsync($"UPDATE {table} SET {colonne} = NULL WHERE {colonne} = @a", ct, new SqlParameter("@a", idAction));
            await geste.EcrireAsync("DELETE FROM rcs.DemandeObjet WHERE IdAction = @a", ct, new SqlParameter("@a", idAction)); // la demande reste, sans son action
            await geste.EcrireAsync("DELETE FROM rcs.Action WHERE Id = @a", ct, new SqlParameter("@a", idAction));
        }
        var idTexte = d.Id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Diligence {d.Nature} du dossier {d.Dossier} supprimée de la base du greffe, avec {relances} relance{(relances > 1 ? "s" : "")}" +
                                $"{(d.IdParametre is null ? "" : ", ses paramètres")}{(d.IdAction is null ? "" : actionPartagee ? " ; son action RCS, qui porte d'autres diligences, est gardée" : " et son action RCS")} ; ses exercices reviennent à la surveillance des dépôts.",
            [idTexte], new TraceGeste("dossier", $"la diligence {d.Nature} du dossier {d.Dossier}", idTexte, "a supprime", d.Valeurs, null));
    }
}
