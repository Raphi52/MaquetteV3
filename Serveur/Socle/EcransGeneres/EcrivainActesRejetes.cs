using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Actes rejetes » (PROC_ACTREJ) : les trois gestes du menu de la ligne de la V2, sur les actes coches. Mode d'emploi :
/// EcrivainEcran.cs ; la liste : LecteurActesRejetes.cs. Plan « RIG v3 100 % fonctionnel », lot 8, 26/11/2026 ; relu contre RIG v2 au
/// lot 49 du plan-0b5d53ce (12/12/2026) : « Envoyer au VGED » ajoute, une ligne refusee ne bloque plus les autres.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_ACTREJ\RESULTATS\OPE_RESULTATS.cs.
///   « Renvoyer a Infogreffe » (_RenvoyerAInfogreffe, l. 112-121) : UPDATE ACTE_DEPOSE SET ACTDP_EDI_INFOGREFFE_Etat_GEIDE =
///   '1' (eEtatDematGed.Prepare, ETAT_TRAITMENT.cs:54), ACTDP_EDI_INFOGREFFE_Image_ATransferer = 1, par acte coche
///   (ACTDP_ID_ACDPS, l. 131-139) ; l'acte repart dans la file d'envoi GEIDE et quitte la liste (RefreshRejets, l. 120).
///   « Annuler le rejet » (_AnnulerRejets, l. 122-130) : UPDATE ... SET ACTDP_EDI_INFOGREFFE_Etat_GEIDE = '99'
///   (eEtatDematGed.AnnulationAmitel, ETAT_TRAITMENT.cs:94, FDDA 17005) ; l'image a transferer n'est pas touchee.
///
/// CONTROLES, avant toute ecriture :
///   1. au moins un acte coche (l. 113, 123 : rien sans selection) ;
///   2. chaque acte coche est un acte de la base encore REJETE (etat 9) : la V2 n'agit que sur les lignes de sa grille, qui
///      ne montre que l'etat 9 (MetierActRejets.cs:81). Un acte deja renvoye ou annule est refuse, rien n'est ecrit ;
///   3. « Annuler le rejet » est reserve a l'equipe Amitel : la V2 n'affiche l'entree qu'a un utilisateur Amitel
///      (OPE_RESULTATS.cs:38-41, Utilisateur.IsUserAmitel). La V2 n'a pas de message (l'entree est cachee) : la V3 refuse en
///      le disant. Le compte V3 porte le meme drapeau (soc.Compte.EstAmitel, repris de UTILISATEUR par RepriseDroits).
///
/// LIGNE PAR LIGNE : la V2 ecrit chaque acte a part et avale l'erreur d'une ligne (catch vide, _ExecuteRequete l. 134-146) -- les autres sont
/// ecrits. La V3 de meme : un acte refuse au controle 2 passe en rouge (IssueGeste.Ligne, ResultatGeste.Erreurs) et les autres s'ecrivent dans
/// la transaction du geste ; tous refuses, rien n'est ecrit. Rien d'autre n'est ecrit par la V2 (ni demande, ni edition, ni journal).
/// Les confirmations de la V2 (« Renvoyer … à Infogreffe ? », « Annuler … ? », l. 69-90) sont celles du descripteur (Surveiller.cs).
/// « Envoyer au VGED » (tsmiSendToVged_Click, FDDA 16659, l. 91-108 ; menu montre sur une seule ligne, cmsListeRejets_Opening l. 52-60) : la
/// V2 ouvre le processus VGED sur le DEPOT de l'acte (colonne du depot) ou sur son DOSSIER ; rien n'est ecrit. La V3 ouvre l'onglet « Dossier
/// RCS » (PROC_VDOSSIER, la GED du dossier) sur la FICHE du dossier du depot, comme les actes web non transmis (EcrivainActesWebNonTransmis.Vged,
/// lot 19) ; une seule ligne cochee, un acte encore rejete, un depot rattache a un dossier (sinon la ligne passe en rouge).
/// Traces : famille « dossier », « a modifie », l'etat GEIDE avant et apres ; « a ouvert », le dossier ouvert (VGED).
/// </summary>
internal sealed class EcrivainActesRejetes : IEcrivainEcran
{
    public string Procedure => "PROC_ACTREJ";
    public string Ecran => "Actes rejetés";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur, au mot pres (le menu de la ligne de la V2, OPE_RESULTATS.Designer.cs).</summary>
    internal const string Renvoyer = "Renvoyer à Infogreffe", Annuler = "Annuler le rejet", EnvoyerVged = EcrivainActesWebNonTransmis.EnvoyerVged;

    /// <summary>Les etats GEIDE ecrits (eEtatDematGed, ETAT_TRAITMENT.cs:54 et :94).</summary>
    internal const string EtatPrepare = "1", EtatAnnulationAmitel = "99";

    internal const string MessageAmitel = "L'annulation d'un rejet est réservée à l'équipe Amitel.";

    private const string Acte = """
        SELECT ad.ACTDP_ID_ACDPS, ad.ACTDP_EDI_INFOGREFFE_Etat_GEIDE AS Etat, p.DPTRC_NUM_DEPOT, p.DPTRC_ID_DPTRC, s.Id AS IdDossier, s.NumeroGestion
        FROM v2.ACTE_DEPOSE AS ad JOIN v2.DEPOT_RCS AS p ON p.DPTRC_ID_DPTRC = ad.ACTDP_ID_DPTRC
        OUTER APPLY (SELECT TOP (1) d.Id, d.NumeroGestion FROM rec.ActionRegistre AS a JOIN rec.DossierRcs AS d ON d.Id = a.IdDossier
                     WHERE a.IdDepot = p.DPTRC_ID_DPTRC ORDER BY a.Id) AS s
        WHERE ad.ACTDP_ID_ACDPS = @id
        """;

    private sealed record Ligne(int Id, string Depot, int? IdDossier, string NumeroGestion);

    internal const string UnSeulVged = "« Envoyer au VGED » n'ouvre la GED que d'un acte à la fois : cochez un seul acte, comme RIG v2 (menu d'une seule ligne choisie).";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (Renvoyer or Annuler or EnvoyerVged)) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        // 1. Une selection (une seule pour la GED).
        if (ids.Length == 0) return IssueGeste.Refuser("Aucun acte coché : rien n'est fait.");
        if (nom == EnvoyerVged && ids.Length != 1) return IssueGeste.Refuser(UnSeulVged);
        // 3. L'annulation, reservee a l'equipe Amitel.
        if (nom == Annuler && !geste.Agent.EstAmitel) return IssueGeste.Refuser(MessageAmitel);

        // 2. Chaque acte, encore rejete ; une ligne refusee passe en rouge et n'empeche pas les autres (_ExecuteRequete, l. 134-146).
        var lignes = new List<Ligne>();
        var refus = new List<ChampEnErreur>();
        foreach (var id in ids)
        {
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            {
                refus.Add(IssueGeste.Ligne(id, $"Acte introuvable dans la base du greffe ({id})."));
                continue;
            }
            Ligne? l = null;
            var etat = "";
            await using (var r = await geste.LireAsync(Acte, ct, new SqlParameter("@id", n)))
                if (await r.ReadAsync(ct))
                {
                    etat = FormeLigne.Texte(r, "Etat");
                    l = new Ligne(n, FormeLigne.Texte(r, "DPTRC_NUM_DEPOT"), r["IdDossier"] is int d ? d : null, FormeLigne.Texte(r, "NumeroGestion"));
                }
            if (l is null) refus.Add(IssueGeste.Ligne(id, $"Acte introuvable dans la base du greffe ({id})."));
            else if (etat != LecteurActesRejetes.EtatRejete)
                refus.Add(IssueGeste.Ligne(id, $"L'acte {id} du dépôt {l.Depot} n'est plus rejeté : il a déjà été renvoyé ou annulé."));
            else lignes.Add(l);
        }
        if (lignes.Count == 0) return IssueGeste.Refuser([.. refus]);
        if (nom == EnvoyerVged) return Vged(lignes[0]);

        var nouvelEtat = nom == Renvoyer ? EtatPrepare : EtatAnnulationAmitel;
        var traces = new List<TraceGeste>();
        foreach (var l in lignes)
        {
            if (nom == Renvoyer)
                await geste.EcrireAsync("""
                    UPDATE v2.ACTE_DEPOSE SET ACTDP_EDI_INFOGREFFE_Etat_GEIDE = @etat, ACTDP_EDI_INFOGREFFE_Image_ATransferer = 1
                    WHERE ACTDP_ID_ACDPS = @id
                    """, ct, new SqlParameter("@etat", nouvelEtat), new SqlParameter("@id", l.Id));
            else
                await geste.EcrireAsync("UPDATE v2.ACTE_DEPOSE SET ACTDP_EDI_INFOGREFFE_Etat_GEIDE = @etat WHERE ACTDP_ID_ACDPS = @id", ct,
                    new SqlParameter("@etat", nouvelEtat), new SqlParameter("@id", l.Id));
            traces.Add(new TraceGeste("dossier", $"l'acte déposé {l.Id} du dépôt {l.Depot}",
                (l.IdDossier ?? l.Id).ToString(CultureInfo.InvariantCulture), "a modifie",
                new Dictionary<string, string> { ["Etat GEIDE"] = "9 (rejeté par Infogreffe)" },
                new Dictionary<string, string>
                {
                    ["Etat GEIDE"] = nom == Renvoyer ? "1 (à renvoyer à Infogreffe)" : "99 (rejet annulé par Amitel)",
                }));
        }
        var n2 = lignes.Count;
        var message = nom == Renvoyer
            ? $"{(n2 > 1 ? $"{n2} actes déposés renvoyés" : "Acte déposé renvoyé")} à Infogreffe : {(n2 > 1 ? "ils repartent" : "il repart")} dans la file d'envoi."
            : $"{(n2 > 1 ? $"{n2} rejets annulés" : "Rejet annulé")}.";
        if (refus.Count > 0) message += refus.Count > 1 ? $" {refus.Count} lignes refusées en rouge : rien n'est écrit pour elles." : " 1 ligne refusée en rouge : rien n'est écrit pour elle.";
        return new IssueGeste.Fait(message, [.. traces], [.. lignes.Select(l => l.Id.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. refus] };
    }

    /// <summary>tsmiSendToVged_Click (OPE_RESULTATS.cs:91-108) : la GED du depot de l'acte s'ouvre dans l'onglet « Dossier RCS », sur la fiche de son
    /// dossier ; rien n'est ecrit hors du journal des gestes. Un depot sans dossier : la ligne passe en rouge.</summary>
    private static IssueGeste Vged(Ligne l)
    {
        var id = l.Id.ToString(CultureInfo.InvariantCulture);
        if (l.IdDossier is not { } idDossier)
            return IssueGeste.Refuser(IssueGeste.Ligne(id, $"Le dépôt {l.Depot} de l'acte {id} n'est rattaché à aucun dossier RCS : aucune GED n'est ouverte."));
        var dossier = FormeLigne.NumeroGestion(l.NumeroGestion);
        return IssueGeste.OuvrirEcran($"GED du dépôt {l.Depot} ouverte dans l'onglet « Dossier RCS », sur le dossier {dossier}.", [id],
            new OuvertureEcran(EcrivainActesWebNonTransmis.EcranGed, LecteurDossierRcs.GroupeDossier, $"D-{idDossier.ToString(CultureInfo.InvariantCulture)}", $"Dossier {dossier}"),
            new TraceGeste("dossier", $"la GED de l'acte déposé {id} du dépôt {l.Depot}", idDossier.ToString(CultureInfo.InvariantCulture), "a ouvert", null,
                new Dictionary<string, string> { ["Écran ouvert"] = "Dossier RCS", ["Dossier"] = dossier }));
    }
}
