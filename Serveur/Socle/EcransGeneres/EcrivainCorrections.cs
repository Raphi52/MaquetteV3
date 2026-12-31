using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurCorrections;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE GESTE DE « CORRIGER OU RATTACHER » (PROC_XLIENPC ; lot 10 du plan-30d57fd7, 31/12/2026). Une seule marche pour les quatre sortes d'objets : droit du processus de RIG v2, motif, écriture,
/// une demande validée au code de RIG v2, et l'ancienne valeur au journal.
///
/// SOURCES : PROC_XLIEN (OPE_XLIENPC_INSTANCE.cs:60-66, Instance.Sauve ; PROC_XLIENPC.cs:46-60, la prévention d'abord) ; ULT_9CSDA.cls (Postvalidation) ; ULT_VERXNUM.cls ; XXEXE et XPARAPH du
/// moteur VB6 (MODELE_PROCESSUS de RIG_DEV).
/// NON REPRIS : le détachement des éditions déjà en lot du dépôt déplacé (INFDS_ID_TRTED, ULT_9CSDA.cls) : la V3 garde le lot où elles sont parties ; les états d'un paraphe, qui ont tous la même
/// valeur depuis 2014 (26 428 paraphes de RIG_DEV).
/// </summary>
internal sealed class EcrivainCorrections : IEcrivainEcran
{
    public string Procedure => "PROC_XLIENPC";
    public string Ecran => "Corriger ou rattacher";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Confirmer];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var ligne]) return IssueGeste.Refuser("Une correction se fait une par une : choisissez une seule ligne.");
        var motif = Saisi(geste, ChampMotif) ?? "";
        if (motif.Length == 0) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampMotif, "Dites pourquoi vous corrigez : le motif reste au journal."));
        if (ligne.StartsWith(Numero, StringComparison.Ordinal)) return await LibererAsync(geste, ligne, motif, ct);
        if (ligne.Length <= 3 || !int.TryParse(ligne[3..], NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return IssueGeste.Refuser("Cet objet n'est pas à la liste.");
        return ligne[..3] switch
        {
            Lien => await LierAsync(geste, id, motif, ct),
            Depot => await DeplacerAsync(geste, id, motif, ct),
            Paraphe => await CorrigerParapheAsync(geste, id, motif, ct),
            _ => IssueGeste.Refuser("Cet objet n'est pas à la liste."),
        };
    }

    private static string? Saisi(GesteEnCours geste, string champ) => geste.Valeur(Section, champ)?.Trim();
    private static SuppressionEnCascade.Lire Lecture(GesteEnCours geste, CancellationToken ct) => (sql, p) => geste.LireAsync(sql, ct, p);
    private static async Task<IssueGeste?> DroitAsync(GesteEnCours geste, string processus, CancellationToken ct)
        => await EditionsEtatsV2.ProcessusAutoriseAsync(geste, processus, ct) ? null : IssueGeste.Refuser(EditionsEtatsV2.NonAutorise(processus));
    private static Task<int> AffaireAsync(GesteEnCours geste, CancellationToken ct) => geste.InsererAsync("rcs.Affaire", "Id", new Dictionary<string, object?> { ["CreeLe"] = geste.Maintenant }, ct);
    private static string Cle(int id) => id.ToString(CultureInfo.InvariantCulture);

    // ---- XLIENPC, XLIENPR : le lien d'une affaire

    private static async Task<IssueGeste> LierAsync(GesteEnCours geste, int id, string motif, CancellationToken ct)
    {
        var lire = Lecture(geste, ct);
        if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Affaire", DemandesRcs.Instance, Cle(id), ct) is { } verrou) return IssueGeste.Refuser(verrou);
        if (await LecteurCorrections.AffaireAsync(lire, id, ct) is not { } a) return IssueGeste.Refuser("Cette affaire n'existe plus : la liste a changé.");
        var vise = (Saisi(geste, ChampLien) ?? a.Lien).Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        if (vise == a.Lien) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampLien, a.Lien.Length > 0 ? $"L'affaire est déjà liée à {a.Lien} : videz le champ pour retirer le lien, ou donnez un autre numéro." : "Choisissez la procédure ou la prévention de cette affaire."));
        var cibles = new List<(int Id, bool Prevention, string Nom)>();
        if (vise.Length > 0)
        {
            await using var r = await lire("""
                SELECT Id, 0 AS Prevention, NomAffaire FROM pcol.ProcedureCollective WHERE NumeroProcedure = @n UNION ALL SELECT Id, 1, NomAffaire FROM pcol.Prevention WHERE NumeroPrevention = @n
                """, new SqlParameter("@n", vise));
            while (await r.ReadAsync(ct)) cibles.Add((r.GetInt32(0), r.GetInt32(1) == 1, FormeLigne.Texte(r, "NomAffaire")));
            if (cibles.Count != 1) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampLien, cibles.Count == 0 ? $"Aucune procédure ni prévention ne porte le numéro {vise}." : $"Plusieurs procédures portent le numéro {vise}."));
        }
        var prevention = vise.Length > 0 ? cibles[0].Prevention : a.Prevention.Length > 0;
        if (vise.Length > 0 && (prevention ? a.Procedure : a.Prevention) is { Length: > 0 } autre)
            return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampLien, $"L'affaire est liée à la {(prevention ? "procédure" : "prévention")} {autre} : retirez d'abord ce lien (champ vide), puis posez le nouveau."));
        var processus = prevention ? "XLIENPR" : "XLIENPC";
        if (await DroitAsync(geste, processus, ct) is { } interdit) return interdit;
        geste.Calculer(vise.Length > 0 ? $"L'affaire {a.Role} sera liée à la {(prevention ? "prévention" : "procédure")} {vise} ({cibles[0].Nom})." : $"L'affaire {a.Role} ne sera plus liée à {a.Lien}.");
        await SauvegardeInstanceV2.SauverAsync(geste, id, [$"{(prevention ? "IdPrevention" : "IdProcedure")} = @lien"], [new SqlParameter("@lien", System.Data.SqlDbType.Int) { Value = vise.Length > 0 ? cibles[0].Id : DBNull.Value }], ct);
        var (demande, refus) = await SauvegardeInstanceV2.EcrireDemandeAsync(geste, processus, a.IdAffaire, a.Nom.Length > 0 ? a.Nom : null, a.Role, $"{a.Role} {a.Repertoire}".Trim(), [(DemandesRcs.Instance, id)], ct);
        if (demande is null) return IssueGeste.Refuser(refus!);
        return IssueGeste.Ecrit($"L'affaire {a.Role} {(vise.Length > 0 ? $"est liée à la {(prevention ? "prévention" : "procédure")} {vise}" : $"n'est plus liée à {a.Lien}")} ; demande {demande.Numero} validée.", [Cle(demande.Id)],
            new TraceGeste("affaire", $"l'affaire {a.Role}", Cle(id), "a modifie", new { Procedure = a.Procedure, Prevention = a.Prevention }, new { Lien = vise, Motif = motif, Demande = demande.Numero }));
    }

    // ---- CSDA, XXEXE : un dépôt et sa société, son exercice

    private static async Task<IssueGeste> DeplacerAsync(GesteEnCours geste, int id, string motif, CancellationToken ct)
    {
        var lire = Lecture(geste, ct);
        if (await DepotAsync(lire, id, ct) is not { } d) return IssueGeste.Refuser("Ce dépôt n'existe plus : la liste a changé.");
        var vise = (Saisi(geste, ChampDossier) ?? d.Gestion).Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        var exercices = await ExercicesAsync(lire, d.IdDossier, ct);
        var actuel = exercices.FirstOrDefault(x => x.Id == d.IdExercice).Nom ?? "";
        var exercice = Saisi(geste, ChampExercice) is { Length: > 0 } e && d.IdExercice is not null ? e : actuel;
        if (vise.Length == 0) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampDossier, "Un dépôt a toujours un dossier : donnez son numéro de gestion."));
        if (vise == d.Gestion && exercice == actuel) return IssueGeste.Refuser(IssueGeste.Champ(Section, d.IdExercice is null ? ChampDossier : ChampExercice, "Rien n'est changé : donnez le bon dossier, ou choisissez le bon exercice."));
        if (vise != d.Gestion && exercice != actuel) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampExercice, "Changez d'abord le dossier : l'exercice suit le dépôt. Vous choisirez l'exercice ensuite."));

        if (vise == d.Gestion)
        {
            if (await DroitAsync(geste, "XXEXE", ct) is { } non) return non;
            if (exercices.FirstOrDefault(x => x.Nom == exercice) is not { Id: > 0 } bon) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampExercice, $"Le dossier {d.Gestion} n'a pas d'exercice clos le {exercice}."));
            geste.Calculer($"Le dépôt {d.Numero} passera de l'exercice clos le {actuel} à celui clos le {exercice}.");
            await geste.EcrireAsync("UPDATE rcs.Depot SET IdExercice = @x WHERE Id = @id", ct, new SqlParameter("@x", bon.Id), new SqlParameter("@id", id));
            var (faite, refusExercice) = await SauvegardeInstanceV2.EcrireDemandeAsync(geste, "XXEXE", await AffaireAsync(geste, ct), "", d.Gestion, "", [(DemandesRcs.Dossier, d.IdDossier)], ct);
            if (faite is null) return IssueGeste.Refuser(refusExercice!);
            return IssueGeste.Ecrit($"Le dépôt {d.Numero} est sur l'exercice clos le {exercice} ; demande {faite.Numero} validée.", [Cle(faite.Id)],
                new TraceGeste("dossier", $"le dépôt {d.Numero}", Cle(id), "a modifie", new { Exercice = actuel, d.IdExercice }, new { Exercice = exercice, IdExercice = bon.Id, Motif = motif, Demande = faite.Numero }));
        }

        if (await DroitAsync(geste, "CSDA", ct) is { } interdit) return interdit;
        int cible;
        string nom;
        await using (var r = await lire("SELECT s.Id, ISNULL(n.Denomination, CONCAT(n.Patronyme, N' ', n.Prenom)) AS Nom FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS n ON n.Id = s.IdIdentite WHERE s.NumeroGestion = @n", new SqlParameter("@n", vise)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampDossier, $"Aucun dossier ne porte le numéro de gestion {vise}."));
            (cible, nom) = (r.GetInt32(0), FormeLigne.Texte(r, "Nom"));
        }
        geste.Calculer($"Le dépôt {d.Numero} passera du dossier {d.Gestion} au dossier {vise} ({nom}){(d.IdExercice is null ? "" : ", avec son exercice")}. Ses {d.Actes} pièces repartiront à l'INPI.");
        await geste.EcrireAsync("UPDATE rcs.Action SET IdDossier = @s WHERE Id = @a", ct, new SqlParameter("@s", cible), new SqlParameter("@a", d.IdAction));
        if (d.IdExercice is { } suivi) await geste.EcrireAsync("UPDATE rcs.Exercice SET IdDossier = @s WHERE Id = @x", ct, new SqlParameter("@s", cible), new SqlParameter("@x", suivi));
        await geste.EcrireAsync("UPDATE rcs.ActeDepose SET EtatInpi = '1', EtatInpiDonnees = '1' WHERE IdDepot = @id", ct, new SqlParameter("@id", id));
        var (demande, refus) = await SauvegardeInstanceV2.EcrireDemandeAsync(geste, "CSDA", await AffaireAsync(geste, ct), $"dépôt n° {d.Numero} déplacé du dossier {d.Gestion} vers le dossier {vise}", d.Gestion, $"-{d.Numero}",
            [(DemandesRcs.Dossier, cible), (DemandesRcs.Action, d.IdAction)], ct);
        if (demande is null) return IssueGeste.Refuser(refus!);
        return IssueGeste.Ecrit($"Le dépôt {d.Numero} est au dossier {vise} ({nom}) ; demande {demande.Numero} validée.", [Cle(demande.Id)],
            new TraceGeste("dossier", $"le dépôt {d.Numero}", Cle(id), "a modifie", new { Dossier = d.Gestion, d.IdDossier, Exercice = actuel }, new { Dossier = vise, IdDossier = cible, Motif = motif, Demande = demande.Numero }));
    }

    // ---- XPARAPH : un paraphe

    private static readonly (string Champ, string Lu, string Colonne, int Taille)[] _paraphe =
    [
        (ChampLivre, "Livre", "PRPH_LIBELLE", 128), (ChampPages, "Pages", "PRPH_NOMBRES_PAGES", 4), (ChampPremier, "Premier", "PRPH_NUMRO_PREMIERE", 4), (ChampDernier, "Dernier", "PRPH_NUMERO_DERNIERE", 4),
        (ChampJour, "Jour", "PRPH_DATE_PARAPHE", 0), (ChampAuteur, "Auteur", "PRPH_AUTEUR_PARAPHE", 50), (ChampDesignation, "Designation", "PRPH_DESIGNATION", 512),
    ];

    private static async Task<IssueGeste> CorrigerParapheAsync(GesteEnCours geste, int id, string motif, CancellationToken ct)
    {
        if (await DroitAsync(geste, "XPARAPH", ct) is { } interdit) return interdit;
        var supprimer = DemandeInscriptionV2.Coche(geste.Valeur(Section, ChampSupprimer));
        var (avant, apres, erreurs) = (new Dictionary<string, string>(), new Dictionary<string, string>(), new List<ChampEnErreur>());
        var (affectations, parametres) = (new List<string>(), new List<SqlParameter> { new("@id", id) });
        string numero;
        int? idDemande;
        DateTime? jour;
        await using (var r = await geste.LireAsync(LectureParaphe, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Ce paraphe n'existe plus : la liste a changé.");
            (numero, idDemande, jour) = (FormeLigne.Texte(r, "Numero"), r["IdDemande"] as int?, FormeLigne.DateDe(r, "Jour"));
            foreach (var (champ, lu, colonne, taille) in _paraphe)
            {
                var ancienne = colonne == "PRPH_DATE_PARAPHE" ? FormeLigne.DateFiche(jour) : FormeLigne.Texte(r, lu);
                var neuve = Saisi(geste, champ) ?? ancienne;
                if (supprimer) { avant[champ] = ancienne; continue; }
                if (neuve == ancienne) continue;
                object valeur = neuve.Length == 0 ? DBNull.Value : neuve;
                if (colonne == "PRPH_DATE_PARAPHE")
                {
                    if (!DateTime.TryParse(neuve, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var date)) { erreurs.Add(IssueGeste.Champ(Section, champ, "Donnez une date.")); continue; }
                    valeur = date;
                }
                else if (neuve.Length > taille) erreurs.Add(IssueGeste.Champ(Section, champ, $"{neuve.Length} caractères, {taille} au plus."));
                else if (taille == 4 && !neuve.All(char.IsAsciiDigit)) erreurs.Add(IssueGeste.Champ(Section, champ, "Un nombre de quatre chiffres au plus."));
                (avant[champ], apres[champ]) = (ancienne, neuve);
                affectations.Add($"{colonne} = @p{affectations.Count}");
                parametres.Add(new SqlParameter($"@p{affectations.Count - 1}", valeur));
            }
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (!supprimer && affectations.Count == 0) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampLivre, "Rien n'est changé : corrigez au moins un champ, ou cochez « Supprimer ce paraphe »."));
        var suite = "";
        if (supprimer)
        {
            geste.Calculer($"Le paraphe {numero} sera supprimé. Sa facture reste.");
            await geste.EcrireAsync("DELETE FROM v2.PARAPHE WHERE PRPH_ID_PRPH = @id", ct, new SqlParameter("@id", id));
            if (numero.Length > 0 && DemandeInscriptionV2.Coche(geste.Valeur(Section, ChampLiberer)))
                suite = $" ; {await RendreAsync(geste, "PARA", numero, $"XPARAPH: suppression paraphe {numero}", jour?.Year ?? 0, ct)}";
        }
        else await geste.EcrireAsync($"UPDATE v2.PARAPHE SET {string.Join(", ", affectations)} WHERE PRPH_ID_PRPH = @id", ct, [.. parametres]);
        var (demande, refus) = await SauvegardeInstanceV2.EcrireDemandeAsync(geste, "XPARAPH", await AffaireAsync(geste, ct), "", "", "", [], ct);
        if (demande is null) return IssueGeste.Refuser(refus!);
        return IssueGeste.Ecrit($"Le paraphe {numero} est {(supprimer ? "supprimé" : "corrigé")}{suite} ; demande {demande.Numero} validée.", [Cle(demande.Id)],
            new TraceGeste("demande", $"le paraphe {numero}", Cle(idDemande ?? demande.Id), supprimer ? "a supprime" : "a modifie", avant, new { Valeurs = apres, Motif = motif, Demande = demande.Numero }));
    }

    // ---- XNUMERO : un numéro rendu à sa série

    private static async Task<IssueGeste> LibererAsync(GesteEnCours geste, string ligne, string motif, CancellationToken ct)
    {
        if (await DroitAsync(geste, "XNUMERO", ct) is { } interdit) return interdit;
        var numeros = await NumerosAsync(Lecture(geste, ct), ligne[(ligne.IndexOf(':', StringComparison.Ordinal) + 1)..], ct);
        if (numeros.FirstOrDefault(n => ligne == $"{Numero}{n.Serie}:{n.Numero}") is not { Serie: not null } n) return IssueGeste.Refuser("Ce numéro n'a la forme d'aucune série qui se libère.");
        if (n.Porteur is not null) return IssueGeste.Refuser($"Le numéro {n.Numero} est encore utilisé{(n.Porteur.Length > 0 ? $" par le dossier {n.Porteur}" : "")} : il ne se libère pas.");
        geste.Calculer($"Le numéro {n.Numero} ({n.Nom}) sera redonné à la prochaine saisie de sa série.");
        var rendu = await geste.RestituerNumeroAsync(new DemandeRestitution(n.Serie, n.Numero, $"XNUMERO: {motif}", AnneeDe(n.Numero)), ct);
        if (rendu.Code < 0 || rendu.Issue != IssuesRestitution.Rendu)
            return IssueGeste.Refuser(rendu.Issue == IssuesRestitution.DejaRendu ? $"Le numéro {n.Numero} est déjà libre." : rendu.Issue == IssuesRestitution.JamaisDonne ? $"Le numéro {n.Numero} n'a jamais été donné." : rendu.Message ?? $"Le numéro {n.Numero} ne se libère pas.");
        var (demande, refus) = await SauvegardeInstanceV2.EcrireDemandeAsync(geste, "XNUMERO", await AffaireAsync(geste, ct), n.Numero, "", "", [], ct);
        if (demande is null) return IssueGeste.Refuser(refus!);
        return IssueGeste.Ecrit($"Le numéro {n.Numero} est libéré ; demande {demande.Numero} validée.", [Cle(demande.Id)],
            new TraceGeste("demande", $"le numéro {n.Numero}", Cle(demande.Id), "a modifie", new { Etat = "donné" }, new { Etat = "libre", Serie = n.Serie, Motif = motif, Demande = demande.Numero }));
    }

    /// <summary>Rend un numéro et dit ce qu'il devient ; un refus de la série n'annule pas le geste, comme dans RIG v2.</summary>
    internal static async Task<string> RendreAsync(GesteEnCours geste, string serie, string numero, string explication, int annee, CancellationToken ct)
    {
        var rendu = await geste.RestituerNumeroAsync(new DemandeRestitution(serie, numero, explication, annee), ct);
        return $"{numero} {(rendu.Code < 0 ? "gardé : sa série ne l'a pas repris" : rendu.Issue switch { IssuesRestitution.Rendu => "libéré", IssuesRestitution.DejaRendu => "déjà libre", IssuesRestitution.JamaisDonne => "gardé : sa série ne l'a pas donné", _ => "perdu : ce greffe ne redonne pas ceux de cette série" })}";
    }
}
