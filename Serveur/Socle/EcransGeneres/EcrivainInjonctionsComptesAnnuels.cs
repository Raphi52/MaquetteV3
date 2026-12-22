using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurInjonctionsComptesAnnuels;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Injonctions comptes annuels » (PROC_DCA_INJ) : « Générer les injonctions » enjoint les dossiers coches (lignes « A traiter » du
/// groupe « Relance restee sans effet », Id « dossier:<id> »), avec le cabinet et la decision saisis. Mode d'emploi : EcrivainEcran.cs ;
/// la liste : LecteurInjonctionsComptesAnnuels.cs ; le moteur (ce qui s'ecrit, ce qui n'est pas repris) : InjonctionsIsurv.cs. Plan
/// « RIG v3 100 % fonctionnel », lot 8, 26/11/2026. « Facturer les ordonnances » (lot 4 du plan-2e5c5f29, 21/12/2026) facture les lignes
/// « Ordonnance à facturer » (Id « instance:<id> ») comme une MJUD facturee chacune : OrdonnancesPresidentV2.cs.
///
/// SOURCE (ancien RIG) : PROC_ISURV, nature SDCA -- UNE injonction PAR EXERCICE trouve du dossier (« on créé 1 instance par exercice et
/// non pas par dossier », PROC_ISURV.cs:218-234, le commentaire :229), triees par date de cloture (reglage TriDateCloture « 1 » dans RIG_DEV).
/// Relu contre RIG v2 le 11/12/2026 (reprise Opus du lot 5, lot 47 du plan-0b5d53ce) : renvois de lignes corriges ; un dossier SDCA sans
/// exercice, que RIG v2 saute sans le dire (:222, « continue »), est ici une ligne en rouge (controle 3, exigence 3 du plan).
///
/// CONTROLES, dans l'ordre, avant toute ecriture (un refus n'ecrit rien) :
///   1. au moins une ligne cochee : « Aucun élément selectionné » (Verifier, PROC_ISURV.cs:200) ;
///   2. les reglages ISURV SDCA et l'etape « Cabinet et decision » (InjonctionsIsurv.PreparerAsync) ;
///   3. chaque ligne est un dossier encore A ENJOINDRE (la recherche du lecteur, relue dans la transaction) : RIG v2 ne propose pas
///      les autres ; un depot ou une injonction deja emise n'est pas enjoint ;
///   4. chaque dossier a son intervenant (InjonctionsIsurv.DossierAsync).
/// LE RECAPITULATIF (lot 5 du plan-0b5d53ce, 03/12/2026 ; _EditionRecapitulativeInjonction, PROC_ISURV.cs:837-905, apres la
/// sauvegarde, :784) : le document Word que RIG v2 cree sur le poste et enregistre dans le repertoire commun du greffe, « Injonctions
/// traitees le <date et heure> par <agent>.doc » (:893) -- en paysage, le titre « RECAPITULATIF DES INJONCTIONS DU <jour> » en en-tete,
/// un tableau d'une ligne par injonction : numero d'instance (le role), numero de gestion, SIREN, designation (DesignationAvecCivilite,
/// :283), date de cloture de l'exercice (le texte libre du chef de demande, :400 -- la colonne n'existe que pour SDCA) et numero de facture.
/// La V3 le rend au poste (ResultatGeste.Fichier), au meme nom : un document RTF, que Word ouvre comme le .doc de RIG v2. Sa colonne
/// « Numéro facture » porte ce que RIG v2 y ecrit (:573-583) : « Tarifé » pour l'injonction tarifee (Facture.CreateFactureSimpleFactureOuTarife,
/// RigMetier\Facture\Facture.cs) (InjonctionsIsurv.cs, la facture), « Pas
/// de facture générée » sans client, vide sans article.
/// Traces : famille « affaire », « a cree », une par instance.
/// </summary>
internal sealed class EcrivainInjonctionsComptesAnnuels : IEcrivainEcran
{
    public string Procedure => "PROC_DCA_INJ";
    public string Ecran => "Injonctions comptes annuels";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    private const string Nature = "SDCA";

    // Les exercices a enjoindre du dossier, par date de cloture (TriDateCloture).
    private const string Exercices = $"""
        SELECT xd.Id AS EXRCC_ID_EXRCC, xd.DateCloture AS EXRCC_DATE_CLOTURE, xd.IdDiligence AS EXRCC_ID_DLGRC
        FROM rcs.Dossier AS s JOIN rcs.Exercice AS xd ON {ExerciceAEnjoindreSql}
        WHERE s.Id = @id
        ORDER BY xd.DateCloture, xd.Id
        """;

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // « Facturer les ordonnances » (lot 4 du plan-2e5c5f29) : les lignes « Ordonnance à facturer », facturées comme une MJUD chacune.
        if (geste.Demande.Nom == OrdonnancesPresidentV2.Facturer) return await OrdonnancesPresidentV2.FacturerAsync(geste, Nature, "IDCA", ct);
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser(InjonctionsIsurv.AucunElement);
        var (contexte, refus) = await InjonctionsIsurv.PreparerAsync(geste, Nature, ct);
        if (contexte is null) return refus!;
        // Chaque ligne cochee qui ne s'enjoint pas passe en rouge avec son motif (IssueGeste.Ligne, exigence 3 du plan-0b5d53ce) ; une seule
        // suffit a ce que RIEN ne soit enjoint (bloc 3 de PROC_DCA_INJ.gestes), comme RIG v2 qui s'arrete avant _Traitement.
        var fautives = new List<ChampEnErreur>();
        var dossiers = new List<(InjonctionsIsurv.Dossier Dossier, List<(int Exercice, DateTime Cloture, int Diligence)> Exercices)>();
        foreach (var id in ids)
        {
            if (!id.StartsWith(PrefixeDossier, StringComparison.Ordinal)
                || !int.TryParse(id[PrefixeDossier.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var idDossier))
            {
                fautives.Add(IssueGeste.Ligne(id, $"Seul un dossier à enjoindre s'enjoint : un dépôt ou une injonction déjà émise ne l'est pas ({id})."));
                continue;
            }
            // 3. Encore a enjoindre : ses exercices dans la recherche de l'injonction.
            var exercices = new List<(int, DateTime, int)>();
            await using (var r = await geste.LireAsync(Exercices, ct, [new SqlParameter("@id", idDossier),
                             new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = geste.Maintenant.Date },
                             .. CriteresRelance.ParDefaut.Parametres()]))
                while (await r.ReadAsync(ct))
                    exercices.Add((Convert.ToInt32(r["EXRCC_ID_EXRCC"], CultureInfo.InvariantCulture), (DateTime)r["EXRCC_DATE_CLOTURE"],
                                   Convert.ToInt32(r["EXRCC_ID_DLGRC"], CultureInfo.InvariantCulture)));
            if (exercices.Count == 0)
            {
                string? nom = null;
                await using (var r = await geste.LireAsync("""
                    SELECT s.NumeroGestion, s.Siren, e.Denomination FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
                    WHERE s.Id = @id
                    """, ct, new SqlParameter("@id", idDossier)))
                    if (await r.ReadAsync(ct)) nom = FormeRelance.NomDossier(r);
                fautives.Add(IssueGeste.Ligne(id, nom is null
                    ? $"Dossier introuvable dans la base du greffe ({idDossier})."
                    : $"{nom} : aucun exercice à enjoindre (le dossier n'est plus dans la recherche des injonctions : relance 1 échue, sans dépôt ni injonction)."));
                continue;
            }
            // 4. Son intervenant.
            var (dossier, refusDossier) = await InjonctionsIsurv.DossierAsync(geste, idDossier, ct);
            if (dossier is null) fautives.Add(IssueGeste.Ligne(id, refusDossier!));
            else dossiers.Add((dossier, exercices));
        }
        if (fautives.Count > 0) return IssueGeste.Refuser([.. fautives]);

        var (lot, refusLot) = await InjonctionsIsurv.LotAsync(geste, Nature, dossiers.Sum(d => d.Exercices.Count), ct);
        if (lot is null) return IssueGeste.Refuser(refusLot!);
        var faites = new List<InjonctionsIsurv.Enjointe>();
        var recapitulatif = new List<string[]>();
        var avecChef = contexte.Reglages["CodeChef"] is not null;
        foreach (var (dossier, exercices) in dossiers)
            foreach (var (exercice, cloture, diligence) in exercices)
            {
                var (faite, refusInjonction) = await InjonctionsIsurv.EnjoindreAsync(geste, contexte, dossier, diligence, exercice, cloture, lot.Value, ct);
                if (faite is null) return IssueGeste.Refuser(refusInjonction!);
                faites.Add(faite);
                recapitulatif.Add([faite.Role, dossier.NumeroGestion, dossier.Siren ?? "", dossier.Designation, avecChef ? FormeLigne.Date(cloture) : "",
                                   faite.NumeroFacture]);
            }
        return new IssueGeste.Fait(InjonctionsIsurv.Message(faites, dossiers.Count, contexte.Saisie) + " Récapitulatif des injonctions enregistré sur le poste.",
                                   [.. faites.SelectMany(f => f.Traces)], [.. faites.Select(f => f.IdInstance.ToString(CultureInfo.InvariantCulture))])
        { Fichier = FichierRecapitulatif(geste, recapitulatif, ColonnesRecapitulatif) };
    }

    /// <summary>Les colonnes du tableau du recapitulatif SDCA (PROC_ISURV.cs:850-872), au mot pres.</summary>
    internal static readonly string[] ColonnesRecapitulatif =
        ["Numéro d'instance", "Numéro de gestion", "Numéro de Siren", "Désignation", "Date clôture exercice(s)", "Numéro facture"];

    /// <summary>Les colonnes du tableau du recapitulatif SDBE (le meme Word, sans la cloture d'exercice : hasSdca faux, PROC_ISURV.cs:840, :850).</summary>
    internal static readonly string[] ColonnesRecapitulatifBeneficiaires =
        ["Numéro d'instance", "Numéro de gestion", "Numéro de Siren", "Désignation", "Numéro facture"];

    /// <summary>
    /// Le recapitulatif rendu au POSTE (ResultatGeste.Fichier, un .doc RTF que Word ouvre) : « Injonctions traitées le <date et heure> par <agent>.doc »
    /// (PROC_ISURV.cs:893, le nom que RIG v2 donne au Word). <paramref name="colonnes"/> : celles de la nature.
    /// </summary>
    internal static FichierGeste FichierRecapitulatif(GesteEnCours geste, IReadOnlyList<string[]> lignes, IReadOnlyList<string> colonnes)
    {
        var maintenant = geste.Maintenant;
        var horodatage = maintenant.ToString(CultureInfo.GetCultureInfo("fr-FR")).Replace("/", "-").Replace(":", "-");
        return new FichierGeste($"Injonctions traitées le {horodatage} par {geste.Agent.CompteWindows}.doc", Recapitulatif(maintenant, lignes, colonnes));
    }

    /// <summary>Le recapitulatif des injonctions du <paramref name="jour"/> en RTF : page en paysage, titre gras souligne centre en
    /// en-tete, puis le tableau (en-tete gras centre, une ligne par injonction).</summary>
    // fix-ok: extension, pas un correctif (lot 18, plan-0b5d53ce, 04/12/2026) -- cause mesuree : ce generateur figeait SIX colonnes (largeur 2 600
    // chacune) ; RIG v2 n'en pose que CINQ pour SDBE (PROC_ISURV.cs:837-893, « hasSdca ? 6 : 5 »). Les colonnes sont desormais un parametre.
    internal static string Recapitulatif(DateTime jour, IReadOnlyList<string[]> lignes, IReadOnlyList<string>? colonnes = null)
    {
        colonnes ??= ColonnesRecapitulatif;
        static string Rtf(string texte)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in texte)
                sb.Append(c switch
                {
                    '\\' => @"\\", '{' => @"\{", '}' => @"\}",
                    _ when c > 126 => $@"\u{(short)c}?",
                    _ => c.ToString(),
                });
            return sb.ToString();
        }
        // La largeur d'une page A4 en paysage (16 838 twips moins les marges), partagee par les colonnes : six colonnes SDCA = 2 600 chacune.
        var largeur = 15600 / colonnes.Count;
        string Ligne(IEnumerable<string> cellules, bool entete)
        {
            var sb = new System.Text.StringBuilder(@"\trowd\trgaph70");
            for (var i = 1; i <= colonnes.Count; i++)
                sb.Append($@"\clbrdrt\brdrs\clbrdrl\brdrs\clbrdrb\brdrs\clbrdrr\brdrs\cellx{i * largeur}");
            foreach (var cellule in cellules)
                sb.Append(entete ? $@"\pard\intbl\qc\b {Rtf(cellule)}\b0\cell" : $@"\pard\intbl {Rtf(cellule)}\cell");
            return sb.Append(@"\row").ToString();
        }
        var rtf = new System.Text.StringBuilder(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Arial;}}\paperw16838\paperh11906\landscape\margl720\margr720\fs20");
        rtf.Append($@"{{\header\pard\qc\b\ul {Rtf($"RECAPITULATIF DES INJONCTIONS DU {FormeLigne.Date(jour)}")}\ul0\b0\par}}");
        rtf.Append(@"\pard\par\par\par");
        rtf.Append(Ligne(colonnes, entete: true));
        foreach (var l in lignes) rtf.Append(Ligne(l, entete: false));
        return rtf.Append(@"\pard\par}").ToString();
    }
}
