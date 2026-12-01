using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurImprimantesGreffe;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Imprimantes du greffe » (PROC_IMP_WIN) : AJOUTER, MODIFIER et SUPPRIMER une imprimante lot 1 ou lot 2 du greffe, dans la grille.
/// Mode d'emploi : EcrivainEcran.cs ; les lignes : LecteurImprimantesGreffe.cs. Plan « RIG v3 complet, mesure par le banc du parcours
/// complet », lot 6, 28/11/2026 ; Supprimer : plan-96fcff70, lot 1, 01/12/2026 (la regle reprise de la branche de secours
/// autowin/recovery/run-866c7e7a9e1f-1, 74589c59, dans la structure de ce fichier).
///
/// SOURCE (ancien RIG) : Outils\Impression\PROC_IMP_WIN\ETP_IMP_LOTS -- la saisie OPE_SAISIE_IMP_LOT1 et OPE_SAISIE_IMP_LOT2, bouton
/// « Enregistrer » (_Valider) ; les entites RigMetier\Edition\ImprimanteLot1.cs, ImprimanteLot2.cs et TagPostscript.cs.
///   - OBLIGATOIRES : « Nom » et « Redirigée vers l'imprimante physique » (MetierObligatoire, OPE_SAISIE_IMP_LOT1.Designer.cs:93, :103 ;
///     OPE_SAISIE_IMP_LOT2.Designer.cs:95, :105) ; en ajout, le lot dit l'onglet, donc la table. Tailles : celles de RIG_DEV
///     (R_IMPRIMANTE_VALEUR 50, R_IMPRIMANTE_EMPLACEMENT_IMP 100 ; IMPED_NOM_LOGIQUE et IMPED_NOM_PHYSIQUE 255) ;
///   - AJOUT LOT 1 (OPE_SAISIE_IMP_LOT1.cs:131-134, ImprimanteLot1.CreateImprimanteLot1, ImprimanteLot1.cs:66-79) : valeur, libelle et
///     synonyme = le nom ; emplacement = l'imprimante physique ; differe et active saisis (decoches par defaut) ; utilisable en saisie
///     faux ; etat « 0 » ;
///   - AJOUT LOT 2 (OPE_SAISIE_IMP_LOT2.cs:185-193, ImprimanteLot2.CreateImprimanteLot2, ImprimanteLot2.cs:276-283) : nom logique et
///     physique ; puis les trois types de papier d'office, les tags BAC_NORMAL, BAC_SECURISE et BAC_LRAR (_AjouterTag,
///     TagPostscript.CreateTagPostscript(« BAC_ » + type, nom, « », faux), :208-211) -- l'ajout n'envoie pas de types (:218-220) ;
///   - MODIFICATION : le nom est en lecture seule (ultNomImprimante.MetierReadOnly = Imprimante != null, LOT1.cs:110, LOT2.cs:121) ;
///     lot 1 : physique, differe, active ; lot 2 : physique et types de papier -- des types changes, la V2 supprime tous les tags
///     « bac_ » de l'imprimante puis cree un tag « BAC_ » + type par type de la liste separee par des virgules (:194-206) ; un type
///     saisi est mis en majuscules, son prefixe « BAC_ » retire, un doublon refuse (« Le type de papier '...' existe déjà. »,
///     _AjouterTypePapier, :148-155) ;
///   - SUPPRESSION : OPE_IMP_LOT1._Supprimer (OPE_IMP_LOT1.cs:200-231) et OPE_IMP_LOT2._Supprimer (OPE_IMP_LOT2.cs:168-212). La V2 fait
///     choisir une imprimante de REMPLACEMENT (SaisieBox non vide, autre que la supprimee : LOT1.cs:210-222, LOT2.cs:178-191), y renvoie
///     les appels a l'ancienne (GroupeImpression.RenommerImprimante, LOT1.cs:223, LOT2.cs:193 ; RigMetier\Edition\GroupeImpression.cs:
///     398-415 : GROUPE_IMPRESSION.GPIMP_NOM_IMPRIMANTE, UTILISATEUR.UTLST_IMPRIMANTE_DEFAUT_LOT1 et UTLST_IMPRIMANTE_DEFAUT,
///     LOT.LOT_NOM_IMPRIMANTE), puis : lot 1, l'imprimante (imprimante.Delete, LOT1.cs:224-226) ; lot 2, TOUTES ses etiquettes
///     TAG_POSTSCRIPT d'abord, types de papier et autres (TagPostscript.GetAllTagPostscriptByImprimante, sans filtre sur le tag,
///     TagPostscript.cs:47-50 ; tag.Delete, LOT2.cs:195-199), puis l'imprimante (LOT2.cs:201-209).
/// REFUS AJOUTES PAR LA V3 (nommes) : une imprimante deja portee par la table -- la V2 n'a pas de controle et l'insertion casse sur la
/// cle (PK_IMPRIMANTE_PS, PK_IMPRIMANTE_EDITION de RIG_DEV) ; une colonne d'un lot sur l'autre (types de papier en lot 1, differe ou
/// active en lot 2 : la saisie de la V2 n'a pas ces champs) ; la SUPPRESSION d'une imprimante encore appelee par un groupe
/// d'impression (v2.GROUPE_IMPRESSION.GPIMP_NOM_IMPRIMANTE) ou un lot (v2.LOT.LOT_NOM_IMPRIMANTE) -- la grille ne demande pas
/// d'imprimante de remplacement : le refus dit combien, rien n'est supprime ; une imprimante que rien n'appelle est supprimee comme
/// la V2 (le renvoi des appels n'y change rien).
/// NON REPRIS (nommes) : l'imprimante de remplacement de la suppression et le renvoi des appels (ci-dessus) ; les imprimantes par
/// defaut des agents (UTILISATEUR.UTLST_IMPRIMANTE_DEFAUT*, que RenommerImprimante renvoie aussi) ne sont ni controlees ni renvoyees :
/// la V3 les tient dans la preference « Imprimante » de soc.Preference (Base\migrations\SOC-013_preferences.sql:12-13), qu'un ecrivain
/// n'ecrit pas (EcrivainEcran.cs, point 3) ; la liste des imprimantes physiques proposees
/// (ImprimanteWindows.GetAllImprimantesWindows, base commune et serveur Windows) : la V3 prend le nom saisi sans le controler ; les
/// confirmations « Ajouter l'imprimante '...' dans le greffe ... ? » et « Supprimer l'imprimante lot N '...' ? » (LOT1.cs:207,
/// LOT2.cs:175 : des questions, pas des controles ; le geste vaut confirmation) ; les autres onglets (base commune,
/// LecteurImprimantesGreffe.cs).
/// TRACE : famille « reglage », « a cree » / « a modifie » / « a supprime ».
/// </summary>
internal sealed class EcrivainImprimantesGreffe : IEcrivainEcran
{
    public string Procedure => "PROC_IMP_WIN";
    public string Ecran => "Imprimantes du greffe";
    // fix-ok: mesure le 01/12/2026 -- PROC_IMP_WIN.gestes blocs 9-12 rendaient « sans-ecrivain » (« n'écrit pas encore le geste
    // Supprimer ») : Supprimer manquait a Gestes et aucun SupprimerAsync n'existait.
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    /// <summary>Les types de papier d'une imprimante lot 2 ajoutee (OPE_SAISIE_IMP_LOT2.cs:190-192).</summary>
    internal static readonly string[] TypesAjout = ["NORMAL", "SECURISE", "LRAR"];

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Ajouter => AjouterAsync(geste, ct),
        TypeGeste.Supprimer => SupprimerAsync(geste, ct),
        _ => ModifierAsync(geste, ct),
    };

    private static string? Cellule(GesteEnCours geste, string colonne) => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v.Trim() : null;

    private static string? Trop(string libelle, string valeur, int taille)
        => valeur.Length > taille ? $"« {libelle} » : {taille} caractères au plus ({valeur.Length} saisis)." : null;

    /// <summary>Les types de papier saisis (« normal, A3 ») : en majuscules, sans « BAC_ », dans l'ordre ; le doublon refuse.</summary>
    internal static (string[] Types, string? Refus) Types(string saisie)
    {
        var types = new List<string>();
        foreach (var brut in saisie.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var type = brut.ToUpperInvariant().Replace("BAC_", "", StringComparison.Ordinal);
            if (types.Contains(type)) return ([], $"Le type de papier '{type}' existe déjà.");
            types.Add(type);
        }
        return ([.. types], null);
    }

    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = Cellule(geste, ColNom) ?? "";
        var physique = Cellule(geste, ColPhysique) ?? "";
        var lot = Cellule(geste, ColLot) ?? "";
        if (nom.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(ColNom));
        if (physique.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(ColPhysique));
        if (lot.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(ColLot));
        if (lot is not (Lot1 or Lot2)) return IssueGeste.Refuser($"« {ColLot} » : {lot} n'est ni « {Lot1} » ni « {Lot2} ».");
        var lot1 = lot == Lot1;
        if ((Trop(ColNom, nom, lot1 ? 50 : 255) ?? Trop(ColPhysique, physique, lot1 ? 100 : 255)) is { } tropLong) return IssueGeste.Refuser(tropLong);
        if (!lot1 && (Cellule(geste, ColDifferee) is { Length: > 0 } || Cellule(geste, ColActive) is { Length: > 0 }))
            return IssueGeste.Refuser($"« {ColDifferee} » et « {ColActive} » ne valent que pour une imprimante {Lot1} : la saisie lot 2 de RIG v2 ne les a pas.");
        if (lot1 && Cellule(geste, ColTypes) is { Length: > 0 })
            return IssueGeste.Refuser($"« {ColTypes} » ne vaut que pour une imprimante {Lot2} : la saisie lot 1 de RIG v2 ne l'a pas.");
        if (await LireAsync((sql, p) => geste.LireAsync(sql, ct, p), $"{(lot1 ? "1" : "2")}:{nom}") is not null)
            return IssueGeste.Refuser($"L'imprimante {lot.ToLowerInvariant()} '{nom}' existe déjà dans le greffe.");

        Imprimante ajoutee;
        if (lot1)
        {
            ajoutee = new Imprimante(Lot1, nom, physique, Cellule(geste, ColDifferee) == "oui", Cellule(geste, ColActive) == "oui", "", false);
            await geste.EcrireAsync("""
                INSERT INTO v2.IMPRIMANTE_PS (R_IMPRIMANTE_VALEUR, R_IMPRIMANTE_LIBELLE_ECRAN, R_IMPRIMANTE_SYNONYME, R_IMPRIMANTE_ACTIVATION,
                    R_IMPRIMANTE_DIFFEREE, R_IMPRIMANTE_EMPLACEMENT_IMP, R_IMPRIMANTE_UTILISABLE_SAISIE, R_IMPRIMANTE_ETAT, R_IMPRIMANTE_CONFIG_TYPE)
                VALUES (@nom, @nom, @nom, @active, @differee, @physique, 0, '0', 0)
                """, ct, new SqlParameter("@nom", nom), new SqlParameter("@active", ajoutee.Active), new SqlParameter("@differee", ajoutee.Differee),
                new SqlParameter("@physique", physique));
        }
        else
        {
            ajoutee = new Imprimante(Lot2, nom, physique, false, true, string.Join(", ", TypesAjout.Order(StringComparer.Ordinal)), false);
            await geste.EcrireAsync("INSERT INTO v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE, IMPED_NOM_PHYSIQUE, IMPED_ONLY_AMITEL) VALUES (@nom, @physique, 0)", ct,
                new SqlParameter("@nom", nom), new SqlParameter("@physique", physique));
            foreach (var type in TypesAjout) await AjouterTagAsync(geste, nom, type, ct);
        }
        return IssueGeste.Ecrit($"Imprimante {lot.ToLowerInvariant()} '{nom}' ajoutée dans le greffe, redirigée vers {physique}" +
                                (lot1 ? "." : $", types de papier {string.Join(", ", TypesAjout)}."),
            [ajoutee.Id], new TraceGeste("reglage", $"l'imprimante {lot.ToLowerInvariant()} {nom}", ajoutee.Id, "a cree", null, ajoutee));
    }

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (await LireAsync((sql, p) => geste.LireAsync(sql, ct, p), id) is not { } avant)
            return IssueGeste.Refuser($"Imprimante introuvable dans la base du greffe ({id}).");
        var lot1 = avant.Lot == Lot1;
        if (Cellule(geste, ColNom) is { } nom && nom != avant.Nom)
            return IssueGeste.Refuser($"Le nom d'une imprimante enregistrée ne se change pas : RIG v2 le met en lecture seule. Ajoutez '{nom}' puis supprimez '{avant.Nom}' dans RIG v2.");
        if (Cellule(geste, ColLot) is { } lot && lot != avant.Lot)
            return IssueGeste.Refuser($"Une imprimante ne change pas de lot : le lot 1 et le lot 2 sont deux tables de RIG v2 (IMPRIMANTE_PS, IMPRIMANTE_EDITION).");
        if (!lot1 && (Cellule(geste, ColDifferee) is not null || Cellule(geste, ColActive) is not null))
            return IssueGeste.Refuser($"« {ColDifferee} » et « {ColActive} » ne valent que pour une imprimante {Lot1} : la saisie lot 2 de RIG v2 ne les a pas.");
        if (lot1 && Cellule(geste, ColTypes) is not null)
            return IssueGeste.Refuser($"« {ColTypes} » ne vaut que pour une imprimante {Lot2} : la saisie lot 1 de RIG v2 ne l'a pas.");
        var physique = Cellule(geste, ColPhysique) ?? avant.Physique;
        if (physique.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(ColPhysique));
        if (Trop(ColPhysique, physique, lot1 ? 100 : 255) is { } tropLong) return IssueGeste.Refuser(tropLong);
        string[]? types = null;
        if (!lot1 && Cellule(geste, ColTypes) is { } saisis)
        {
            var (lus, refus) = Types(saisis);
            if (refus is not null) return IssueGeste.Refuser(refus);
            types = lus;
        }
        var apres = avant with
        {
            Physique = physique,
            Differee = lot1 && Cellule(geste, ColDifferee) is { } d ? d == "oui" : avant.Differee,
            Active = lot1 && Cellule(geste, ColActive) is { } a ? a == "oui" : avant.Active,
            TypesPapier = types is null ? avant.TypesPapier : string.Join(", ", types.Order(StringComparer.Ordinal)),
        };
        if (apres == avant) return IssueGeste.Refuser("Rien à enregistrer : aucune valeur ne change.");

        if (lot1)
            await geste.EcrireAsync("""
                UPDATE v2.IMPRIMANTE_PS SET R_IMPRIMANTE_EMPLACEMENT_IMP = @physique, R_IMPRIMANTE_DIFFEREE = @differee, R_IMPRIMANTE_ACTIVATION = @active
                WHERE R_IMPRIMANTE_VALEUR = @nom
                """, ct, new SqlParameter("@physique", apres.Physique), new SqlParameter("@differee", apres.Differee),
                new SqlParameter("@active", apres.Active), new SqlParameter("@nom", avant.Nom));
        else
        {
            await geste.EcrireAsync("UPDATE v2.IMPRIMANTE_EDITION SET IMPED_NOM_PHYSIQUE = @physique WHERE IMPED_NOM_LOGIQUE = @nom", ct,
                new SqlParameter("@physique", apres.Physique), new SqlParameter("@nom", avant.Nom));
            if (types is not null && apres.TypesPapier != avant.TypesPapier)
            {
                // Tous les tags « bac_ » de l'imprimante, puis un par type (OPE_SAISIE_IMP_LOT2.cs:194-206) ; les autres tags restent.
                await geste.EcrireAsync("DELETE FROM v2.TAG_POSTSCRIPT WHERE TAGPS_NOM_IMPRIMANTE = @nom AND TAGPS_NOM_TAG LIKE 'BAC[_]%'", ct,
                    new SqlParameter("@nom", avant.Nom));
                foreach (var type in types) await AjouterTagAsync(geste, avant.Nom, type, ct);
            }
        }
        return IssueGeste.Ecrit($"Imprimante {avant.Lot.ToLowerInvariant()} '{avant.Nom}' enregistrée dans le greffe.", [avant.Id],
            new TraceGeste("reglage", $"l'imprimante {avant.Lot.ToLowerInvariant()} {avant.Nom}", avant.Id, "a modifie", avant, apres));
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (await LireAsync((sql, p) => geste.LireAsync(sql, ct, p), id) is not { } i)
            return IssueGeste.Refuser($"Imprimante introuvable dans la base du greffe ({id}).");
        var lot = i.Lot.ToLowerInvariant();
        // Les appels que la V2 renvoie vers l'imprimante de remplacement (GroupeImpression.cs:403-413) : la grille n'en demande pas.
        var groupes = await AppelsAsync(geste, "SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION WHERE GPIMP_NOM_IMPRIMANTE = @nom", i.Nom, ct);
        var lots = await AppelsAsync(geste, "SELECT COUNT(*) FROM v2.LOT WHERE LOT_NOM_IMPRIMANTE = @nom", i.Nom, ct);
        if (groupes + lots > 0)
            return IssueGeste.Refuser($"L'imprimante {lot} '{i.Nom}' est encore appelée par {groupes} groupe(s) d'impression et {lots} lot(s) : " +
                                      "RIG v2 renvoie ces appels vers une imprimante de remplacement avant de la supprimer, ce que la grille ne demande pas. Rien n'est supprimé.");

        var message = $"Imprimante {lot} '{i.Nom}' supprimée du greffe.";
        if (i.Lot == Lot1)
            await geste.EcrireAsync("DELETE FROM v2.IMPRIMANTE_PS WHERE R_IMPRIMANTE_VALEUR = @nom", ct, new SqlParameter("@nom", i.Nom));
        else
        {
            // Toutes ses etiquettes, pas seulement les « BAC_ » (OPE_IMP_LOT2.cs:195-199), puis l'imprimante (:201-209).
            var etiquettes = await geste.EcrireAsync("DELETE FROM v2.TAG_POSTSCRIPT WHERE TAGPS_NOM_IMPRIMANTE = @nom", ct, new SqlParameter("@nom", i.Nom));
            await geste.EcrireAsync("DELETE FROM v2.IMPRIMANTE_EDITION WHERE IMPED_NOM_LOGIQUE = @nom", ct, new SqlParameter("@nom", i.Nom));
            message = $"Imprimante {lot} '{i.Nom}' supprimée du greffe, avec ses {etiquettes} étiquette(s) PostScript.";
        }
        return IssueGeste.Ecrit(message, [i.Id], new TraceGeste("reglage", $"l'imprimante {lot} {i.Nom}", i.Id, "a supprime", i, null));
    }

    /// <summary>Le nombre de lignes qui appellent l'imprimante <paramref name="nom"/> (un « SELECT COUNT(*) ... = @nom »).</summary>
    private static async Task<int> AppelsAsync(GesteEnCours geste, string sql, string nom, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@nom", nom));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
    }

    /// <summary>TagPostscript.CreateTagPostscript(« BAC_ » + type, imprimante, « », faux) puis Save (TagPostscript.cs:36-45, :68-88).</summary>
    private static Task<int> AjouterTagAsync(GesteEnCours geste, string imprimante, string type, CancellationToken ct)
        => geste.EcrireAsync("""
            INSERT INTO v2.TAG_POSTSCRIPT (TAGPS_NOM_TAG, TAGPS_NOM_IMPRIMANTE, TAGPS_CHAINE_POSTSCRIPT, TAGPS_BAC_MANUEL) VALUES (@tag, @imprimante, '', 0)
            """, ct, new SqlParameter("@tag", "BAC_" + type), new SqlParameter("@imprimante", imprimante));
}
