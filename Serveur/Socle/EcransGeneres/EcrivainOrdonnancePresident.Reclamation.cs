using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using Etapes = RigV3.Serveur.Socle.EcransGeneres.EtapesInstanceV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// L'ÉTAPE RÉCLAMATION d'une ordonnance présidentielle (lot 21 du plan-9ec7f16d, 23/12/2026) : une requête incomplète est RÉCLAMÉE -- la demande reste ouverte à « N »
/// avec son instance et ses parties, sans numéro de rôle, et la lettre de réclamation part en file -- puis REPRISE par « Demande réclamée » et la date de réception :
/// elle s'enregistre alors comme une saisie neuve, sur la même demande, et facture ses réclamations (JRECLAM).
///
/// SOURCE : ETP_RECLAM_REFUS (EtapeRCS\Rig_Etape_Demande\ETP_RECLAM_REFUS\ETP_RECLAM_REFUS.cs) : le motif obligatoire (:443), l'événement attendu et son détail
/// (:305-314 ; ReclamationRefusV2), la date de réception obligatoire à la validation (:290-303), la lettre OP_RECL, source l'instance, à l'avocat du demandeur
/// sinon au demandeur, sous le code PART_AVD (_ReclamationRefusJudiciaire :333-400) ; PROC_OPE.cs:167-171 : JRECLAM, un par réclamation.
/// MESURE (RIG_DEV, 23/12/2026) : les huit dernières ordonnances réclamées datent de juin 2017 à février 2018, aucune depuis ; 4033792, 4123191 et 4232780 portent JURECLAM, la lettre
/// « lettre de réclamation » → PART_AVD, puis un rôle et une date d'enrôlement du jour de la VALIDATION, l'ordonnance, la facture et « 16-JRECLAM » ; 4053420, abandonnée,
/// n'a jamais eu de numéro. Aucune n'est partie en recommandé (OP_RECL_LRAR) ni n'a été refusée (OP_REFU) : ces deux branches ne sont pas ouvertes.
/// </summary>
internal sealed partial class EcrivainOrdonnancePresident
{
    /// <summary>L'étape du descripteur (Pont/EcransGeneres/OrdonnancesPresident.cs), au mot près, et la demande réclamée à reprendre.</summary>
    internal const string EtapeReclamation = "Réclamation", ChampDemandeReclamee = "Demande réclamée";

    /// <summary>Le type d'événement attendu d'une réclamation judiciaire (EVNAT_TYPE_EVENEMENT, RIG_DEV).</summary>
    private const string TypeReclamation = "JURECLAM";

    /// <summary>Une demande réclamée reprise : son instance, les champs de l'instance et les parties qu'elle porte déjà.</summary>
    private sealed record Reprise(DemandeCreee Demande, int IdInstance, IReadOnlyDictionary<string, string> Champs, List<PartiePrevue> Parties, int Reclamations);

    /// <summary>« Réclamer » : une requête neuve, ou une nouvelle réclamation sur une demande déjà réclamée.</summary>
    private static async Task<IssueGeste> ReclamerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (ReclamationRefusV2.Decision(geste, EtapeReclamation) != ReclamationRefusV2.Reclamer)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDecision,
                $"« {ReclamationRefusV2.Reclamer} » attendu, ou vide pour enregistrer l'ordonnance. Une requête du tribunal digital se refuse à l'étape « {EcrivainInjonctionsDePayer.EtapeTribunalDigital} »."));
        var (motif, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, "EstJudiciaire", "EstJudiciaire", ct, etape: EtapeReclamation);
        if (motif is null) return IssueGeste.Refuser([.. erreursMotif]);

        Reprise? reprise = null;
        if (Saisi(geste, EtapeReclamation, ChampDemandeReclamee) is { Length: > 0 } numero && (reprise = await RepriseAsync(geste, numero, ct)) is null)
            return IssueGeste.Refuser(Introuvable(numero));
        DemandeCreee demande;
        int idInstance;
        PartiePrevue demandeur;
        string nom;
        if (reprise is not null) (demande, idInstance, demandeur, nom) = (reprise.Demande, reprise.IdInstance, reprise.Parties[0], reprise.Champs[""]);
        else
        {
            // Ce qu'il faut pour écrire au demandeur : le code affaire et le demandeur ; le reste viendra avec la réponse.
            var erreurs = new List<ChampEnErreur>();
            var codeSaisi = CodeSeul(Saisi(geste, EtapeInstance, ChampCodeAffaire));
            var ordonnance = codeSaisi.Length == 0 ? null : await CodeAsync(geste, codeSaisi, ct);
            if (ordonnance is null)
                erreurs.Add(IssueGeste.Champ(EtapeInstance, ChampCodeAffaire, codeSaisi.Length == 0 ? Obligatoire($"{EtapeInstance} › {ChampCodeAffaire}")
                    : $"Code affaire inconnu dans la base du greffe : « {codeSaisi} »."));
            var saisie = Etapes.Saisissables[Etapes.SectionParties].Select(c => (Champ: c, Valeur: Saisi(geste, EtapeDemandeur, c))).Where(x => x.Valeur.Length > 0)
                               .ToDictionary(x => x.Champ, x => x.Valeur, StringComparer.Ordinal);
            demandeur = await PartieAsync(geste, Etapes.Demandeur, EtapeDemandeur, saisie, Saisi(geste, EtapeDemandeur, ChampCopie), erreurs, ct);
            if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
            var acte = CodeSeul(Saisi(geste, EtapeInstance, ChampActe)) is { Length: > 0 } a ? a : ordonnance!.Acte ?? "";
            if (await CodeAffaireAsync(geste, ordonnance!.Valeur, acte, ct) is not { TypeInstance: "RP" } code || ordonnance.SurPc || !ordonnance.Saisissable)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampCodeAffaire, $"Le code affaire « {codeSaisi} » n'est pas proposé pour une ordonnance présidentielle."));
            var cible = new Etapes.Cible(0, "neuve", code.TypeInstance, code.Valeur, Xaff: false);
            await PreparerPartieAsync(geste, cible, demandeur, erreurs, ct);
            if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

            var (creee, refus) = await CreerDemandeAvecArriveeAsync(geste, CodeProcessus, "N", ct);
            if (creee is null) return IssueGeste.Refuser(refus!);
            demande = creee;
            nom = NomCourant(demandeur.Designation, null);
            var nature = CodeSeul(Saisi(geste, EtapeInstance, ChampNature)) is { Length: > 0 } n ? n : ordonnance.Nature;
            idInstance = await InsererAsync(geste, "pcol.Instance", "Id", new Dictionary<string, object?>
            {
                ["IdAffaire"] = demande.IdAffaire, ["TypeAffaire"] = code.Valeur, ["NatureAffaire"] = nature, ["NatureParticuliere"] = code.NatAffPart is { Length: > 0 } np ? np : "0A",
                ["TypeActeProcedure"] = acte.Length > 0 ? acte : null, ["DateActe"] = Date(Saisi(geste, EtapeInstance, ChampDateActe)),
                ["DateSaisine"] = Date(Saisi(geste, EtapeInstance, ChampSaisine)), ["TypeInstance"] = code.TypeInstance, ["Etat"] = "0",
                ["NomCourant"] = nom, ["NumeroSource"] = Guid.NewGuid().ToString().ToUpperInvariant(),
                ["NoteAudience"] = Saisi(geste, EtapeInstance, ChampNote) is { Length: > 0 } note ? note : null,
            }, ct);
            cible = cible with { Id = idInstance };
            await Etapes.EcrireAsync(geste, cible, await PreparerPartieAsync(geste, cible, demandeur, erreurs, ct), ct);
            await LierAsync(geste, idInstance, demandeur, ct);
            await geste.EcrireAsync("UPDATE rcs.Demande SET Nom = LEFT(@nom, 255) WHERE Id = @d", ct, new SqlParameter("@nom", nom), new SqlParameter("@d", demande.Id));
        }
        var ecrite = await ReclamationRefusV2.EcrireAsync(geste, demande.Id, TypeReclamation, "N", motif, null, ct);
        var lettre = await LettreAsync(geste, demande, idInstance, ct);
        return IssueGeste.Ecrit(
            $"Requête de {demandeur.Designation} réclamée dans la base du greffe : demande {demande.Numero}, motif « {motif.Texte} » ; {lettre}. "
            + $"À la réponse, saisissez « {EtapeReclamation} › {ChampDemandeReclamee} » {demande.Numero} et la date de réception : l'ordonnance prendra alors son numéro de rôle.",
            [demande.Id.ToString(CultureInfo.InvariantCulture)],
            [new TraceGeste("affaire", $"la réclamation de la demande {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), ecrite.EvenementCree ? "a cree" : "a modifie", null,
                new { Demande = demande.Numero, Etat = "N", Motif = motif.Code, motif.Texte })]);
    }

    private static ChampEnErreur Introuvable(string numero) => IssueGeste.Champ(EtapeReclamation, ChampDemandeReclamee,
        $"Aucune ordonnance réclamée ne porte le numéro de demande « {numero} » (demande {CodeProcessus} à l'état « réclamée »).");

    /// <summary>La demande réclamée <paramref name="numero"/> avec ce que sa réclamation a écrit ; null si aucune.</summary>
    private static async Task<Reprise?> RepriseAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        DemandeCreee demande;
        int idInstance;
        var champs = new Dictionary<string, string>(StringComparer.Ordinal);
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.IdAffaire AS DMND_ID_AFFRE, i.Id AS INSTN_ID_INSTN, i.NomCourant, i.TypeAffaire, i.NatureAffaire, i.TypeActeProcedure,
                   i.NoteAudience, i.DateActe, i.DateSaisine
            FROM rcs.Demande AS d WITH (UPDLOCK) JOIN pcol.Instance AS i ON i.IdAffaire = d.IdAffaire
            WHERE d.NumeroDemande = @n AND d.CodeFonction = @c AND d.Etat = 'N' ORDER BY i.Id
            """, ct, new SqlParameter("@n", numero.Trim().ToUpperInvariant()), new SqlParameter("@c", CodeProcessus)))
        {
            if (!await r.ReadAsync(ct)) return null;
            demande = new DemandeCreee(Convert.ToInt32(r["DMND_ID_DMND"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "DMND_NUM_DEMANDE"),
                Convert.ToInt32(r["DMND_ID_AFFRE"], CultureInfo.InvariantCulture));
            idInstance = Convert.ToInt32(r["INSTN_ID_INSTN"], CultureInfo.InvariantCulture);
            champs[""] = FormeLigne.Texte(r, "NomCourant");
            foreach (var (champ, colonne) in new[] { (ChampCodeAffaire, "TypeAffaire"), (ChampNature, "NatureAffaire"), (ChampActe, "TypeActeProcedure"), (ChampNote, "NoteAudience") })
                champs[champ] = FormeLigne.Texte(r, colonne).Trim();
            foreach (var (champ, colonne) in new[] { (ChampDateActe, "DateActe"), (ChampSaisine, "DateSaisine") }) champs[champ] = FormeLigne.DateFiche(FormeLigne.DateDe(r, colonne));
        }
        var parties = new List<PartiePrevue>();
        await using (var r = await geste.LireAsync("""
            SELECT QualitePartie AS PRT_QUALIF_PARTIE, Civilite AS PRT_CIVILITE, Denomination AS PRT_DESIGNATION, AvecCopieDecision AS PRT_COPIE_DECISION, IdPostulant AS PRT_ID_MNDTR_POS, IdDossierRcs AS PRT_ID_DSRCS, NumeroNonInscrit AS PRT_ID_NINSC, IdEntreprise AS PRT_ID_RPRTR, IdAdresse AS PRT_ID_ADRBS
            FROM pcol.PartieNommee WHERE IdInstance = @i ORDER BY QualitePartie, Ordre
            """, ct, new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct))
            {
                int? N(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
                var (liste, etape) = (FormeLigne.Texte(r, "PRT_QUALIF_PARTIE") + " ")[0] switch
                    { 'F' => (Etapes.Defendeur, EtapeDefendeur), 'I' => (Etapes.Intervenant, EtapeIntervenant), _ => (Etapes.Demandeur, EtapeDemandeur) };
                parties.Add(new(liste, etape, new Dictionary<string, string>(StringComparer.Ordinal)
                    { [Etapes.ChampCivilite] = FormeLigne.Texte(r, "PRT_CIVILITE"), [Etapes.ChampDesignation] = FormeLigne.Texte(r, "PRT_DESIGNATION") },
                    new(N("PRT_ID_DSRCS"), N("PRT_ID_NINSC"), N("PRT_ID_RPRTR"), N("PRT_ID_ADRBS")), N("PRT_ID_MNDTR_POS"), r["PRT_COPIE_DECISION"] is true));
            }
        return parties.Count == 0 ? null : new(demande, idInstance, champs, parties, await EcrivainInjonctionsDePayer.ReclamationsAsync(geste, demande.Id, ct));
    }

    /// <summary>La lettre de réclamation OP_RECL (source l'instance), à l'avocat du demandeur, sinon au demandeur (PART_AVD).</summary>
    private static async Task<string> LettreAsync(GesteEnCours geste, DemandeCreee demande, int idInstance, CancellationToken ct)
    {
        const string code = "OP_RECL";
        if (await EditionsEvenementV2.ReglageEditionAsync(geste, code, ct) is not { } reglage) return $"aucune lettre : le réglage d'édition {code} manque dans la base du greffe";
        var destinataire = (await EditionsEvenementV2.ActeursInstanceAsync(geste, idInstance, ct)).FirstOrDefault(a => a.Code == "PART_AVD");
        if (destinataire is null) return "aucune lettre : la requête n'a pas de demandeur à qui écrire";
        destinataire.ParDefaut = "1";
        var edition = new EditionsEvenementV2.Edition { Parametres = reglage.Parametres, Cible = destinataire, Impression = reglage.Impression, LibelleImpose = "lettre de réclamation" };
        edition.Parametres["CODE_ENTITE_SOURCE"] = "INSTANCE";
        edition.Parametres["VALEUR_ENTITE_SOURCE"] = Convert.ToString(await RelancesRsurv.Scalaire(geste, "SELECT NumeroSource AS INSTN_NUMERO_SOURCE FROM pcol.Instance WHERE Id = @i", ct,
            new SqlParameter("@i", idInstance)), CultureInfo.InvariantCulture) ?? "";
        edition.Colonnes["DMNED_GROUPAGE_AUTOMATIQUE"] = true;
        await EditionsEvenementV2.EcrireParDestinataireAsync(geste, demande.Id, demande.Numero, "", edition, ct);
        return $"lettre de réclamation à {destinataire.Libelle} placée dans la file des éditions";
    }
}
