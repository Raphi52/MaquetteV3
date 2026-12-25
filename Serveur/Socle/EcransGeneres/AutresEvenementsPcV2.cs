using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES AUTRES EVENEMENTS D'UNE PROCEDURE DANS LE MEME ENREGISTREMENT (lot 38 du plan-9ec7f16d, 25/12/2026). Dans RIG v2, une modification de procedure (MPC) prend autant d'evenements que l'agent veut
/// (la grille d'OPE_EVENEMENT), et ceux de la procedure aussi quand il l'a ouverte sur une instance : la convocation part de l'affaire (CDEM_PC), l'appel de provision de la procedure (PROVPC), dans la
/// meme demande. Mesure dans RIG_DEV, demandes MPC depuis 2025 : 496 avec PROVPC en plus d'une instance (3,5 %), environ 200 a deux evenements de la procedure (EXTGRF avec 7CIA, 1LJ, 4PPO).
/// UNE LIGNE PAR EVENEMENT : « code jj/mm/aaaa ; destinataire ; destinataire », la categorie du depot apres la date quand le code n'en impose pas (« EXTGRF 25/12/2026 DIV ») (sans destinataire : ceux du reglage ; « Aucun » : pas d'edition). Chacun a ce qu'aurait l'evenement saisi seul : son texte
/// et sa convocation, son futur lie, son depot et son certificat au document interne, son annonce BODACC, sa publicite au journal, sa mention d'office, ses editions. Rien n'est envoye.
/// NON REPRIS, refuse avec son motif : un code a casier judiciaire (l'agent le saisit comme evenement principal).
/// </summary>
internal static class AutresEvenementsPcV2
{
    /// <summary>Le champ de la fiche de la procedure, et celui de la fiche d'une instance ouverte depuis elle.</summary>
    internal const string Champ = "Autres évènements survenus", ChampDeLInstance = "Événements de la procédure";

    internal sealed record Prevu(DepotsPcV2.CodeAvecDepot Code, DateTime Date, IReadOnlyList<EditionsEvenementV2.Destinataire>? Choisis, EditionsV2.ParametreEdition? Certificat, IReadOnlyList<EditionsEvenementV2.Destinataire> AuCertificat,
        DepotsPcV2.AnnoncePc? Annonce, DepotsPcV2.PubliciteJal? Publicite, MentionsOfficeV2.PcMof? Pc, MentionsOfficeV2.Prevue? Mention);

    /// <summary>« code jj/mm/aaaa [catégorie de dépôt] ; destinataires » lu ; null si la ligne n'a pas cette forme.</summary>
    internal static (string Code, DateTime Date, string Categorie, string Destinataires, string Certificat)? Ligne(string ligne)
    {
        var morceaux = ligne.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var tete = morceaux.Length == 0 ? [] : morceaux[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return tete.Length is 2 or 3 && DateTime.TryParseExact(tete[1], "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var le)
            ? (tete[0].ToUpperInvariant(), le, tete.Length == 3 ? tete[2].ToUpperInvariant() : "", string.Join('\n', morceaux.Skip(1).Where(m => !m.StartsWith(PrefixeCertificat, StringComparison.OrdinalIgnoreCase))),
               string.Join('\n', morceaux.Skip(1).Where(m => m.StartsWith(PrefixeCertificat, StringComparison.OrdinalIgnoreCase)).Select(m => m[PrefixeCertificat.Length..].Trim()))) : null;
    }

    /// <summary>« certificat MDJ », « certificat aucun » : qui recoit le certificat de depot de la ligne ; sans ce morceau, le document interne.</summary>
    private const string PrefixeCertificat = "certificat ";

    internal const string FormeAttendue = "attendu : le code, la date, la catégorie du dépôt si le code n'en impose pas, puis les destinataires (« EXTGRF 25/12/2026 DIV ; DI »).";

    internal static IEnumerable<string> Lignes(string? saisie) => (saisie ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Controle toutes les lignes avant la premiere ecriture ; le refus nomme la ligne, le champ en rouge.</summary>
    internal static async Task<(List<Prevu>? Prevus, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, string etape, string champ, DepotsPcV2.Pc pc, bool prevention, string? saisie,
        Func<Task<List<EditionsEvenementV2.Destinataire>>> liste, string deQuoi, CancellationToken ct, string texteMention = "", string journal = "", string texteJal = "")
    {
        var prevus = new List<Prevu>();
        foreach (var ligne in Lignes(saisie))
        {
            (List<Prevu>?, IssueGeste?) Rouge(string motif) => (null, IssueGeste.Refuser($"« {champ} », ligne « {ligne} » : {motif}", [IssueGeste.Champ(etape, champ, $"ligne « {ligne} » : {motif}")]));
            if (Ligne(ligne) is not { } l) return Rouge(FormeAttendue);
            if (await DepotsPcV2.CodeAsync(geste, l.Code, ct, avecDepot: false) is not { } code) return Rouge(DepotsPcV2.CodeNonPropose(l.Code));
            if (await AvecCasierAsync(geste, l.Code, ct)) return Rouge($"le code {l.Code} porte un casier judiciaire : saisissez-le comme évènement principal, depuis la fiche de la procédure.");
            EditionsV2.ParametreEdition? certificat = null;
            IReadOnlyList<EditionsEvenementV2.Destinataire> auCertificat = [new() { ParDefaut = "1" }];
            if (code.AvecDepot)
            {
                var (retenue, refusCategorie) = await DepotsPcV2.CategorieAsync(geste, code, l.Categorie, ct);
                if (retenue is null) return Rouge($"{refusCategorie} Sur cette ligne, elle suit la date (« {l.Code} {l.Date:dd/MM/yyyy} DIV »).");
                code = retenue;
                if (code.SerieDepot is null) return Rouge($"la catégorie de dépôt « {code.Categorie} » n'a pas de série de numéros dans la base du greffe.");
                if (l.Date > geste.Maintenant.Date) return Rouge("le dépôt se fait à la date de l'évènement : elle ne peut pas être postérieure à aujourd'hui.");
                (certificat, var refusCertificat) = await DepotsPcV2.CertificatPrevuAsync(geste, etape, code, ct, prevention ? DepotsPcV2.ParametreCertificatPrevention : DepotsPcV2.ParametreCertificat, demande: true);
                if (refusCertificat is not null) return (null, refusCertificat);
                var (lus, refusLus) = await DepotsInstanceV2.ChoisisAsync(l.Certificat, liste, deQuoi);
                if (refusLus is not null) return Rouge(refusLus);
                if (lus is not null) auCertificat = lus;
            }
            var (annonce, refusAnnonce) = await DepotsPcV2.AnnonceAsync(geste, pc, code, etape, champ, ct, prevention: prevention);
            if (refusAnnonce is not null) return (null, refusAnnonce);
            var (publicite, refusPublicite) = await DepotsPcV2.PubliciteJalAsync(geste, pc, code, prevention, l.Date, etape, journal, texteJal, ct);
            if (refusPublicite is not null) return (null, refusPublicite);
            var (choisis, refusChoix) = await DepotsInstanceV2.ChoisisAsync(l.Destinataires, liste, deQuoi);
            if (refusChoix is not null) return Rouge(refusChoix);
            var mof = prevention ? null : await MentionsOfficeV2.PcAsync(geste, pc.Id, ct);
            MentionsOfficeV2.Prevue? mention = null;
            if (mof is not null)
            {
                (mention, var refusMention) = await MentionsOfficeV2.PreparerAsync(geste, mof, l.Code, l.Date, "", etape, ct, champ);
                // Le texte de l'agent : sur le seul evenement qui porte une mention.
                if ((mention is not null || refusMention is not null) && texteMention.Length > 0) (mention, refusMention) = await MentionsOfficeV2.PreparerAsync(geste, mof, l.Code, l.Date, texteMention, etape, ct);
                if (refusMention is not null) return (null, refusMention);
            }
            prevus.Add(new(code, l.Date, choisis, certificat, auCertificat, annonce, publicite, mof, mention));
        }
        return (prevus, null);
    }

    private static async Task<bool> AvecCasierAsync(GesteEnCours geste, string code, CancellationToken ct)
        => (await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct)).Contains("R_CODEEVEPRO_AVEC_CASIER_JUDICIAIRE")
           && await RelancesRsurv.Scalaire(geste, "SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c AND R_CODEEVEPRO_AVEC_CASIER_JUDICIAIRE = 1", ct, new SqlParameter("@c", code)) is not (null or DBNull);

    /// <summary>Ecrit les evenements sur la procedure et leurs editions sur la demande. Rend le message et les traces ; un numero de depot introuvable arrete tout (rien n'est garde).</summary>
    internal static async Task<(List<string> Messages, List<TraceGeste> Traces)> EcrireAsync(GesteEnCours geste, IReadOnlyList<Prevu> prevus, DepotsPcV2.Pc pc, bool prevention, int idDemande, string numeroDemande,
        CancellationToken ct)
    {
        var (messages, traces) = (new List<string>(), new List<TraceGeste>());
        foreach (var e in prevus)
        {
            var survenu = await DepotsPcV2.EcrireSurvenuAsync(geste, pc.Id, e.Code, e.Date, ct, prevention ? DepotsPcV2.PorteurPrevention : DepotsPcV2.PorteurPc);
            await DepotsPcV2.PoserConvocationAsync(geste, survenu.Id, e.Code.Code, ct);
            var libelle = $"l'évènement {e.Code.Code} du {e.Date:dd/MM/yyyy} de {pc.Numero}";
            traces.Add(new("affaire", $"l'évènement {e.Code.Code} de {pc.Numero}", survenu.Id.ToString(CultureInfo.InvariantCulture), "a cree", null, new { e.Code.Code, Date = FormeLigne.DateFiche(e.Date) }));
            if (e.Code.AvecDepot)
            {
                var (numero, refus) = await CreationV2.NumeroAsync(geste, e.Code.SerieDepot!, e.Date.Year, ct);
                if (numero is null) throw new InvalidOperationException(refus);
                var (idDepot, source) = await DepotsPcV2.EcrireDepotPcAsync(geste, survenu.Id, numero, e.Code.Categorie, e.Date, ct);
                traces.Add(new("affaire", $"le dépôt {numero} de l'évènement {e.Code.Code}", idDepot.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Numero = numero, e.Code.Categorie }));
                if (e.Certificat is not null)
                    foreach (var d in e.AuCertificat) await DepotsPcV2.EcrireCertificatAsync(geste, e.Certificat, new DepotsPcV2.DepotEcrit(survenu.Id, idDepot, numero, idDemande, numeroDemande, 0, source, survenu.IdFutur, survenu.CodeFutur, survenu.NumeroSource),
                        ct, prevention: prevention, autre: d.EstDocumentInterne ? null : d, numeros: pc.Numero);
                libelle += $", son dépôt n° {numero}";
            }
            if (e.Annonce is not null)
            {
                var id = await DepotsPcV2.EcrireAnnonceEvenementAsync(geste, e.Annonce, pc, survenu.Id, e.Date, masse: false, ct);
                traces.Add(new("demande", $"l'annonce BODACC {e.Annonce.Type} de l'évènement {e.Code.Code}", id.ToString(CultureInfo.InvariantCulture), "a cree", null, new { e.Annonce.Type, e.Annonce.Tarif }));
                libelle += $", son annonce BODACC {e.Annonce.Type}";
            }
            if (e.Publicite is not null)
            {
                var id = await DepotsPcV2.EcrirePubliciteJalAsync(geste, e.Publicite, pc, new DepotsPcV2.DepotEcrit(survenu.Id, 0, "", 0, "", 0, "", survenu.IdFutur, survenu.CodeFutur, survenu.NumeroSource), ct);
                traces.Add(new("demande", $"la publicité JAL de l'évènement {e.Code.Code}", id.ToString(CultureInfo.InvariantCulture), "a cree", null, new { e.Publicite.Journal }));
                libelle += ", sa publicité au journal d'annonces légales, à envoyer";
            }
            if (e.Mention is not null)
            {
                var mof = await MentionsOfficeV2.EcrireAsync(geste, e.Mention, e.Pc!, pc.Id, pc.Numero, survenu.Id, survenu.NumeroSource, e.Date, idDemande, ct);
                traces.AddRange(MentionsOfficeV2.Traces(mof, pc.Numero, e.Code.Code));
                if (mof.Message() is { Length: > 0 } posees) libelle += $", {posees}";
            }
            var contexte = prevention ? await DepotsPcV2.ContextePreventionAsync(geste, pc, ct) : await DepotsPcV2.ContexteAsync(geste, pc, ct);
            var bilan = await EditionsEvenement.CreerPcAsync(geste, () => Task.FromResult<(int, string?)?>((idDemande, numeroDemande)), pc.Id, prevention, contexte, survenu.Id, ct, e.Choisis);
            messages.Add(libelle + (EditionsEvenement.Message([bilan]).Trim().TrimEnd('.') is { Length: > 0 } editions ? $", {editions}" : ""));
        }
        return (messages, traces);
    }
}
