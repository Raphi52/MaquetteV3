using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Demandes;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.DepotCorrigeV2;
using EF = RigV3.Serveur.Socle.EcransGeneres.EcrivainCorrectionFormalite;
using FC = RigV3.Serveur.Socle.EcransGeneres.FormaliteCorrigeeV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

internal sealed class EcrivainCorrectionDepotActes() : EcrivainCorrectionDepot(Actes);

internal sealed class EcrivainCorrectionDepotComptes() : EcrivainCorrectionDepot(DepotCorrigeV2.Comptes);

/// <summary>
/// « Correction d'un dépôt d'actes » (PROC_XDAS) et « Correction d'un dépôt de comptes » (PROC_XDCA) : « Enregistrer » ecrit le depot corrige et sa demande XDAS ou XDCA validee, comme
/// les processus VB6 de RIG v2. Champs et colonnes : DepotCorrigeV2.cs ; liste et fiche : LecteurCorrectionDepot.cs ; la saisie se controle par le mecanisme de « Correction d'une formalité »
/// (EcrivainCorrectionFormalite.cs : ValeurAsync, GrilleAsync, EcrireGrilleAsync). Lot 4 du plan-30d57fd7, 28/12/2026.
///
/// REGLES (Source\VB6\Bin Ult de la version 2026.6.5, l'ordre des etapes lu dans RIG_DEV). Un champ que l'ecran n'envoie pas, ou envoie tel que lu, ne change pas.
///   LES ACTES (XRACT) : un ordre n'est ni 0 ni en double ; un acte parti a l'INPI ne se retire pas (ULT_K1_SUPPACT.cls) ; un acte retire est garde (ACTE_DEPOSE_HISTO -> soc.LigneSupprimee) ;
///     un acte ajoute n'a pas encore d'etat INPI (ULT_ETATINPI2.cls).
///   « Non transmis à l'INPI » (ULT_R0ENVINPI.cls) entraine l'etat INPI des actes, refuse si l'un est parti, impose pour une liasse INPI.
///   LES CASES D'UN DEPOT DE COMPTES (ULT_XDCACONF01.cs) : une seule des trois ; elle ajoute la piece qui lui manque, ou la retire. UN DEPOT DE COMPTES A SON BILAN (VPIECEBILA).
///   LES DATES (DTDEPOT) : cloture avant assemblee, assemblee avant depot.
///   APRES (7CTRACTE) : un acte change ou retire, tous les actes du depot repartent a Infogreffe ; (9INPIFLAG) tous numerises, ils partent a l'INPI, sinon ceux qui ne le sont pas l'attendent ;
///     (AUTORETNUM) une cloture changee, la saisie du bilan est a refaire ; (CHGTCONFID) une confidentialite changee, les documents du depot sont a refaire.
///   LA DEMANDE : sans nom, « LES_NUMEROS » = numero de formalite, tiret, numero de depot ; ses documents sont TOUS dans la file, la case de l'ecran ne regle que l'impression.
/// L'ANCIENNE VALEUR : RIG v2 ne garde que l'acte retire et les confidentialites ; la V3 garde chaque valeur d'avant au journal des gestes.
/// NON REPRIS (dit par le message) : l'annonce BODACC qu'un evenement de fusion ou d'apport ajoute demande (1 correction sur 484 depuis 2025) -- « Correction d'une formalité » la porte.
/// </summary>
internal abstract class EcrivainCorrectionDepot(Variante v) : IEcrivainEcran
{
    public string Procedure => v.Procedure;
    public string Ecran => v.Ecran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    private const string TActe = "rcs.ActeDepose";
    private static readonly string[] _evenementsAnnonces = ["PFUS", "APAF", "PSCIS", "PFUTR", "PTRAT"];
    private static readonly string[] _pieceBeneficiaires = ["BEN", "BENM", "BENH"];

    private static bool Oui(string? texte) => texte?.Trim() is "oui" or "true" or "1";
    private static string T(object? valeur) => Convert.ToString(valeur, CultureInfo.InvariantCulture)?.Trim() ?? "";
    private static int Entier(object? valeur) => Convert.ToInt32(valeur ?? 0, CultureInfo.InvariantCulture);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var idTexte] || !int.TryParse(idTexte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser("Ouvrez un dépôt à la fois : rien n'est enregistré.");
        if (await DepotCorrigeV2.LireAsync(geste.Base, geste.Transaction, v, id, ct) is not { } f)
            return IssueGeste.Refuser("Ce dépôt n'existe pas, ou plus, dans la base du greffe : rien n'est enregistré.");
        var erreurs = new List<ChampEnErreur>();
        void Refuser(string section, string champ, string message) => erreurs.Add(IssueGeste.Champ(section, champ, message));

        // 1. LES CHAMPS CHANGES.
        var sets = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal);
        var (avant, apres) = (new Dictionary<string, string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal));
        foreach (var c in v.Champs)
        {
            if (c.Lecture || !f.Tables.ContainsKey(c.Table) || geste.Valeur(c.Section, c.Libelle) is not { } saisi) continue;
            var (lu, texte) = (FC.Forme(c.Genre, f.Valeur(c.Table, c.Colonne)), saisi.Trim().ReplaceLineEndings("\n"));
            if (c.Genre == FC.Genre.Case) texte = Oui(texte) ? "oui" : "";
            if (texte == lu) continue;
            var (valeur, erreur) = await EF.ValeurAsync(geste, c.Genre, await EF.LongueurAsync(geste, c.Table, c.Colonne, ct), c.Liste, c.Requis, c.Libelle, texte, ct);
            if (erreur is not null) { Refuser(c.Section, c.Libelle, erreur); continue; }
            (sets.TryGetValue(c.Table, out var s) ? s : sets[c.Table] = new(StringComparer.Ordinal))[c.Colonne] = valeur;
            (avant[$"{c.Section} › {c.Libelle}"], apres[$"{c.Section} › {c.Libelle}"]) = (lu, texte);
        }
        object? Voulu(string table, string colonne) => sets.TryGetValue(table, out var s) && s.TryGetValue(colonne, out var neuf) ? neuf : f.Valeur(table, colonne);
        bool Change(string table, string colonne) => sets.TryGetValue(table, out var s) && s.ContainsKey(colonne);
        var evenements = v.Comptes ? null : await EF.GrilleAsync(geste, "rcs.EvenementRegistre", FC.Evenements, FC.ListeEvenements, FC.ColonnesEvenements, f.Evenements, "Id", erreurs, ct);
        var actes = await EF.GrilleAsync(geste, TActe, SectionActes, ListeActes, ColonnesActes, f.Pieces, "Id", erreurs, ct);
        if (evenements is not null) (avant[FC.Evenements], apres[FC.Evenements]) = (FC.Grille(f.Evenements, "Id", FC.ColonnesEvenements), geste.Valeur(FC.Evenements, FC.ListeEvenements)!);
        if (actes is not null) (avant[SectionActes], apres[SectionActes]) = (FC.Grille(f.Pieces, "Id", ColonnesActes), geste.Valeur(SectionActes, ListeActes)!);

        // 2. LES CONTROLES DE RIG v2.
        var retires = actes is null ? [] : f.Pieces.Where(p => actes.All(a => a.Id != Entier(p["Id"]))).ToList();
        foreach (var o in (actes ?? []).Where(a => a.Valeurs.ContainsKey("Ordre")).GroupBy(a => Entier(a.Valeurs["Ordre"])))
            if (o.Key == 0) Refuser(SectionActes, ListeActes, "Numéro d'ordre 0 non autorisé. Veuillez saisir un autre numéro.");
            else if (o.Count() > 1) Refuser(SectionActes, ListeActes, $"Numéro d'ordre {o.Key} en doublon. Veuillez saisir un autre numéro.");
        if (retires.Any(p => Partie(p["EtatInpi"]))) Refuser(SectionActes, ListeActes, "Impossible de supprimer cet acte car il a été envoyé à l'INPI.");
        if (Change(FC.TDepot, "EstEnvoyeInpi"))
        {
            if (f.CentreFormalites == "J") { if (Voulu(FC.TDepot, "EstEnvoyeInpi") is not true) Refuser(SectionDepot, NonTransmis, "Un dépôt reçu de l'INPI ne lui est pas transmis : la case reste cochée."); }
            else if (f.Pieces.Any(p => Partie(p["EtatInpi"]) || Partie(p["EtatInpiDonnees"])))
                Refuser(SectionDepot, NonTransmis, "État incompatible : des documents sont en cours de transmission, ou déjà transmis à l'INPI.");
        }
        var pieces = (actes?.Select(a => T(a.Valeurs.GetValueOrDefault("TypeActe"))) ?? f.Pieces.Select(p => T(p["TypeActe"]))).ToList();
        var cases = v.Comptes && new[] { "EstConfidentiel", "EstResultatConfidentiel", "EstPresentationSimplifiee" }.Any(c => Change(FC.TDepot, c));
        if (v.Comptes) ControlerComptes();
        void ControlerComptes()
        {
            bool Case(string colonne) => Voulu(FC.TDepot, colonne) is true;
            if (cases && new[] { Case("EstConfidentiel"), Case("EstResultatConfidentiel"), Case("EstPresentationSimplifiee") }.Count(x => x) > 1)
                Refuser(SectionDepot, ComptesConfidentiels, $"Une seule case à la fois : « {ComptesConfidentiels} », « {ResultatConfidentiel} » ou « {Simplifiee} ».");
            if (!pieces.Contains(PieceBilan)) Refuser(SectionActes, ListeActes, "La saisie d'une pièce BILA est nécessaire pour la validation.");
            var (cloture, assemblee, depot) = (Voulu(TExercice, "DateCloture") as DateTime?, Voulu(TExercice, "DateLimiteAssemblee") as DateTime?, Voulu(TExercice, "DateLimiteDepot") as DateTime?);
            if (assemblee < cloture) Refuser(SectionExercice, Cloture, "La date de clôture doit être antérieure à la date limite d'AGO.");
            if (depot < (assemblee ?? cloture)) Refuser(SectionExercice, LimiteDepot, assemblee is null ? "La date limite de dépôt doit être postérieure à la date de clôture." : "La date limite de dépôt doit être postérieure à la date limite d'AGO.");
            if (v.Champs.Any(c => c.Genre == FC.Genre.Montant && Change(c.Table, c.Colonne) && Voulu(c.Table, c.Colonne) is decimal and not 0) && T(Voulu(TExercice, "Monnaie")).Length == 0)
                Refuser(SectionChiffres, Monnaie, "Des chiffres sont saisis : choisissez leur monnaie.");
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs.DistinctBy(e => (e.Champ, e.Message))]);

        // 3. L'ECRITURE.
        var suites = new List<string>();
        foreach (var (table, valeurs) in sets) await EF.MettreAJourAsync(geste, table, f.Cle(table), valeurs, ct);
        if (evenements is not null) await EF.EcrireGrilleAsync(geste, "rcs.EvenementRegistre", "Id", f.Evenements, evenements, new() { ["IdAction"] = f.Cle(FC.TAction) }, ct);
        var touches = actes is not null && (retires.Count > 0 || actes.Any(a => a.Id is not null && Differe(f.Pieces.First(p => Entier(p["Id"]) == a.Id), a.Valeurs)));
        if (actes is not null)
        {
            foreach (var p in retires) await geste.RangerSupprimeeAsync(TActe, Entier(p["Id"]), ct);
            await EF.EcrireGrilleAsync(geste, TActe, "Id", f.Pieces, actes, new() { ["IdDepot"] = id }, ct);
        }
        Task<int> Maj(string sql, params SqlParameter[] p) => geste.EcrireAsync(sql, ct, [.. p, new SqlParameter("@depot", id)]);
        if (Change(FC.TDepot, "EstEnvoyeInpi") && f.CentreFormalites != "J")
        {
            var (de, vers) = Voulu(FC.TDepot, "EstEnvoyeInpi") is true ? ("1", "0") : ("0", "1");
            await Maj("UPDATE rcs.ActeDepose SET EtatInpi = @vers, EtatInpiDonnees = @vers WHERE IdDepot = @depot AND EtatInpi = @de", new SqlParameter("@vers", vers), new SqlParameter("@de", de));
        }
        if (cases)
            foreach (var (piece, voulue) in PiecesDesCases(Voulu(FC.TDepot, "EstConfidentiel") is true, Voulu(FC.TDepot, "EstResultatConfidentiel") is true, Voulu(FC.TDepot, "EstPresentationSimplifiee") is true))
            {
                if (voulue == pieces.Contains(piece)) continue;
                if (voulue)
                {
                    var ordres = new List<int>();
                    await using (var r = await geste.LireAsync("SELECT Ordre FROM rcs.ActeDepose WHERE IdDepot = @depot", ct, new SqlParameter("@depot", id)))
                        while (await r.ReadAsync(ct)) ordres.Add(r.GetInt32(0));
                    // Le rang de RIG v2 est le nombre d'actes ; pris par un autre, le suivant du dernier.
                    var ordre = ordres.Contains(ordres.Count + 1) ? ordres.Max() + 1 : ordres.Count + 1;
                    string libelle;
                    await using (var r = await geste.LireAsync("SELECT COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), Libelle) AS Libelle FROM rcs.TypeActe WHERE Code = @p", ct, new SqlParameter("@p", piece)))
                        libelle = await r.ReadAsync(ct) ? FormeLigne.Texte(r, "Libelle") : "";
                    await geste.InsererAsync(TActe, "Id", new Dictionary<string, object?> { ["IdDepot"] = id, ["Ordre"] = ordre, ["TypeActe"] = piece, ["Description"] = libelle.Length > 0 ? libelle : null, ["Nombre"] = "1", ["EstCommandable"] = true }, ct);
                    suites.Add($"pièce {piece} ajoutée");
                }
                else
                {
                    var partants = new List<int>();
                    await using (var r = await geste.LireAsync("SELECT Id FROM rcs.ActeDepose WHERE IdDepot = @depot AND TypeActe = @p", ct, new SqlParameter("@depot", id), new SqlParameter("@p", piece)))
                        while (await r.ReadAsync(ct)) partants.Add(r.GetInt32(0));
                    foreach (var acte in partants)
                    {
                        await geste.RangerSupprimeeAsync(TActe, acte, ct);
                        await geste.EcrireAsync("DELETE FROM rcs.ActeDepose WHERE Id = @id", ct, new SqlParameter("@id", acte));
                    }
                    suites.Add($"pièce {piece} retirée");
                }
                touches = true;
            }
        if (touches) await Maj("UPDATE rcs.ActeDepose SET EtatInfogreffe = '1' WHERE IdDepot = @depot");
        await Maj("""
            IF EXISTS (SELECT 1 FROM rcs.ActeDepose WHERE IdDepot = @depot AND GuidDocument IS NULL)
                UPDATE rcs.ActeDepose SET EtatInpi = '0' WHERE IdDepot = @depot AND GuidDocument IS NULL AND EtatInpi = '1'
            ELSE
                UPDATE rcs.ActeDepose SET EtatInpi = '1' WHERE IdDepot = @depot AND EtatInpi <> '0'
            """);
        if (Change(TExercice, "DateCloture"))
            await Maj("UPDATE rcs.ActeDepose SET SaisieBilanTermineeLe = NULL, CodeRejetBilan = NULL WHERE IdDepot = @depot AND TypeActe = @bilan", new SqlParameter("@bilan", PieceBilan));
        if (v.Comptes && (Change(FC.TDepot, "EstConfidentiel") || Change(FC.TDepot, "EstResultatConfidentiel")))
            await EditionsV2.RecomposerAsync(geste, f.Cle(FC.TAction), "DCA", ct);
        if (evenements?.Any(e => e.Id is null && _evenementsAnnonces.Contains(T(e.Valeurs.GetValueOrDefault("TypeEvenement")))) == true && f.Valeur(FC.TAction, "IdAnnonceBodacc") is null)
            suites.Add("l'annonce au BODACC de cet évènement n'est pas créée ici");

        // 4. LA DEMANDE DU PASSAGE ET SES DOCUMENTS.
        var (idTrace, trace, refus) = await CorrectionDemandeV2.TracerAsync(geste, v.Processus, "", f.IdDemande, ct);
        if (trace is null) return IssueGeste.Refuser(refus!);
        await geste.EcrireAsync($"""
            UPDATE rcs.Demande SET Nom = NULL, NumeroIndicatif = NULLIF(@gestion, ''), Numeros = @numeros WHERE Id = @id;{DemandesRcs.Lier("IdDossier", "@dossier")}{DemandesRcs.Lier("IdAction", "@action")}
            """, ct, new SqlParameter("@gestion", f.Gestion), new SqlParameter("@dossier", System.Data.SqlDbType.Int) { Value = f.Valeur(FC.TAction, "IdDossier") ?? DBNull.Value },
            new SqlParameter("@action", f.Cle(FC.TAction)), new SqlParameter("@numeros", $"{f.Formalite}-{f.Numero}"), new SqlParameter("@id", idTrace));
        int? agent = null;
        await using (var r = await geste.LireAsync("SELECT k.IdV2 FROM rcs.Demande AS d JOIN soc.Compte AS k ON k.Id = d.IdCompte WHERE d.Id = @id", ct, new SqlParameter("@id", idTrace)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) agent = Convert.ToInt32(r[0], CultureInfo.InvariantCulture);
        var beneficiaires = !v.Comptes && pieces.Any(_pieceBeneficiaires.Contains);
        var (imprimes, differe) = (0, Oui(geste.Valeur(SectionImpressions, Differer)));
        foreach (var e in v.Editions)
        {
            var imprimer = geste.Valeur(SectionImpressions, e.Champ) is { } choix ? Oui(choix) : e.Imprime;
            imprimes += imprimer ? 1 : 0;
            await LignesEditionV2.AjouterAsync(geste, idTrace, beneficiaires && e.Modele == "CDAS_1_IMP" ? "CDAS_3_IMP" : e.Modele, e.Rang, null, "sceau-et-signature", ct, 1, e.SansBlanc ? "SB" : "NORMAL",
                rectoVerso: e.SansBlanc, idUtilisateur: agent, imprimer: imprimer, regleDestinataire: e.Destinataire, differe: differe, fileDifferee: differe ? FileDifferee : null);
        }
        suites.Add(imprimes == 0 ? "rien à imprimer" : (imprimes == 1 ? "1 document à imprimer" : $"{imprimes} documents à imprimer") + (differe ? ", en différé" : ""));
        var designation = f.Designation.Length > 0 ? $" ({f.Designation})" : "";
        return IssueGeste.Ecrit($"Le dépôt {f.Numero} est {(apres.Count == 0 ? "enregistré, sans changement" : "corrigé")} dans la base du greffe, demande {trace} validée ; {string.Join(" ; ", suites)}.", [idTexte],
            new TraceGeste("dossier", $"le dépôt {f.Numero}{designation}", idTexte, "a modifie", avant, new { Demande = trace, Valeurs = apres }));
    }

    /// <summary>La ligne saisie differe-t-elle de la ligne lue ?</summary>
    private static bool Differe(Dictionary<string, object?> lue, Dictionary<string, object?> saisie)
        => ColonnesActes.Any(c => saisie.TryGetValue(c.Nom, out var neuf) && FC.Cellule(c.Genre, neuf) != FC.Cellule(c.Genre, lue.GetValueOrDefault(c.Nom)));
}
