using System.Data.SqlTypes;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Releve de compte » (PROC_RELCLI) : « Valider les soldes » sur les comptes coches, et les releves qui en sortent. Mode d'emploi :
/// EcrivainEcran.cs ; la liste : LecteurRelevesClients.cs. Plan « RIG v3 100 % fonctionnel », lot 12 (soldes) puis lot 21 (releves, 04/12/2026).
///
/// SOURCE (ancien RIG) : PROC_RELCLI.DoVerifier puis DoValider (D:\RigApplication\Source\RIG\DLL\Processus\PROC_RELCLI\PROC_RELCLI.cs
/// :70-124, :161-251, :303-546 ; Detail OPE de proc_relcli.md:111-205). Les CONTROLES, dans l'ordre de la V2 (chacun son message, au mot pres) :
///   1. le droit comptable : un des ROLES de l'agent porte la fonction EXPCOMPTA (:72, roles seuls : HabilitationRoleUserProcessus),
///      sinon « Droits insuffisants » (:73). Dans la V3 : soc.CompteRole joint a soc.RoleFonction (reprise des HABILIT_*) ;
///   2. au moins un compte coche (:75-76) ;
///   3. la periode de l'etape Edition : debut au 1er de son mois, fin au dernier jour de son mois (OPE_EDITION.cs:120, :126), par
///      defaut le mois precedent (DoInitZoneSaisie, :96-97) ; debut apres la fin : refus, le champ « Date de début » en rouge (:78-79).
/// Puis les ECRITURES, dans la transaction du geste :
///   a. LES EXCLUSIONS (PROC_RELCLI.cs:84-94, MetierReleveClient.cs:1138-1186), lues AVANT toute ecriture : un compte CREDITEUR SANS
///      MOUVEMENT (option « Inclure les créditeurs sans mouvement » decochee : RIG v2 la coche par defaut) ou SOLDE A LA FIN DE LA PERIODE
///      (option « Exclure les soldés en fin de période » cochee) est ECARTE : ni solde, ni releve. Le createur prime, comme dans la V2.
///      Les exclusions valent pour la completion ET pour les releves (ClientsACompleter, _clientsExclus) ;
///   b. COMPLETION des soldes anterieurs des comptes RETENUS (MetierReleveClient.CreerSoldesPrecedentsSiNecessaire, :573-600) : un compte
///      qui a un solde ET une ecriture (facture, ventilation) d'un mois anterieur a son plus ancien solde recoit un solde par mois, a
///      rebours jusqu'au mois de sa premiere ecriture : solde du mois = solde suivant + factures TTC - ventilations sur [mois, date du
///      solde suivant[, arrondi a 2 decimales (:594). Toujours faite, periode achevee ou non (PROC_RELCLI.cs:165-170) ;
///   c. VALIDATION de la periode, seulement si sa fin precede le 1er du mois courant (:198 ; sinon l'avertissement de :81-82) : la limite =
///      le 1er du mois de la plus petite date entre la fin de periode, la premiere facture et le premier encaissement NON comptabilises a
///      cette date (GetBlockingUncomptaItems, :131-134 : FACTU_DATE_COMPTABILISATION et ENCMT_DATE_COMPTABILISATION vides, ENCMT_REMIS vide ;
///      Facture.cs:438-442, Encaissement.cs:201-205), chaque piece bloquante nommee par l'avertissement de la V2 (:106-120) ; pour TOUS les
///      comptes actifs C hors PC (GetClientsPourValidationPeriode, MetierReleveClient.cs:649-662 -- pas la seule selection), de la date de
///      depart (_GetActualStartingDate, PROC_RELCLI.cs:323-336) jusqu'a la limite, un solde par mois (:222-229) = Client.SoldeClient
///      (Client.cs:1181-1195) : dernier solde + ventilations - factures TTC sur [date du dernier solde, mois[, arrondi a 2 decimales ;
///      sans solde, ventilations - factures depuis 1900 ;
///   d. LES RELEVES DES COMPTES RETENUS (PROC_RELCLI.cs:796-850, DoGenererLesEditions, lance par base.DoValider, :538) : une demande du
///      processus (DMND_ID_DMND_DEMANDE), puis UNE demande d'edition par compte (EMISSION_SIMPLE, libelle « Édition du client {Nom} de {mois}
///      à {mois} », PROC_RELCLI.cs:808). PAR COURRIEL si les trois conditions sont reunies : adresse valide (RegEx.Email), option cochee,
///      modele EMAIL_MODEL « RELCLI » present (PROC_RELCLI.cs:815-826) : DEMANDE_EDITION_EMAIL (sujet et corps du modele, « * » remplace par
///      « {abrégé} arrêté au {date de fin} »), phase G, sans impression. Sinon POUR IMPRESSION : phase P, impression (:827-843).
///      La V3 pose les demandes ; elle ne rend PAS le PDF du releve ni son archivage GED (DMNED_NUM_DOCUMENT_EDITION) : c'est le service
///      d'edition, qui lit la file (SERVICES EXTERNES du plan).
/// Montants en decimal exact (money) : la V2 les relit en double avant de les remettre en decimal (Client.cs:1209, :1230) ; pour des
/// montants au centime, le resultat est le meme. Un compte sans aucune date de depart n'est pas valide, il est nomme (la V2 partirait
/// du 01/01/1800, DBDateTime.ValeurNull, DBObject.cs:531). La V2 traite chaque compte a part (un echec est journalise et nomme au bilan, :232-247) ;
/// la V3 ecrit tout ou rien, dans la transaction du geste. Ordre des soldes a date egale : la V2 lit TOP 1 sans cle de departage
/// (ClientSolde.cs:35-36, :45-46, limite nommee par proc_relcli.md:181) ; la V3 departage par CLISO_ID_CLISO.
/// LE BOUTON « Édition » de la phase Saisie (PROC_RELCLI.cs:725) est « Éditer les relevés » : les relevés des comptes cochés, sans solde.
/// NON REPRIS (nomme) : l'aperçu
/// unitaire ; l'export Excel ; la question de confirmation de l'envoi par mail (proc_relcli.md:603) ; le type de relevé (par solde ou par
/// anticipation), le relevé synthétique et la lettre, qui reglent le rendu Crystal ; le tableau d'edition de validation (la V2 persiste les
/// impressions apres ce tableau, la V3 les ecrit avec le geste) ; le rendu du releve (service d'edition).
/// « Solde Retro » (frmReleveCompte.frm:1815 : recalcul des douze derniers mois de CLIENT_SOLDE, visible du seul super-administrateur,
/// frmReleveCompte.frm:2077) : non repris, a confier au chef.
/// </summary>
internal sealed class EcrivainRelevesClients : IEcrivainEcran
{
    public string Procedure => "PROC_RELCLI";
    public string Ecran => "Relevé de compte";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    // « Éditer les relevés » : le bouton « Édition » de la phase Saisie (PROC_RELCLI.cs:725) ; les relevés des comptes cochés, sans soldes.
    internal const string Valider = "Valider les soldes", Editer = "Éditer les relevés", DateDebut = "Date de début", DateFin = "Date de fin";

    // Les cases de « Options du relevé » (OPE_EDITION.cs, _opeOptions). « Inclure les créditeurs sans mouvement » : RIG v2 la coche par defaut
    // (WillExcludeClientsCrediteurs, proc_relcli.md:548-560) ; le socle ne pose pas de case cochee au depart : la case est donc nommee dans le
    // sens inverse, et decochee elle exclut comme la V2.
    internal const string EnvoiMail = "Envoi par mail si possible", InclureCrediteurs = "Inclure les créditeurs sans mouvement",
                          ExclureSoldes = "Exclure les soldés en fin de période";

    // Le modele de courriel des releves : EMAIL_MODEL de type RELCLI (PROC_RELCLI.cs:33).
    internal const string TypeModele = "RELCLI";

    // Les messages de la V2 (PROC_RELCLI.cs:73, :76, :79, :82), titre et detail reunis sur une ligne (l'ecran et le banc lisent une ligne).
    internal const string DroitsInsuffisants = "Droits insuffisants : seul un utilisateur ayant les droits comptables peut effectuer cette opération. " +
                                               "Si la validation de cette période est nécessaire, demandez à votre comptable d'effectuer l'opération.";
    internal const string SelectionVide = "Sélection de clients à éditer vide : aucun client n'est sélectionné dans la liste. Sélectionnez au moins un client.";
    internal const string DatesInversees = "La date de début est ultérieure à la date de fin. Veuillez corrigez votre saisie.";
    internal const string PeriodeEnCours = "La période sélectionnée n'est pas encore achevée.";

    // RegEx.Email (Outils\DLL\RigTools\TOOLS\RegEx.cs:19-21), tel quel : une adresse simple, ou « Nom <adresse> ».
    private const string CourrielValide = @"^([a-zA-Z0-9_+\-]+(\.[a-zA-Z0-9_+\-]+)*)@(([a-zA-Z0-9]+[\.\-_])+[a-zA-Z]+)$|^[^;<]*<([a-zA-Z0-9_+\-]+(\.[a-zA-Z0-9_+\-]+)*)@(([a-zA-Z0-9]+[\.\-_])+[a-zA-Z]+)>$";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");
    private static string Mois(DateTime d) => d.ToString("MMMM yyyy", Francais);
    private static DateTime PremierDuMois(DateTime d) => new(d.Year, d.Month, 1);

    // fix-ok: cause MESUREE sur le lot 21 (critère « relevé d'un client » : la capture ne montrait aucun relevé) : le seul geste accepté était
    // « Valider les soldes » (« Geste inconnu » pour tout autre nom) ; le bouton « Édition » seul de la phase Saisie (PROC_RELCLI.cs:725) manquait.
    // Ajouté par « Éditer les relevés » : même étape de relevés, sans droit comptable, complétion ni validation des soldes.
    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is not (Valider or Editer)) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu du relevé de compte.");
        // « Éditer les relevés » ne pose aucun solde : il saute le droit comptable, la complétion et la validation, et l'identifiant RIG v2
        // de l'agent (qui porte un solde). Le reste (périodes, exclusions, demandes, relevés, bilan) est celui de « Valider les soldes ».
        var valider = geste.Demande.Nom == Valider;

        // 1. Le droit comptable, par les roles de l'agent (PROC_RELCLI.cs:72).
        if (valider)
        {
            await using (var r = await geste.LireAsync("""
                SELECT COUNT(*) FROM soc.CompteRole AS cr JOIN soc.RoleFonction AS rf ON rf.Role = cr.Role
                WHERE cr.IdCompte = @agent AND rf.Fonction = 'EXPCOMPTA'
                """, ct, new SqlParameter("@agent", geste.Agent.Id)))
            {
                await r.ReadAsync(ct);
                if (r.GetInt32(0) == 0) return IssueGeste.Refuser(DroitsInsuffisants);
            }
        }

        // 2. Les comptes coches (:75-76), lus dans la base.
        var ids = geste.Demande.Ids.Select(i => int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
                                   .Where(n => n > 0).Distinct().ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser(SelectionVide);

        // 3. La periode (OPE_EDITION.cs:96-97, :120, :126) ; debut apres la fin (:78-79) : le champ « Date de début » part en rouge.
        var aujourdhui = geste.Maintenant.Date;
        var debut = PremierDuMois(CriteresConsultation.Date(geste.Demande.Valeurs.GetValueOrDefault(DateDebut)) ?? PremierDuMois(aujourdhui).AddMonths(-1));
        var finSaisie = CriteresConsultation.Date(geste.Demande.Valeurs.GetValueOrDefault(DateFin)) ?? PremierDuMois(aujourdhui).AddDays(-1);
        var fin = PremierDuMois(finSaisie).AddMonths(1).AddDays(-1);
        if (debut > fin) return IssueGeste.Refuser(DatesInversees, [new ChampEnErreur(DateDebut, DatesInversees)]);

        // L'identifiant RIG v2 de l'agent : un solde valide porte son utilisateur. Lu AVANT toute écriture, et seulement pour « Valider les soldes » (0 sinon, jamais lu).
        // fix-ok: cause MESUREE au build (fichier touché puis compiler.ps1 : 2 x CS8629, lignes 161 et 195) : le contrôle « agent is null » était lié au seul
        // drapeau valider, que le compilateur ne relie pas à la lecture agent.Value ; l'identifiant est désormais lu une fois, dans ce bloc.
        var agentV2 = 0;
        if (valider)
        {
            if (await AgentV2Async(geste, ct) is not { } idV2)
                return IssueGeste.Refuser("Votre compte n'a pas d'identifiant RIG v2 (soc.Compte.IdV2) : un solde validé porte son utilisateur. Rien n'est enregistré.");
            agentV2 = idV2;
        }

        // 4. Les options du releve (OPE_EDITION.cs, « Options du relevé »).
        var envoi = Vrai(geste, EnvoiMail);
        var inclure = Vrai(geste, InclureCrediteurs);
        var exclureSoldes = Vrai(geste, ExclureSoldes);

        // 5. Les comptes coches et leurs exclusions, lus AVANT toute ecriture (_VerifierLaComptabilite, PROC_RELCLI.cs:84-94).
        var retenus = new List<Compte>();
        var ecartes = new List<(Compte Client, string Motif)>();
        foreach (var client in await ComptesAsync(geste, $"cl.Id IN ({string.Join(", ", ids)})", aujourdhui, ct))
        {
            if (await MotifEcartAsync(geste, client, debut, fin, inclure, exclureSoldes, ct) is { } motif) ecartes.Add((client, motif));
            else retenus.Add(client);
        }

        // 6. La demande du processus (Processus.demande de RIG v2, DMND_ID_DMND_DEMANDE), creee AVANT toute ecriture, et seulement si un releve part.
        int? demande = null;
        if (retenus.Count > 0)
        {
            var (idDemande, _, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, Procedure, null, ct);
            if (refus is not null) return IssueGeste.Refuser(refus);
            demande = idDemande;
        }

        var traces = new List<TraceGeste>();
        var bilan = new StringBuilder();

        if (valider)
        {
            // a. Completion des soldes anterieurs des comptes RETENUS (:165-196).
            var completes = 0;
            foreach (var client in retenus)
            {
                var soldes = await CompletionAsync(geste, client, ct);
                if (soldes.Count == 0) continue;
                await InsererSoldesAsync(geste, client.Id, soldes, agentV2, ct);
                completes += soldes.Count;
                traces.Add(Trace(client, soldes, "completion des soldes anterieurs"));
            }
            if (completes > 0) bilan.Append($"{completes} solde{(completes > 1 ? "s" : "")} antérieur{(completes > 1 ? "s" : "")} complété{(completes > 1 ? "s" : "")} sur les comptes cochés. ");

            // b. La validation, seulement sur une periode achevee (:81-82, :198) : sinon les soldes restent en l'etat, et les releves partent quand meme.
            if (fin >= PremierDuMois(aujourdhui))
            {
                bilan.Append($"{PeriodeEnCours} Les soldes ne sont pas validés. ");
            }
            else
            {
                var limite = fin;
                var (facture, encaissement) = await PiecesBloquantesAsync(geste, fin, ct);
                var limiteF = facture?.Date ?? aujourdhui;
                var limiteE = encaissement?.Date ?? aujourdhui;
                limite = new[] { limiteE, limiteF, fin }.Min();
                var avertissement = "";
                // :106-120 : la facture d'abord, puis l'encaissement -- la V2 compare la limite a chacune (else if).
                if (limite == limiteF && facture is { } f)
                    avertissement = $"La facture {f.Numero} du {f.Date:dd/MM/yyyy} n'est pas comptabilisée. La validation ne pourra pas continuer après {Mois(PremierDuMois(limite).AddMonths(-1))}.";
                else if (limite == limiteE && encaissement is { } e)
                    avertissement = $"L'encaissement numéro {e.Numero} du {e.Date:dd/MM/yyyy} n'est pas compatibilisé. La validation ne pourra pas continuer après {Mois(PremierDuMois(limite).AddMonths(-1))}.";
                limite = PremierDuMois(limite);

                var valides = 0;
                var comptes = 0;
                var enErreur = new List<string>();
                foreach (var client in await ComptesAsync(geste, "cl.Type = 'C' AND cl.EstComptePc = 0 AND cl.Statut = 'A'", aujourdhui, ct))
                {
                    if (client.Depart is not { } depart) { enErreur.Add(client.Abrege); continue; }
                    if (depart.AddMonths(1) > limite) continue;
                    var soldes = await ValidationAsync(geste, client, depart, limite, ct);
                    await InsererSoldesAsync(geste, client.Id, soldes, agentV2, ct);
                    valides += soldes.Count;
                    comptes++;
                    traces.Add(Trace(client, soldes, "validation de la periode"));
                }
                if (avertissement.Length > 0) bilan.Append(avertissement).Append(' ');
                bilan.Append(valides == 0
                    ? $"Aucun solde à valider : les comptes actifs sont déjà validés jusqu'à {Mois(limite.AddMonths(-1))}."
                    : $"{valides} solde{(valides > 1 ? "s" : "")} mensuel{(valides > 1 ? "s" : "")} validé{(valides > 1 ? "s" : "")} pour {comptes} compte{(comptes > 1 ? "s" : "")} actif{(comptes > 1 ? "s" : "")}, " +
                      $"jusqu'à {Mois(limite.AddMonths(-1))}.");
                // Un compte sans aucune date de depart (ni solde, ni ecriture, ni date de modification) : la V2 lit CLIEN_DATE_DERNIERE_MODIF
                // vide comme DBDateTime.ValeurNull, le 01/01/1800 (RigTools\SQL\DBObject.cs:531), et validerait un solde a 0 par mois depuis
                // 1800. La V3 ne reprend pas ce defaut : elle nomme ces comptes, comme le bilan des comptes en echec de la V2 (:243-247).
                if (enErreur.Count > 0)
                    bilan.Append($" {enErreur.Count} compte{(enErreur.Count > 1 ? "s" : "")} actif{(enErreur.Count > 1 ? "s" : "")} sans aucune date de départ " +
                                 $"(ni solde, ni écriture, ni date de modification) non validé{(enErreur.Count > 1 ? "s" : "")} : {string.Join(", ", enErreur)} " +
                                 "(RIG v2 les ferait partir du 01/01/1800).");
            }
        }

        // c. Les releves des comptes RETENUS (PROC_RELCLI.cs:796-850) : une demande d'edition par compte. Par courriel si les trois conditions
        //    sont reunies (adresse valide, option cochee, modele RELCLI), sinon pour impression (phase P, :827-843).
        var modele = retenus.Count > 0 ? await ModeleRelevesAsync(geste, ct) : null;
        var courriels = 0;
        var impressions = 0;
        var sansModele = 0;
        var sansAdresse = 0;
        foreach (var client in retenus)
        {
            var libelle = $"Édition du client {client.Nom} de {Mois(DebutLibelle(client, debut))} à {Mois(fin)}";
            var adresse = client.Email;
            var parCourriel = envoi && modele is not null && adresse.Length > 0 && Regex.IsMatch(adresse, CourrielValide);
            if (parCourriel && modele is { } m)
            {
                var corps = m.Corps.Replace("*", $"{client.Abrege} arrêté au {fin.ToString("dd/MM/yyyy", Francais)}");
                var edition = await EditionsV2.DemandeEditionAsync(geste, demande, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle,
                    null, null, null, null, ct, new Dictionary<string, object?>
                    {
                        ["DMNED_LIBELLE_SOURCE"] = "Rapport", ["DMNED_IMPRESSION"] = false, ["DMNED_PHASE_TRAITEMENT"] = "G",
                        ["DMNED_EMAIL_TYPE"] = TypeModele, ["DMNED_EMAIL_SUJET"] = m.Sujet, ["DMNED_EMAIL_CORPS"] = corps,
                        ["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = adresse,
                    });
                // DemandeEditionEmail.CreateDemandeEditionEmail (DemandeEditionEmail.cs:242-270) : le FROM, la copie et le format viennent du modele.
                await geste.InsererAsync("v2.DEMANDE_EDITION_EMAIL", "DMEEE_ID_DMEEE", new Dictionary<string, object?>
                {
                    ["DMEEE_ID_DMNED"] = edition, ["DMEEE_TO"] = adresse, ["DMEEE_FROM"] = m.From, ["DMEEE_SUJET"] = m.Sujet,
                    ["DMEEE_CORPS"] = corps, ["DMEEE_CORPS_HTML"] = m.CorpsHtml, ["DMEEE_COPY_TO"] = m.CopieA,
                    ["DMEEE_TYPE"] = TypeModele, ["DMEEE_DATE_CREATION"] = geste.Maintenant,
                    ["DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE"] = false,
                }, ct);
                courriels++;
            }
            else
            {
                await EditionsV2.DemandeEditionAsync(geste, demande, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle,
                    null, null, null, null, ct, new Dictionary<string, object?>
                    {
                        ["DMNED_LIBELLE_SOURCE"] = "Rapport", ["DMNED_IMPRESSION"] = true, ["DMNED_PHASE_TRAITEMENT"] = "P",
                    });
                impressions++;
                if (envoi) { if (modele is null) sansModele++; else sansAdresse++; }
            }
            // fix-ok: cause mesurée au banc (EcransGeneresBaseCheck, PROC_RELCLI.gestes bloc 3 : 500, « InvalidOperationException : verbe « a créé »
            // absent du journal des gestes (a cree, a modifie, a desactive, a supprime, a valide, a ouvert) ») : les verbes du journal sont des
            // cles SANS accent (JournalGestes.Verbes, EcrivainEcran.cs:457) ; une demande d'édition créée par le geste est « a cree ».
            traces.Add(new TraceGeste("client", $"le compte {client.Abrege}", client.Id.ToString(CultureInfo.InvariantCulture), "a cree",
                null, new { Quoi = "demande d'édition du relevé", Mode = parCourriel ? "courriel" : "impression", Libelle = libelle }));
        }

        // d. Le bilan (les messages apres le lot, PROC_RELCLI.cs:315-345).
        if (retenus.Count == 0 && ecartes.Count > 0) bilan.Append("Aucun relevé n'a été édité. ");
        if (retenus.Count == 0 && ecartes.Count == 0) bilan.Append("Aucun relevé n'a été édité : aucun des clients cochés n'est un compte du greffe. ");
        if (ecartes.Count > 0)
            bilan.Append($"{ecartes.Count} client{(ecartes.Count > 1 ? "s" : "")} coché{(ecartes.Count > 1 ? "s" : "")} écarté{(ecartes.Count > 1 ? "s" : "")} " +
                         "(ne remplit pas les critères du relevé) : " + string.Join(", ", ecartes.Select(x => $"{x.Client.Abrege} ({x.Motif})")) + ". ");
        if (retenus.Count > 0)
            bilan.Append($"{retenus.Count} relevé{(retenus.Count > 1 ? "s" : "")} préparé{(retenus.Count > 1 ? "s" : "")} : " +
                         $"{courriels} par courriel, {impressions} pour impression. ");
        if (courriels > 0) bilan.Append("Les courriels partent avec le service d'envoi, quelques minutes après. ");
        if (impressions > 0) bilan.Append("Les relevés à imprimer sont rendus par le service d'édition : la V3 pose la demande, elle ne les rend pas. ");
        if (sansModele > 0) bilan.Append("Aucun relevé n'a été envoyé par mail : le modèle de courriel des relevés (RELCLI) n'est pas paramétré. ");
        if (sansAdresse > 0)
            bilan.Append($"{sansAdresse} relevé{(sansAdresse > 1 ? "s n'ont" : " n'a")} pas été envoyé{(sansAdresse > 1 ? "s" : "")} par mail : " +
                         $"adresse absente ou invalide, {(sansAdresse > 1 ? "ils sont" : "il est")} pour impression. ");

        if (traces.Count == 0) return IssueGeste.Refuser(bilan.ToString().Trim());
        return IssueGeste.Ecrit(bilan.ToString().Trim(), [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))], [.. traces]);
    }

    private static bool Vrai(GesteEnCours geste, string option) => CriteresConsultation.OuiNon(geste.Demande.Valeurs.GetValueOrDefault(option)) == true;

    private static TraceGeste Trace(Compte client, List<(DateTime Date, decimal Montant)> soldes, string quoi)
        => new("client", $"le compte {client.Abrege}", client.Id.ToString(CultureInfo.InvariantCulture), "a valide",
            null, new { Quoi = quoi, Soldes = soldes.Select(s => new { Date = s.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), s.Montant }) });

    private static async Task<int?> AgentV2Async(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE Id = @agent", ct, new SqlParameter("@agent", geste.Agent.Id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Un compte : son dernier solde a ce jour (GetClientSolde, ClientSolde.cs:31-40), son plus ancien (GetClientSoldeInitial,
    /// :42-50), sa premiere ecriture (facture ou ventilation), sa date de depart de validation (_GetActualStartingDate), son nom et son
    /// courriel (CLIEN_NOM, CLIEN_EMAIL : le releve par courriel, PROC_RELCLI.cs:808-825).</summary>
    private sealed record Compte(int Id, string Abrege, DateTime? DernierSolde, decimal? MontantDernier, DateTime? PremierSolde, decimal? MontantPremier,
                                 DateTime? PremiereEcriture, DateTime? Modification, string Nom, string Email)
    {
        /// <summary>PROC_RELCLI.cs:323-336 : le mois du dernier solde ; sans solde, celui de la premiere ecriture, sinon de la derniere
        /// modification du compte (CLIEN_DATE_DERNIERE_MODIF). Null : aucune des trois.</summary>
        public DateTime? Depart => (DernierSolde ?? PremiereEcriture ?? Modification) is { } d ? PremierDuMois(d) : null;
    }

    private static async Task<List<Compte>> ComptesAsync(GesteEnCours geste, string filtre, DateTime aujourdhui, CancellationToken ct)
    {
        var comptes = new List<Compte>();
        // GetClientsPourValidationPeriode : ORDER BY CLIEN_ABREGE (MetierReleveClient.cs:653).
        await using var r = await geste.LireAsync($"""
            SELECT cl.Id, cl.Abrege, cl.Nom, cl.Email, cl.DateDerniereModification, d.CLISO_DATE_SOLDE AS DateDernier, d.CLISO_MONTANT AS MontantDernier,
                   p.CLISO_DATE_SOLDE AS DatePremier, p.CLISO_MONTANT AS MontantPremier,
                   (SELECT MIN(x.D) FROM (SELECT MIN(FACTU_DATE_CREATION) AS D FROM v2.FACTURE WHERE FACTU_ID_CLIEN = cl.Id
                                          UNION ALL SELECT MIN(VENTI_DATE_VENTILATION) FROM v2.VENTILATION WHERE VENTI_ID_CLIEN = cl.Id) AS x) AS PremiereEcriture
            FROM rec.Client AS cl
            OUTER APPLY (SELECT TOP (1) CLISO_DATE_SOLDE, CLISO_MONTANT FROM v2.CLIENT_SOLDE
                         WHERE CLISO_ID_CLIEN = cl.Id AND CLISO_DATE_SOLDE <= @aujourdhui ORDER BY CLISO_DATE_SOLDE DESC, CLISO_ID_CLISO DESC) AS d
            OUTER APPLY (SELECT TOP (1) CLISO_DATE_SOLDE, CLISO_MONTANT FROM v2.CLIENT_SOLDE
                         WHERE CLISO_ID_CLIEN = cl.Id ORDER BY CLISO_DATE_SOLDE, CLISO_ID_CLISO) AS p
            WHERE {filtre}
            ORDER BY cl.Abrege, cl.Id
            """, ct, new SqlParameter("@aujourdhui", aujourdhui));
        while (await r.ReadAsync(ct))
            comptes.Add(new Compte(r.GetInt32(0), FormeLigne.Texte(r, "Abrege").Trim(), FormeLigne.DateDe(r, "DateDernier"), CriteresConsultation.Decimal(r, "MontantDernier"),
                FormeLigne.DateDe(r, "DatePremier"), CriteresConsultation.Decimal(r, "MontantPremier"), FormeLigne.DateDe(r, "PremiereEcriture"),
                FormeLigne.DateDe(r, "DateDerniereModification"), FormeLigne.Texte(r, "Nom").Trim(), FormeLigne.Texte(r, "Email").Trim()));
        return comptes;
    }

    /// <summary>Le debut du libelle d'une demande (PROC_RELCLI.cs:808 ; ChargerDatesDernierSolde) : le debut de la periode, SAUF s'il est
    /// posterieur au depart du compte : alors ce depart.</summary>
    private static DateTime DebutLibelle(Compte client, DateTime debut) => client.Depart is { } depart && debut > depart ? depart : debut;

    /// <summary>Les exclusions de l'edition (PROC_RELCLI.cs:84-94, :1138-1186 de MetierReleveClient.cs). Le createur sans mouvement prime ;
    /// le solde nul en fin de periode n'est teste que si son option est cochee. Null : le compte est retenu.</summary>
    private static async Task<string?> MotifEcartAsync(GesteEnCours geste, Compte client, DateTime debut, DateTime fin, bool inclure, bool exclureSoldes, CancellationToken ct)
    {
        if (!inclure && await EstCrediteurSansMouvementAsync(geste, client, debut, fin, ct)) return "créditeur sans mouvement";
        if (exclureSoldes && await EstSoldeFinPeriodeAsync(geste, client, fin, ct)) return "soldé en fin de période";
        return null;
    }

    /// <summary>IsClientCrediteurSansMouvements (MetierReleveClient.cs:1138-1160) : la photo de la fin de periode (_GetBalanceAtDate, sans les
    /// mouvements qui suivent) est positive ou nulle, et aucune ventilation ni facture ne tombe dans [date de la photo de debut, fin].</summary>
    private static async Task<bool> EstCrediteurSansMouvementAsync(GesteEnCours geste, Compte client, DateTime debut, DateTime fin, CancellationToken ct)
    {
        decimal? solde = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) CLISO_MONTANT FROM v2.CLIENT_SOLDE
            WHERE CLISO_ID_CLIEN = @client AND CLISO_DATE_SOLDE <= @fin ORDER BY CLISO_DATE_SOLDE DESC, CLISO_ID_CLISO DESC
            """, ct, new SqlParameter("@client", client.Id), new SqlParameter("@fin", fin)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) solde = r.GetDecimal(0);
        if (solde is not { } montant || montant < 0) return false;   // pas de photo, ou debiteur : rien a exclure (:1139)

        var depuis = await DerniereDateSoldeAsync(geste, client.Id, debut, ct) ?? SqlDateTime.MinValue.Value;   // GetRealBeginDate (:1181-1200)
        await using var m = await geste.LireAsync("""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM v2.ENCAISSEMENT AS e INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT
                                     WHERE v.VENTI_ID_CLIEN = @client AND v.VENTI_DATE_VENTILATION >= @depuis AND v.VENTI_DATE_VENTILATION < @apres)
                          OR EXISTS (SELECT 1 FROM v2.FACTURE AS f
                                     WHERE f.FACTU_ID_CLIEN = @client AND f.FACTU_DATE_CREATION >= @depuis AND f.FACTU_DATE_CREATION < @apres)
                   THEN 1 ELSE 0 END
            """, ct, new SqlParameter("@client", client.Id), new SqlParameter("@depuis", depuis), new SqlParameter("@apres", fin.AddDays(1)));
        return await m.ReadAsync(ct) && m.GetInt32(0) == 0;
    }

    /// <summary>La date de la derniere photo du compte au plus tard a <paramref name="date"/> (GetRealBeginDate, MetierReleveClient.cs:1181-1200).
    /// Null : aucune photo.</summary>
    private static async Task<DateTime?> DerniereDateSoldeAsync(GesteEnCours geste, int client, DateTime date, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) CLISO_DATE_SOLDE FROM v2.CLIENT_SOLDE
            WHERE CLISO_ID_CLIEN = @client AND CLISO_DATE_SOLDE <= @date ORDER BY CLISO_DATE_SOLDE DESC, CLISO_ID_CLISO DESC
            """, ct, new SqlParameter("@client", client), new SqlParameter("@date", date));
        return await r.ReadAsync(ct) ? r.GetDateTime(0) : null;
    }

    /// <summary>IsClientSoldeFinPeriode (MetierReleveClient.cs:1167-1186) : le solde a la fin de la periode, depuis la derniere photo (compte
    /// standard ou greffe seulement, CLIEN_TYPE C hors PC ; sinon tout l'historique), arrondi a 2 decimales, est nul.</summary>
    private static async Task<bool> EstSoldeFinPeriodeAsync(GesteEnCours geste, Compte client, DateTime fin, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT CAST(ISNULL(P.CLISO_MONTANT, 0)
                + (SELECT ISNULL(SUM(v.VENTI_MONTANT), 0) FROM v2.VENTILATION AS v
                   WHERE v.VENTI_ID_CLIEN = @client AND v.VENTI_DATE_VENTILATION >= ISNULL(P.CLISO_DATE_SOLDE, '1900-01-01') AND v.VENTI_DATE_VENTILATION < @finPeriode)
                - (SELECT ISNULL(SUM(f.FACTU_MONTANT_TTC), 0) FROM v2.FACTURE AS f
                   WHERE f.FACTU_ID_CLIEN = @client AND f.FACTU_DATE_CREATION >= ISNULL(P.CLISO_DATE_SOLDE, '1900-01-01') AND f.FACTU_DATE_CREATION < @finPeriode)
                AS money) AS Solde
            FROM (SELECT 1 AS Un) AS U
            LEFT JOIN (SELECT TOP (1) s.CLISO_MONTANT, s.CLISO_DATE_SOLDE FROM v2.CLIENT_SOLDE AS s
                       WHERE s.CLISO_ID_CLIEN = @client AND s.CLISO_DATE_SOLDE <= @finPeriode
                         AND EXISTS (SELECT 1 FROM rec.Client AS c WHERE c.Id = @client AND c.Type = 'C' AND c.EstComptePc = 0)
                       ORDER BY s.CLISO_DATE_SOLDE DESC, s.CLISO_ID_CLISO DESC) AS P ON 1 = 1
            """, ct, new SqlParameter("@client", client.Id), new SqlParameter("@finPeriode", fin.AddDays(1)));
        return await r.ReadAsync(ct) && Math.Round(r.GetDecimal(0), 2) == 0;
    }

    /// <summary>Le modele de courriel des releves (EMAIL_MODEL de type RELCLI, EmailModel.GetEmailModel). Null : il n'est pas parametre, et aucun
    /// releve ne part par courriel (PROC_RELCLI.cs:307).</summary>
    private sealed record Modele(string Sujet, string Corps, string From, bool CorpsHtml, string CopieA);

    private static async Task<Modele?> ModeleRelevesAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) EMAILMOD_SUJET, EMAILMOD_CORPS, EMAILMOD_FROM, EMAILMOD_CORPS_HTML, EMAILMOD_COPY_TO
            FROM v2.EMAIL_MODEL WHERE EMAILMOD_TYPE = @type
            """, ct, new SqlParameter("@type", TypeModele));
        if (!await r.ReadAsync(ct)) return null;
        return new Modele(Texte(r, 0), Texte(r, 1), Texte(r, 2), !r.IsDBNull(3) && Convert.ToBoolean(r.GetValue(3), CultureInfo.InvariantCulture), Texte(r, 4));
    }

    private static string Texte(SqlDataReader r, int colonne) => r.IsDBNull(colonne) ? "" : r.GetString(colonne);

    /// <summary>Les factures TTC et les ventilations du compte, par mois, sur [depuis, jusqua[ (bornes de Client._GetTotalFactures et
    /// _GetTotalEncaissements, Client.cs:1200-1206, :1221-1227).</summary>
    private static async Task<SortedDictionary<DateTime, (decimal Factures, decimal Ventilations)>> ParMoisAsync(GesteEnCours geste, int client,
        DateTime depuis, DateTime jusqua, CancellationToken ct)
    {
        var mois = new SortedDictionary<DateTime, (decimal, decimal)>();
        await using var r = await geste.LireAsync("""
            SELECT x.Mois, SUM(x.F), SUM(x.V) FROM (
                SELECT DATEFROMPARTS(YEAR(FACTU_DATE_CREATION), MONTH(FACTU_DATE_CREATION), 1) AS Mois, CAST(FACTU_MONTANT_TTC AS money) AS F, CAST(0 AS money) AS V
                FROM v2.FACTURE WHERE FACTU_ID_CLIEN = @client AND FACTU_DATE_CREATION >= @depuis AND FACTU_DATE_CREATION < @jusqua
                UNION ALL
                SELECT DATEFROMPARTS(YEAR(VENTI_DATE_VENTILATION), MONTH(VENTI_DATE_VENTILATION), 1), CAST(0 AS money), CAST(VENTI_MONTANT AS money)
                FROM v2.VENTILATION WHERE VENTI_ID_CLIEN = @client AND VENTI_DATE_VENTILATION >= @depuis AND VENTI_DATE_VENTILATION < @jusqua) AS x
            GROUP BY x.Mois
            """, ct, new SqlParameter("@client", client), new SqlParameter("@depuis", depuis), new SqlParameter("@jusqua", jusqua));
        while (await r.ReadAsync(ct))
            mois[r.GetDateTime(0)] = (r.IsDBNull(1) ? 0m : r.GetDecimal(1), r.IsDBNull(2) ? 0m : r.GetDecimal(2));
        return mois;
    }

    /// <summary>La somme des mois de <paramref name="parMois"/> dans [de, a[ : un mois compte s'il commence avant <paramref name="a"/>
    /// (ses lignes sont deja bornees par la requete).</summary>
    private static (decimal Factures, decimal Ventilations) Somme(SortedDictionary<DateTime, (decimal Factures, decimal Ventilations)> parMois, DateTime de, DateTime a)
    {
        decimal f = 0m, v = 0m;
        foreach (var (m, (fm, vm)) in parMois)
            if (m >= PremierDuMois(de) && m < a) { f += fm; v += vm; }
        return (f, v);
    }

    /// <summary>MetierReleveClient.CreerSoldesPrecedentsSiNecessaire (:573-600).</summary>
    private static async Task<List<(DateTime, decimal)>> CompletionAsync(GesteEnCours geste, Compte client, CancellationToken ct)
    {
        var soldes = new List<(DateTime, decimal)>();
        if (client.PremierSolde is not { } dateInitial || client.MontantPremier is not { } montantInitial) return soldes;   // :575-577
        if (client.PremiereEcriture is not { } premiere) return soldes;                                                    // :581-583
        var moisPremiere = PremierDuMois(premiere);
        if (moisPremiere >= PremierDuMois(dateInitial)) return soldes;                                                      // :585-587
        var parMois = await ParMoisAsync(geste, client.Id, moisPremiere, dateInitial, ct);
        var dateSuivant = dateInitial;
        var soldeSuivant = montantInitial;
        for (var dateMois = PremierDuMois(dateInitial).AddMonths(-1); dateMois >= moisPremiere; dateMois = dateMois.AddMonths(-1))
        {
            var (f, v) = Somme(parMois, dateMois, dateSuivant);
            var soldeMois = Math.Round(soldeSuivant + f - v, 2);                                                            // :594
            soldes.Add((dateMois, soldeMois));
            soldeSuivant = soldeMois;
            dateSuivant = dateMois;
        }
        return soldes;
    }

    /// <summary>La boucle de validation d'un compte (PROC_RELCLI.cs:219-229) et Client.SoldeClient (Client.cs:1181-1195) : chaque solde cree
    /// devient le dernier solde du mois suivant.</summary>
    private static async Task<List<(DateTime, decimal)>> ValidationAsync(GesteEnCours geste, Compte client, DateTime depart, DateTime limite, CancellationToken ct)
    {
        var soldes = new List<(DateTime, decimal)>();
        var dateDernier = client.DernierSolde ?? new DateTime(1900, 1, 1);
        var dernier = client.MontantDernier ?? 0m;
        var parMois = await ParMoisAsync(geste, client.Id, dateDernier, limite, ct);
        for (var date = depart; date.AddMonths(1) <= limite;)
        {
            date = date.AddMonths(1);
            var (f, v) = Somme(parMois, dateDernier, date);
            var solde = Math.Round(dernier + v - f, 2);
            soldes.Add((date, solde));
            dernier = solde;
            dateDernier = date;
        }
        return soldes;
    }

    private sealed record Piece(string Numero, DateTime Date);

    /// <summary>GetBlockingUncomptaItems (PROC_RELCLI.cs:131-134) : la plus ancienne facture et le plus ancien encaissement non remis non
    /// comptabilises, dates au plus a la fin de periode.</summary>
    private static async Task<(Piece? Facture, Piece? Encaissement)> PiecesBloquantesAsync(GesteEnCours geste, DateTime fin, CancellationToken ct)
    {
        Piece? facture = null, encaissement = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) FACTU_NUMERO_FACTURE, FACTU_DATE_CREATION FROM v2.FACTURE
            WHERE FACTU_DATE_COMPTABILISATION IS NULL AND FACTU_DATE_CREATION <= @fin ORDER BY FACTU_DATE_CREATION, FACTU_NUMERO_FACTURE
            """, ct, new SqlParameter("@fin", fin)))
            if (await r.ReadAsync(ct)) facture = new Piece(FormeLigne.Texte(r, "FACTU_NUMERO_FACTURE").Trim(), r.GetDateTime(1));
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ENCMT_ID_ENCMT, ENCMT_DATE_ENCAISSEMENT FROM v2.ENCAISSEMENT
            WHERE ENCMT_DATE_COMPTABILISATION IS NULL AND ENCMT_REMIS IS NULL AND ENCMT_DATE_ENCAISSEMENT <= @fin
            ORDER BY ENCMT_DATE_ENCAISSEMENT, ENCMT_ID_ENCMT
            """, ct, new SqlParameter("@fin", fin)))
            if (await r.ReadAsync(ct)) encaissement = new Piece(r.GetInt32(0).ToString(CultureInfo.InvariantCulture), r.GetDateTime(1));
        return (facture, encaissement);
    }

    /// <summary>Les soldes d'un compte dans v2.CLIENT_SOLDE (ClientSolde.CreateClientSolde, ClientSolde.cs:20-29), par paquets : la cle
    /// CLISO_ID_CLISO est l'IDENTITY de RIG_DEV (SSDT CLIENT_SOLDE.sql) ; sans elle (base d'un banc), MAX + 1 sous verrou.</summary>
    private static async Task InsererSoldesAsync(GesteEnCours geste, int client, List<(DateTime Date, decimal Montant)> soldes, int agent, CancellationToken ct)
    {
        if (soldes.Count == 0) return;
        bool identite;
        await using (var r = await geste.LireAsync("SELECT COLUMNPROPERTY(OBJECT_ID('v2.CLIENT_SOLDE'), 'CLISO_ID_CLISO', 'IsIdentity')", ct))
            identite = await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetInt32(0) == 1;
        var suivant = 0;
        if (!identite)
            await using (var r = await geste.LireAsync("SELECT ISNULL(MAX(CLISO_ID_CLISO), 0) + 1 FROM v2.CLIENT_SOLDE WITH (UPDLOCK, HOLDLOCK)", ct))
            {
                await r.ReadAsync(ct);
                suivant = r.GetInt32(0);
            }
        foreach (var paquet in soldes.Chunk(400))
        {
            var valeurs = new List<string>();
            var parametres = new List<SqlParameter> { new("@client", client), new("@agent", agent) };
            for (var k = 0; k < paquet.Length; k++)
            {
                valeurs.Add(identite ? $"(@d{k}, @m{k}, @client, @agent)" : $"(@i{k}, @d{k}, @m{k}, @client, @agent)");
                parametres.Add(new SqlParameter($"@d{k}", paquet[k].Date));
                parametres.Add(new SqlParameter($"@m{k}", System.Data.SqlDbType.Money) { Value = paquet[k].Montant });
                if (!identite) parametres.Add(new SqlParameter($"@i{k}", suivant++));
            }
            await geste.EcrireAsync($"INSERT INTO v2.CLIENT_SOLDE ({(identite ? "" : "CLISO_ID_CLISO, ")}CLISO_DATE_SOLDE, CLISO_MONTANT, CLISO_ID_CLIEN, CLISO_ID_UTLST) " +
                                    $"VALUES {string.Join(", ", valeurs)}", ct, [.. parametres]);
        }
    }
}
