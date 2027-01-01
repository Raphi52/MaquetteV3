using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Socle.Demandes;
using static RigV3.Serveur.Socle.EcransGeneres.FormaliteCorrigeeV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>LA SUPPRESSION d'une formalite ou de son depot (58 des 1 714 corrections depuis 2025) : les sources et les regles sont en tete d'EcrivainCorrectionFormalite.cs.</summary>
internal sealed partial class EcrivainCorrectionFormalite
{
    /// <summary>La serie du numero d'un depot, par categorie (ULT_RESTNUM.cls).</summary>
    private static readonly IReadOnlyDictionary<string, string> SeriesDepot = new Dictionary<string, string>(StringComparer.Ordinal)
    { ["A"] = "RD1", ["B"] = "RDC", ["P"] = "RA4", ["D"] = "RD2", ["E"] = "RD4", ["F"] = "RD3", ["G"] = "RD6", ["K"] = "RD5", ["J"] = "RD7", ["N"] = "RDB" };

    /// <summary>Tout ce qui designe l'action et part avec elle, puis ce qui en empeche la suppression.</summary>
    private static readonly (string Table, string Colonne)[] Dependances =
    [
        ("rcs.EvenementRegistre", "IdAction"), ("rcs.Mention", "IdAction"), ("rcs.DemandeCasier", "IdAction"),
        ("rcs.SaisineJuge", "IdAction"), ("rcs.Note", "IdAction"), ("edi.LiasseEnvoyee", "IdAction"),
    ];

    private static async Task<bool> ExisteAsync(GesteEnCours geste, string table, string colonne, string condition, object? cle, CancellationToken ct)
    {
        if (cle is null || !(await LectureDemande.ColonnesAsync(geste.Base, geste.Transaction, table, ct)).Contains(colonne)) return false;
        await using var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM {table} WHERE {condition}", ct, new SqlParameter("@id", cle));
        return await r.ReadAsync(ct);
    }

    private static async Task<List<ChampEnErreur>> ControlerSuppressionAsync(GesteEnCours geste, Lue f, bool formalite, bool depot, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        void Refuser(string champ, string message) => erreurs.Add(IssueGeste.Champ(Suppression, champ, message));
        if (depot && f.Cle(TDepot) is null) Refuser(SupprimerDepot, "Cette formalité n'a pas de dépôt.");
        if (f.Cle(TDepot) is { } idDepot)
        {
            var champ = formalite ? SupprimerFormalite : SupprimerDepot;
            if (f.Texte(TDemande, "CodeFonction") == "DCADEMAT") Refuser(champ, "Ce dépôt vient d'une demande dématérialisée (DCADEMAT) : sa suppression est interdite.");
            if (await ExisteAsync(geste, "rcs.ActeDepose", "EtatInpi", "IdDepot = @id AND ISNULL(EtatInpi, '0') NOT IN ('0', '1', '')", idDepot, ct))
                Refuser(champ, "Des actes de ce dépôt sont en cours de transmission, ou déjà transmis à l'INPI : il ne se supprime pas.");
        }
        if (!formalite) return erreurs;
        if (f.Etat is Envoye or Publie or Prepare) Refuser(SupprimerFormalite, "L'annonce BODACC de cette formalité est partie, ou prête à partir : la formalité ne se supprime pas.");
        if (await ExisteAsync(geste, "v2.DEMAT_NOTIF", "DMTNTF_ID_PSSCF", "DMTNTF_ID_PSSCF = @id", f.Cle(TPassage), ct)) Refuser(SupprimerFormalite, "Cette formalité porte une notification dématérialisée : elle ne se supprime pas.");
        if (await ExisteAsync(geste, "v2.DEMAT_LIASSE_CFE", "DMTLCF_ID_DMND", "DMTLCF_ORIGINE = 'INPI_FORMA' AND DMTLCF_ID_DMND = @id", f.Id, ct))
            Refuser(SupprimerFormalite, "Cette formalité vient du guichet unique (INPI) : elle ne se supprime pas.");
        if (await ExisteAsync(geste, "edi.LiasseEnvoyee", "EnvoyeeLe", "IdAction = @id AND EnvoyeeLe IS NOT NULL", f.Cle(TAction), ct))
            Refuser(SupprimerFormalite, "La liasse de cette formalité est déjà émise vers le centre de formalités : elle ne se supprime pas.");
        if (await ExisteAsync(geste, "rcs.Diligence", "IdAction", "IdAction = @id", f.Cle(TAction), ct)) Refuser(SupprimerFormalite, "Cette formalité a ouvert une diligence : classez-la d'abord.");
        return erreurs;
    }

    /// <summary>Supprime ; rend la fin du nom de la demande (« - Suppression formalité F26/008844 avec libération du numéro. », ULT_NOMDEMXACT.cs).</summary>
    private static async Task<string> SupprimerAsync(GesteEnCours geste, Lue f, bool formalite, bool depot, bool libererFormalite, bool libererDepot, List<string> suites, CancellationToken ct)
    {
        var (action, nom) = (f.Cle(TAction)!.Value, "");
        Task Delier(string colonne) => geste.EcrireAsync($"UPDATE rcs.Action SET {colonne} = NULL WHERE Id = @a", ct, new SqlParameter("@a", action));
        Task Effacer(string table, string condition, object cle) => geste.EcrireAsync($"DELETE FROM {table} WHERE {condition}", ct, new SqlParameter("@id", cle));
        async Task Rendre(string serie, string numero, DateTime? date)
        {
            var annee = numero.IndexOf('/', StringComparison.Ordinal) is > 1 and var i && int.TryParse(new string([.. numero[..i].Where(char.IsAsciiDigit)]), CultureInfo.InvariantCulture, out var a) ? (a < 100 ? 2000 + a : a) : date?.Year ?? 0;
            var rendu = await geste.RestituerNumeroAsync(new DemandeRestitution(serie, numero, "Correction d'une formalité : suppression", annee), ct);
            suites.Add($"numéro {numero} : {rendu.Issue}");
        }
        if (formalite)
        {
            var (chrono, date) = (f.Texte(TInscription, "NumeroChrono"), f.Valeur(TInscription, "DateFormalite") as DateTime?);
            await geste.EcrireAsync("DELETE FROM edi.LiasseDestinataire WHERE IdLiasseEnvoyee IN (SELECT Id FROM edi.LiasseEnvoyee WHERE IdAction = @a)", ct, new SqlParameter("@a", action));
            foreach (var (table, colonne) in Dependances)
                if ((await LectureDemande.ColonnesAsync(geste.Base, geste.Transaction, table, ct)).Contains(colonne)) await Effacer(table, $"{colonne} = @id", action);
            if (f.Cle(TInscription) is { } inscription) { await Delier("IdInscriptionRegistre"); await Effacer(TInscription, "Id = @id", inscription); }
            if (f.Cle(TBodacc) is { } annonce)
            {
                await Delier("IdAnnonceBodacc");
                await Effacer("v2.BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCX IN (SELECT BDCRCX_ID_BDCRCX FROM v2.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC = @id)", annonce);
                await Effacer(TTexte, "BDCRCX_ID_BDCRC = @id", annonce);
                await Effacer(TBodacc, "BDCCR_ID_BDCRC = @id", annonce);
            }
            if (f.Cle(TPassage) is { } passage) { await Delier("IdPassageCfe"); await Effacer(TPassage, "Id = @id", passage); }
            nom += $" - Suppression formalité {chrono} {(libererFormalite ? "avec" : "sans")} libération du numéro.";
            // Un numero envoye a l'INPI dans un lot ne se rend pas (ULT_SUPPINSC.cls) ; la V3 n'a plus ces lots, clos en 2023.
            if (libererFormalite && chrono.Length > 0) await Rendre(f.Texte(TDemande, "NumeroIndicatif") is var g && g.Contains("AC", StringComparison.Ordinal) ? "RC6" : g.Contains('I') ? "RC5" : "RC1", chrono, date);
        }
        if ((formalite || depot) && f.Cle(TDepot) is { } idDepot)
        {
            var (numero, categorie) = (f.Texte(TDepot, "NumeroDepot"), f.Texte(TDepot, "CategorieDepot"));
            var cloture = "";
            if (f.Valeur(TDepot, "IdExercice") is { } exercice)
                await using (var r = await geste.LireAsync("SELECT DateCloture FROM rcs.Exercice WHERE Id = @e", ct, new SqlParameter("@e", exercice)))
                    if (await r.ReadAsync(ct) && r[0] is DateTime d) cloture = $" (date de cloture : {FormeLigne.Date(d)})";
            // Le depot et ses actes gardes tels quels (ULT_7ROLLBACKH.cs : CopyDepottRcsInDepotHisto, CopyActesDeposesInActesDeposeHisto).
            var actes = new List<int>();
            await using (var r = await geste.LireAsync("SELECT Id FROM rcs.ActeDepose WHERE IdDepot = @d ORDER BY Id", ct, new SqlParameter("@d", idDepot)))
                while (await r.ReadAsync(ct)) actes.Add(r.GetInt32(0));
            await geste.RangerSupprimeeAsync("rcs.Depot", idDepot, ct);
            foreach (var acte in actes) await geste.RangerSupprimeeAsync("rcs.ActeDepose", acte, ct);
            await Delier("IdDepot");
            await Effacer("rcs.ActeDepose", "IdDepot = @id", idDepot);
            await Effacer(TDepot, "Id = @id", idDepot);
            nom += $" - Suppression dépôt {numero}{cloture} {(libererDepot ? "avec" : "sans")} libération du numéro.";
            suites.Add("dépôt et actes gardés dans l'historique");
            if (libererDepot && SeriesDepot.TryGetValue(categorie, out var serie)) await Rendre(serie, numero, f.Valeur(TDepot, "DateDepot") as DateTime?);
        }
        if (!formalite) return nom;
        await geste.EcrireAsync("DELETE FROM rcs.DemandeObjet WHERE IdAction = @a", ct, new SqlParameter("@a", action));
        await Effacer(TAction, "Id = @id", action);
        return nom;
    }
}
