using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurDroitsExpresso;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Droits Expresso » (PROC_GESTDROITSEXP) : VALIDER les menus d'Expresso d'un compte, depuis sa fiche (une case par menu), ou les COPIER d'un
/// autre compte. Mode d'emploi : EcrivainEcran.cs ; les lignes et la fiche : LecteurDroitsExpresso.cs. Lot 15 du plan-0b5d53ce (04/12/2026,
/// conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmDroitsGestion.frm :
///   - cmdValider_Click (:613-627) : « DELETE FROM EXPRESSO_DROITS WHERE EXPDR_ID_UTLST = … » puis un « INSERT INTO EXPRESSO_DROITS
///     (EXPDR_ID_EXPME, EXPDR_ID_UTLST) » par menu coché ;
///   - Command2_Click (:648-672), « Copie de profil » : les cases prennent les menus du compte choisi dans cboUtlstCopie (« Confirmez-vous la
///     copie des droits de l'utilisateur X ? »), puis Valider les écrit. Ici le compte modèle se saisit dans « Copie › Copier les droits du
///     compte » ; les cases changées dans la même fiche s'appliquent PAR-DESSUS la copie (la V2 : copier, ajuster, valider).
/// ECRITURE : la V3 tient ces droits dans soc.CompteFonction (droits directs, origine « comptabilite » : SOC-002) ; seuls les menus CHANGÉS
///   s'écrivent, par la porte du socle GesteEnCours.ChangerMenusComptabiliteAsync (journal des droits « menu CODE », événement 130), et la recopie
///   les réécrit dans EXPRESSO_DROITS de la V2 (DroitsRecopies.cs). Les règles de la V3 sur les droits (SOC-005, ServiceComptes.RoleAsync),
///   contrôlées AVANT, EN ROUGE : un agent hors Amitel ne change pas les droits d'un compte Amitel ou administrateur (la ligne du compte) ; un
///   menu dont la fonction est réservée à Amitel ou aux administrateurs n'est pas attribuable par lui (« Le menu « X » n'est pas attribuable par
///   ce compte. », sur sa case) ; un menu sans fonction dans RIG v2 ne se donne pas (sa case) ; un compte modèle inconnu ou le compte lui-même
///   (le champ de la copie).
/// NON REPRIS (nommés) : la case « Alerte » (chkAlerte, :628-639 : PARAMETRE_UTILISATEUR « ExpressoAlerte », le rappel hebdomadaire que le
///   programme VB6 Expresso affiche à son ouverture, ModGeneral.bas:2506-2520) -- une préférence de l'agent pour un programme que la V3 ne lance
///   pas ; « Synchro » et « Favoris de l'accueil » (cmdSynchro_Click, cmdFavAccueil_Click), réservés au super-administrateur d'Amitel
///   (Form_Load :687-690), qui recopient les droits vers la base d'un AUTRE greffe et des favoris depuis RIG_DEV : hors de la base du greffe.
/// TRACE : famille « compte », « a modifie », les menus du compte avant et après.
/// </summary>
internal sealed class EcrivainDroitsExpresso : IEcrivainEcran
{
    public string Procedure => "PROC_GESTDROITSEXP";
    public string Ecran => "Droits Expresso";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    internal const string MessageNonGerable = "Seul un agent d'Amitel change les droits d'un compte Amitel ou administrateur.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (!int.TryParse(id, out var idCompte)) return IssueGeste.Refuser($"Compte inconnu : « {id} ».");
        string compte;
        bool amitel, administrateur;
        await using (var cmd = new SqlCommand("SELECT CompteWindows, EstAmitel, EstAdministrateur FROM soc.Compte WHERE Id = @id", geste.Base, geste.Transaction))
        {
            cmd.Parameters.Add(new SqlParameter("@id", System.Data.SqlDbType.Int) { Value = idCompte });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser($"Compte inconnu : « {id} ».");
            (compte, amitel, administrateur) = (r.GetString(0), r.GetBoolean(1), r.GetBoolean(2));
        }
        // SOC-002 CA03 (OPE_EDITION_UTILISATEUR.cs:301) : la ligne du compte en rouge.
        if (!geste.Agent.EstAmitel && (amitel || administrateur))
            return IssueGeste.Refuser(IssueGeste.Ligne(id, $"Le compte {compte} est un compte {(amitel ? "Amitel" : "administrateur")} : {MessageNonGerable}"));

        var fonctions = await FonctionsAsync(geste.Base, geste.Transaction, ct);
        var avant = await DroitsAsync(geste.Base, geste.Transaction, idCompte, ct);
        var voulus = new HashSet<string>(avant, StringComparer.OrdinalIgnoreCase);
        var erreurs = new List<ChampEnErreur>();

        // Command2_Click : la copie d'un autre compte remplace les cases.
        string? modele = null;
        if (geste.Valeur(SectionCopie, ChampCopie)?.Trim() is { Length: > 0 } saisi)
        {
            int? idModele = null;
            await using (var cmd = new SqlCommand("SELECT Id, CompteWindows FROM soc.Compte WHERE CompteWindows = @c", geste.Base, geste.Transaction))
            {
                cmd.Parameters.Add(new SqlParameter("@c", System.Data.SqlDbType.NVarChar, 35) { Value = saisi });
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct)) (idModele, modele) = (r.GetInt32(0), r.GetString(1));
            }
            if (idModele is null) erreurs.Add(IssueGeste.Champ(SectionCopie, ChampCopie, $"Aucun compte « {saisi} » dans ce greffe."));
            else if (idModele == idCompte) erreurs.Add(IssueGeste.Champ(SectionCopie, ChampCopie, $"Le compte {compte} ne copie pas ses propres droits : choisissez un autre compte."));
            else
            {
                voulus.Clear();
                voulus.UnionWith((await DroitsAsync(geste.Base, geste.Transaction, idModele.Value, ct)).Where(f => Menus.Any(m => m.Fonction.Equals(f, StringComparison.OrdinalIgnoreCase) && Modifiable(m, fonctions))));
            }
        }

        // Les cases changées (cmdValider_Click : la liste entière), par-dessus la copie.
        foreach (var m in Menus)
        {
            if (geste.Valeur(m.Onglet, m.Libelle) is not { } saisie) continue;
            if (CriteresConsultation.OuiNon(saisie.Trim().Length == 0 ? "non" : saisie) is not { } coche)
            {
                erreurs.Add(IssueGeste.Champ(m.Onglet, m.Libelle, $"{m.Libelle} est une case : « oui » ou vide, pas « {saisie.Trim()} »."));
                continue;
            }
            if (coche == voulus.Contains(m.Fonction)) continue;
            if (!Modifiable(m, fonctions))
            {
                erreurs.Add(IssueGeste.Champ(m.Onglet, m.Libelle, fonctions.ContainsKey(m.Fonction)
                    ? $"Le menu « {m.Libelle} » ({m.Cle}) donne une fonction de l'ancien système : il ne se donne pas par Expresso."
                    : $"Le menu « {m.Libelle} » ({m.Cle}) n'a aucune fonction dans RIG v2 (PROCESSUS_ET_FONCTIONALITE) : la V3 ne tient pas ce droit."));
                continue;
            }
            if (coche) voulus.Add(m.Fonction); else voulus.Remove(m.Fonction);
        }

        // Ce qui change, et la règle de SOC-005 sur chaque menu (Appelant.Voit) : sa case en rouge.
        var changes = Menus.Where(m => voulus.Contains(m.Fonction) != avant.Contains(m.Fonction)).DistinctBy(m => m.Fonction, StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var m in changes)
            if (fonctions.TryGetValue(m.Fonction, out var f) && !geste.Agent.Voit(f.ReserveAmitel, f.ReserveAdministrateur))
                erreurs.Add(IssueGeste.Champ(m.Onglet, m.Libelle, $"Le menu « {m.Libelle} » n'est pas attribuable par ce compte."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (changes.Length == 0)
            return IssueGeste.Refuser($"Rien à enregistrer : les droits Expresso du compte {compte} ne changent pas.");

        await geste.ChangerMenusComptabiliteAsync(idCompte,
            [.. changes.Select(m => new GesteEnCours.MenuComptabilite(m.Fonction, m.Detail, voulus.Contains(m.Fonction)))], Ecran, ct);
        var ajouts = changes.Where(m => voulus.Contains(m.Fonction)).Select(m => m.Cle).ToArray();
        var retraits = changes.Where(m => !voulus.Contains(m.Fonction)).Select(m => m.Cle).ToArray();
        var apres = Menus.Where(m => voulus.Contains(m.Fonction)).Select(m => m.Cle).Distinct().ToArray();
        return IssueGeste.Ecrit(
            $"Droits Expresso du compte {compte} enregistrés{(modele is null ? "" : $", copiés du compte {modele}")} : " +
            string.Join(" ; ", new[] { ajouts.Length > 0 ? $"donnés : {string.Join(", ", ajouts)}" : "", retraits.Length > 0 ? $"retirés : {string.Join(", ", retraits)}" : "" }
                .Where(s => s.Length > 0)) + ".",
            [id],
            new TraceGeste("compte", $"les menus Expresso du compte {compte}", id, "a modifie",
                new { menus = Menus.Where(m => avant.Contains(m.Fonction)).Select(m => m.Cle).Distinct() }, new { menus = apres }));
    }
}
