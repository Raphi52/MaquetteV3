using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurSignatureElectronique;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Signature électronique » (PROC_SIGNJUD) : « Envoyer au juge », « Signer les décisions » (le greffier) et « Corriger ». RIG v2 y
/// appelle deux services externes, que la V3 N'APPELLE PAS : le parapheur Oodrive (envoi au juge) et l'outil CertSign (signature du
/// greffier). La V3 ecrit dans la base du greffe ce que RIG v2 y pose pour eux, et rien de ce qu'ils rendent : aucun document, aucun
/// courriel, aucune signature ; chaque message le dit. Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurSignatureElectronique.cs.
/// Plan « RIG v3 100 % fonctionnel », lot 10, 27/11/2026 ; reprise du lot 50 du plan-0b5d53ce (12/12/2026, ci-dessous).
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_SIGNJUD\ (proc_signjud.md, Detail OPE) --
///   - « Envoyer au juge » (MetierSignJud.TraiterDecisionsASignerParJuge, :883-1011) : une decision deja passee par Oodrive (a
///     corriger) en est detachee (OODDS_ID_DCJDC = NULL, :929-936), puis une ligne OODRIVE_DOCUMENT_SIGNE neuve (OodriveDocumentSignature.
///     Create : etat EN_ATTENTE, date de creation, abreges du juge et du greffier ; fichier « <role>_<type>.pdf », decision, instance),
///     par juge et par paquets de SIGNJUD_NB_DJ_LOT_ENVOI_JUGE decisions, chaque paquet sous son GUID de dossier Oodrive du juge, avec
///     les positions des signatures et le texte de celle du juge (voir JouerAsync) ; une demande par paquet. NON FAITS par la V3 (nommes en fin d'en-tete) : la preparation du PDF (SignJudDocument, data-matrix, DetectionCabJud.exe), son stockage (BDStockage) et l'envoi au juge
///     (OodriveDocumentSignature.SendMailJuge ou le site local) ; une decision envoyee reste « Chez le juge » jusqu'au retour d'Oodrive ;
///   - « Signer les décisions » (TraiterDecisionsASignerParGreffier, :1017-1140) : RIG v2 ecrit et VALIDE d'abord, sur chaque ligne
///     Oodrive, le dossier CertSign du greffier (un GUID par traitement, :1026), son abrege et le texte de sa signature (transaction
///     « OodriveSignGreffier », :1035-1063 : « Signé électroniquement par <prenom nom> » puis son statut developpe, ou « , un greffier ayant
///     assuré la mise à disposition » pour un remplacant) -- la V3 les ecrit de meme (TexteSignatureGreffierAsync) ; puis il ouvre CertSign,
///     le client lourd du poste du greffier (:1067-1075), qui relit ces lignes par le GUID, signe avec le certificat du greffier et y pose
///     SIGNE_GREFFIER ; ensuite seulement, pour les documents signes, la mise en GED (:1078-1112, _MiseEnGedFromDecision :1151-1240 : les
///     VIDIGED_INDEX de la decision passes en VIDIGED_INDEX_SUPPR, le PDF SIGNE range dans la base Vidiged JUDICIAIRE, sa ligne
///     VIDIGED_INDEX d'origine SIGNJUD), la centralisation de l'instance (Instance.UpdateCentralisation, :1107) et la demande « n décisions
///     signées par le greffier <nom> ». La V3 n'ouvre pas CertSign : elle pose le dossier CertSign, et la decision reste « signée par le
///     juge » ; elle n'ecrit ni SIGNE_GREFFIER, ni la GED, ni la centralisation, ni la demande -- les ecrire sans signature serait un faux.
///     (Jusqu'au 12/12/2026 elle ecrivait SIGNE_GREFFIER, la centralisation et la demande, « simulation » : retire au lot 50 ;
///     NOMME AU CHEF : la signature du greffier et la mise en GED du PDF signe restent a faire dans RIG v2.)
///   - « Corriger » (le menu de la grille, DataGridViewSignJudDecision.cs:292-349 ; SignJudDecision.UpdateOodriveEtatToCorrection,
///     :459-495) : la ligne Oodrive passe A_CORRIGER ; tant que le juge n'a pas signe (EN_ATTENTE, EN_COURS_JUGE), tout le lot du meme
///     dossier Oodrive du juge (OODDS_GUID_DOSSIER_OO_JUGE) aussi. Aucun service externe.
/// CONTROLES, avant toute ecriture (un refus et rien n'est ecrit) -- les erreurs metier de SignJudDecision.UpdateErreursMetier
/// (:500-553), au mot pres, et CanSignature (:345-357) :
///   - commun : « Pas de juge », « Pas de greffier » (sauf une decision du greffier editee hors REDA : elle prend le greffier de l'agent
///     qui signe, s'il en est un, MetierSignJud.cs:845-853 -- son abrege sur la ligne Oodrive, son nom dans la demande, l'alerte « Greffier
///     signataire »), « Il y a deux juges (greffiers) différents définit dans la décision judiciaire et en
///     REDA », « Date prévue vide » (hors REDA) ;
///   - envoi : la decision est a envoyer ou a corriger ; « Plusieurs décisions éditées, allez en POOL_EDIT pour n'en garder qu'une »,
///     « Pas d'édition de la décision », « Édition de la décision en REDA et hors REDA », « Pas de requête en GED » (une IP dont l'acte de
///     saisine est une requete), « Plusieurs requêtes en GED », « Pas de mail pour le juge », « Le juge n'a pas
///     de clé électronique paramétré », « Le juge n'est pas paramétré pour signer électroniquement ce type d'instance », et pour une
///     decision a corriger « L'ORDOSIGN a été fait » / « L'état de rédaction en REDA n'est pas correct » ;
///   - signature : la decision est signee par le juge ; « Vous n'êtes pas le greffier signataire » (l'agent n'est pas l'utilisateur
///     RIG v2 du greffier, soc.Compte.IdV2), « Utilisateur RIG non paramétré pour le greffier », « Pièce numérisée non cochée dans la
///     décision » ;
///   - correction : la decision est passee par Oodrive, ni signee par le greffier ni deja a corriger (_CanChangeEtatCorrection, :448-451).
/// LIGNE PAR LIGNE (lot 1 du plan-0b5d53ce, 03/12/2026) : comme RIG v2 (ErreursMetier, une liste par decision), le refus rend chaque decision
/// cochee en erreur avec TOUTES ses erreurs (IssueGeste.Ligne : sa ligne en rouge), et la liste les montre des sa lecture sur les lignes ou
/// RIG v2 les rend visibles (_HasVisibleError, :573-581 ; LecteurSignatureElectronique) -- « une décision sans juge » se voit avant tout geste.
/// fix-ok: pas un correctif -- lu avant l'ajout : Erreur() rendait la premiere erreur et le geste s'arretait a la premiere decision en erreur.
/// Traces : famille « affaire », « a modifie », l'etat Oodrive avant et apres (« a cree » pour une ligne Oodrive neuve).
///
/// LA DEMANDE de RIG v2 par signataire d'un traitement reussi (Demande.GestionDemandeForProcessus, OPE_RESULTAT_SIGNJUD.cs:218 : validee,
/// « Signature : <resultat> ») est ecrite pour l'envoi au juge (lot 10 du plan-0b5d53ce).
/// NON REPRIS (nomme, avec sa cause) : le PDF que le juge signe -- RIG v2 le prepare (SignJudDocument : page des signatures, data-matrix
/// lus par DetectionCabJud.exe) et le stocke sur la ligne Oodrive (BDStockage.SetFichierTemporaire, OODDS_FICHIER, :981) avant le courriel
/// au juge (:992-995) ; sans lui le site de signature n'a rien a montrer ; la signature du greffier et la mise en GED (plus haut).
/// </summary>
internal sealed class EcrivainSignatureElectronique : IEcrivainEcran
{
    public string Procedure => "PROC_SIGNJUD";
    public string Ecran => "Signature électronique";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>« prenom nom » du juge ou du greffier <paramref name="id"/> (SignJudDecision.LibelleJuge / LibelleGreffier).</summary>
    private static async Task<string> PrenomNomAsync(GesteEnCours geste, string table, string prefixe, int? id, CancellationToken ct)
    {
        if (id is null) return "";
        await using var r = await geste.LireAsync(
            $"SELECT LTRIM(RTRIM(ISNULL({prefixe}_PRENOM, '') + ' ' + ISNULL({prefixe}_NOM, ''))) FROM {table} WHERE {prefixe}_ID_{prefixe} = @id",
            ct, new SqlParameter("@id", id.Value));
        return await r.ReadAsync(ct) ? r.GetString(0) : "";
    }

    /// <summary>Les gestes du descripteur, au mot pres (le bouton TRAITER relibelle selon l'onglet, OPE_RESULTAT_SIGNJUD.cs:64-73, et
    /// le menu « Corriger »).</summary>
    internal const string EnvoyerAuJuge = "Envoyer au juge", Signer = "Signer les décisions", Corriger = "Corriger";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (EnvoyerAuJuge or Signer or Corriger)) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune décision cochée : rien n'est traité.");

        int? utilisateur = null;
        if (nom == Signer)
            await using (var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct, new SqlParameter("@c", geste.Agent.CompteWindows)))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)) utilisateur = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
        var greffierConnecte = nom == Signer ? await GreffierConnecteAsync(geste, utilisateur, ct) : null;

        // Chaque decision cochee est controlee ; celles en erreur sont TOUTES rendues, chacune avec toutes ses erreurs (sa ligne en rouge),
        // le motif nomme la premiere erreur de chacune.
        var decisions = new List<Decision>();
        var lignesEnErreur = new List<ChampEnErreur>();
        var motifs = new List<string>();
        foreach (var id in ids)
        {
            Decision? d = null;
            if (int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                d = (await DecisionsAsync((sql, p) => geste.LireAsync(sql, ct, p), geste.Maintenant, 1, n, ct)).Lignes.FirstOrDefault();
            if (d is not null && nom == Signer) d = AvecGreffierConnecte(d, greffierConnecte);
            if (d is null)
            {
                motifs.Add($"Décision introuvable dans la liste des décisions à signer ({id}).");
                lignesEnErreur.Add(IssueGeste.Ligne(id, motifs[^1]));
                continue;
            }
            if (Erreurs(nom, d, utilisateur) is [var premiere, ..] erreurs)
            {
                motifs.Add($"Rôle {d.Role} : {premiere}");
                lignesEnErreur.Add(IssueGeste.Ligne(id, string.Join(" ; ", erreurs)));
                continue;
            }
            decisions.Add(d);
        }
        if (lignesEnErreur.Count > 0) return IssueGeste.Refuser(string.Join(" ; ", motifs), lignesEnErreur);

        // L'envoi au juge, par juge (tries sur « prenom nom ») et par paquets de SIGNJUD_NB_DJ_LOT_ENVOI_JUGE decisions au plus
        // (TraiterDecisionsASignerParJuge, MetierSignJud.cs:892-907) ; chaque paquet est un dossier Oodrive du juge : son GUID
        // (AmiSystem.GetGuid, :912) est pose sur chacune de ses lignes (OodriveDocumentSignature.SendMailJuge, OodriveDocumentSignature.cs:
        // 120-128, avant l'appel d'Oodrive que la V3 simule) -- « Corriger » repasse tout le paquet du juge (UpdateOodriveEtatToCorrection).
        var paquets = new List<(Guid Dossier, List<Decision> Decisions)>();
        if (nom == EnvoyerAuJuge)
        {
            var taille = await TaillePaquetJugeAsync(geste, ct);
            var parJuge = decisions.GroupBy(d => d.IdJuge).OrderBy(g => g.First().PrenomNomJuge, StringComparer.Create(CultureInfo.GetCultureInfo("fr-FR"), false));
            foreach (var juge in parJuge)
                foreach (var paquet in juge.Chunk(taille))
                    paquets.Add((Guid.NewGuid(), [.. paquet]));
            decisions = [.. paquets.SelectMany(p => p.Decisions)];
        }
        var dossierDe = paquets.SelectMany(p => p.Decisions.Select(d => (d.Id, p.Dossier))).ToDictionary(x => x.Id, x => x.Dossier);
        // Le dossier CertSign du greffier : un GUID par traitement, pose sur chaque decision signee (TraiterDecisionsASignerParGreffier,
        // MetierSignJud.cs:1024, :1042 ; AmiSystem.GetGuid).
        var dossierGreffier = Guid.NewGuid();

        var traces = new List<TraceGeste>();
        foreach (var d in decisions)
        {
            var idTexte = d.Id.ToString(CultureInfo.InvariantCulture);
            var objet = $"la signature de la décision du rôle {d.Role}";
            if (nom == EnvoyerAuJuge)
            {
                if (d.IdOodrive is { } ancien)
                    await geste.EcrireAsync("UPDATE v2.OODRIVE_DOCUMENT_SIGNE SET OODDS_ID_DCJDC = NULL WHERE OODDS_ID_OODDS = @o", ct, new SqlParameter("@o", ancien));
                // Les positions des signatures d'un document sans data-matrix de fin (:944-958 : marge 20, juge a 40 du bas, greffier 30
                // plus bas) et le texte de la signature du juge (:976-980). La page des signatures et les positions des data-matrix se
                // lisent dans le PDF prepare (SignJudDocument, :953-975) : la V3 ne le prepare pas (voir l'en-tete), elles restent vides.
                const int Marge = 20, BasJuge = 40;
                var premier = paquets.First(p => p.Dossier == dossierDe[d.Id]).Decisions[0];
                await geste.InsererAsync("v2.OODRIVE_DOCUMENT_SIGNE", "OODDS_ID_OODDS", new Dictionary<string, object?>
                {
                    ["OODDS_DATE_CREATION"] = geste.Maintenant, ["OODDS_ETAT"] = "EN_ATTENTE", ["OODDS_NOM_FICHIER"] = $"{d.Role}_{d.LibelleType}.pdf",
                    ["OODDS_ABREGE_JUGE"] = d.AbregeJuge, ["OODDS_ABREGE_GREFFIER"] = d.AbregeGreffier, ["OODDS_SIGNATURE_JUGE"] = "SIGNJUD_IMAGE",
                    ["OODDS_SIGNATURE_GREFFIER"] = "SIGNJUD_IMAGE", ["OODDS_ID_DCJDC"] = d.Id, ["OODDS_ID_INSTN"] = d.IdInstance,
                    ["OODDS_GUID_DOSSIER_OO_JUGE"] = dossierDe[d.Id],
                    ["OODDS_X_JUGE"] = Marge, ["OODDS_JUGE_Y"] = BasJuge, ["OODDS_X_GREFFIER"] = Marge, ["OODDS_GREFFIER_Y"] = BasJuge - 30,
                    ["OODDS_TEXT_SIGNATURE_JUGE"] = "Signé électroniquement par " + premier.PrenomNomJuge + (d.JugeRemplacant ? ", un juge en ayant délibéré" : ""),
                }, ct);
                traces.Add(new TraceGeste("affaire", objet, idTexte, d.IdOodrive is null ? "a cree" : "a modifie",
                    d.IdOodrive is null ? null : new { Etat = d.EtatOodrive }, new { Etat = "EN_ATTENTE", Oodrive = "PDF et courriel au juge : RIG v2" }));
            }
            else if (nom == Signer)
            {
                // Ce que RIG v2 ecrit et VALIDE avant d'ouvrir CertSign (la transaction « OodriveSignGreffier », MetierSignJud.cs:1035-1063) :
                // le dossier CertSign du greffier, un GUID pour tout le traitement (:1026), l'abrege du greffier signataire -- celui de l'agent
                // quand la decision n'en a pas (AvecGreffierConnecte) -- et le texte de sa signature. CertSign (client lourd du poste du
                // greffier, :1067-1075) relit ces lignes par ce GUID et y pose SIGNE_GREFFIER ; la mise en GED et la centralisation ne suivent
                // QUE les documents qu'il a signes (:1078-1112). La V3 n'ouvre pas CertSign : l'etat reste « signee par le juge ».
                await geste.EcrireAsync("""
                    UPDATE v2.OODRIVE_DOCUMENT_SIGNE SET OODDS_ABREGE_GREFFIER = @a, OODDS_GUID_DOSSIER_OO_GREFFIER = @g, OODDS_TEXT_SIGNATURE_GREFFIER = @t
                    WHERE OODDS_ID_OODDS = @o
                    """, ct,
                    new SqlParameter("@a", d.AbregeGreffier), new SqlParameter("@g", dossierGreffier),
                    new SqlParameter("@t", await TexteSignatureGreffierAsync(geste, d, ct)), new SqlParameter("@o", d.IdOodrive!.Value));
                traces.Add(new TraceGeste("affaire", objet, idTexte, "a modifie", new { Dossier = (string?)null },
                    new { Dossier = dossierGreffier.ToString("D").ToUpperInvariant(), CertSign = "à signer dans CertSign (RIG v2)" }));
            }
            else
            {
                // Le lot du juge tant qu'il n'a pas signe (:468-482) ; sinon la decision seule.
                var lot = d.EtatOodrive is "EN_ATTENTE" or "EN_COURS_JUGE" && d.GuidJuge is not null;
                var n = lot
                    ? await geste.EcrireAsync("UPDATE v2.OODRIVE_DOCUMENT_SIGNE SET OODDS_ETAT = 'A_CORRIGER' WHERE OODDS_GUID_DOSSIER_OO_JUGE = @g AND OODDS_ETAT NOT IN ('SIGNE_GREFFIER', 'A_CORRIGER')",
                                              ct, new SqlParameter("@g", Guid.Parse(d.GuidJuge!)))
                    : await geste.EcrireAsync("UPDATE v2.OODRIVE_DOCUMENT_SIGNE SET OODDS_ETAT = 'A_CORRIGER' WHERE OODDS_ID_OODDS = @o", ct, new SqlParameter("@o", d.IdOodrive!.Value));
                traces.Add(new TraceGeste("affaire", objet, idTexte, "a modifie", new { Etat = d.EtatOodrive }, new { Etat = "A_CORRIGER", Documents = n }));
            }
        }

        var nombre = decisions.Count;
        // La demande de RIG v2 par signataire d'un traitement reussi (OPE_RESULTAT_SIGNJUD.cs:216-218 ; Demande.GestionDemandeForProcessus,
        // Demande.cs:2698-2704 : « Signature : <message du resultat> », du processus, validee) : un juge par envoi (MetierSignJud.cs:908-913 :
        // « n décision(s) à signer par le juge <nom> (<abrege>) »), le greffier a la signature (:1026 : « n décision(s) signée(s) par le
        // greffier <nom> »). « Corriger » n'en cree pas (aucun resultat de traitement).
        // Le libelle de RIG v2 est « prenom nom » (MetierSignJud.cs:811, :825), et l'envoi reussi ajoute « , a été envoyée. » ou
        // « , ont étés envoyées. » (:1000) -- RIG_DEV D2608300919 : « Signature : 33 décisions à signer par le juge Brigitte SIVERA (SIVERA),
        // ont étés envoyées. » ; D2608301444 : « Signature : 2 décisions signées par le greffier Guillaume POURADIER DUTEIL ».
        // Une demande par paquet envoye (un resultat de traitement par sous-groupe, :913-920).
        var signataires = new List<string>();
        foreach (var (_, paquet) in paquets)
        {
            var n = paquet.Count;
            signataires.Add($"{n} {(n == 1 ? "décision" : "décisions")} à signer par le juge {await PrenomNomAsync(geste, "v2.JUGE", "JUG", paquet[0].IdJuge, ct)} "
                            + $"({paquet[0].AbregeJuge}){(n == 1 ? ", a été envoyée." : ", ont étés envoyées.")}");
        }
        // Le greffier : sa demande « n décisions signées par le greffier <nom> » est le resultat de CertSign (:1027, :1116-1140), que la V3
        // n'ouvre pas -- aucune decision n'est signee, aucune demande n'est ecrite.
        var demandes = new List<string>();
        foreach (var resultat in signataires)
        {
            var (_, numero, refusDemande) = await EditionsV2.DemandeProcessusValideeAsync(geste, "SIGNJUD", $"Signature : {resultat}", ct);
            if (refusDemande is not null) return IssueGeste.Refuser(refusDemande);
            demandes.Add(numero!);
        }
        var message = nom switch
        {
            EnvoyerAuJuge => (nombre > 1 ? $"{nombre} décisions posées" : "Décision posée") + " à la signature du juge (ligne Oodrive en attente) : "
                             + "le PDF à signer et le courriel au juge sont faits par RIG v2, que RIG v3 n'appelle pas.",
            Signer => $"Dossier CertSign {dossierGreffier.ToString("D").ToUpperInvariant()} préparé pour {(nombre > 1 ? $"{nombre} décisions" : "la décision")} : "
                      + "la signature du greffier (CertSign) et la mise en GED du document signé se font dans RIG v2, que RIG v3 n'ouvre pas ; "
                      + "la décision reste « signée par le juge » jusque-là.",
            _ => (nombre > 1 ? $"{nombre} décisions passées" : "Décision passée") + " « à corriger » : elle repart au juge.",
        };
        if (demandes.Count > 0) message += $" Demande{(demandes.Count > 1 ? "s" : "")} {string.Join(", ", demandes)}.";
        if (nom != Corriger && await AlertesAsync(geste, nom, decisions, ct) is { Count: > 0 } alertes) message += " Attention : " + string.Join(" ", alertes);
        return IssueGeste.Ecrit(message, [.. decisions.Select(d => d.Id.ToString(CultureInfo.InvariantCulture))], [.. traces]);
    }

    /// <summary>Le nombre maximum de decisions d'un envoi au juge : le reglage SIGNJUD_NB_DJ_LOT_ENVOI_JUGE, 99999 par defaut
    /// (SignJudParam, « Parametrage.GetValeurParametrage(..., "99999") »). Le site local du juge (SIGNJUD_ENABLE_SITELOCAL, un RigParametre de
    /// COMMUN_RIG, faux par defaut) n'est pas dans les reglages de la V3 : l'envoi est decoupe comme sans site local. Une valeur illisible
    /// prend le defaut (RIG v2 garderait 0 et diviserait par zero, :906).</summary>
    /// <summary>
    /// Les alertes de RIG v2 avant l'envoi au juge ou la signature du greffier (OPE_RESULTAT_SIGNJUD.DoVerifier, :77-83 : des AVERTISSEMENTS,
    /// qui ne bloquent rien ; MetierSignJud.GetAlertesDecision, MetierSignJud.cs:307-335), au mot pres, par role croissant : pour le juge, la
    /// case piece numerisee decochee, et la requete absente de la GED d'une saisie par requete (sauf une decision editee en REDA seulement,
    /// IsEditionREDA, SignJudDecision.cs:283-288, si le reglage SIGNJUD_REDA_REQ ne vaut pas 1, _InitParametrage :286-292) ; pour tous, les
    /// documents deja en GED de la decision (COUNT_GED_DECISION, :494), que la mise en GED remplacera ; pour le greffier, la decision sans
    /// greffier qui prend celui de l'agent (:321-326, AvecGreffierConnecte -- RIG v2 separe les deux lignes par un retour a la ligne).
    /// </summary>
    internal static async Task<List<string>> AlertesAsync(GesteEnCours geste, string nom, IEnumerable<Decision> decisions, CancellationToken ct)
    {
        string? reglage;
        await using (var r = await geste.LireAsync("SELECT Valeur FROM soc.Reglage WHERE Code = 'SIGNJUD_REDA_REQ'", ct))
            reglage = await r.ReadAsync(ct) ? FormeLigne.Texte(r, "Valeur") : null;
        var alertes = new List<string>();
        foreach (var d in decisions.OrderBy(d => d.Role, StringComparer.Ordinal))
        {
            if (nom == EnvoyerAuJuge)
            {
                if (!d.PieceNumerisee) alertes.Add($"Dans l'affaire {d.Role}, la case pièce numérisée n'est pas cochée dans la décision.");
                var editionReda = d.EditionsReda > 0 && d.EditionsHorsReda == 0;
                if (d.RequeteSaisine && d.RequetesGed == 0 && (!editionReda || reglage == "1"))
                    alertes.Add($"Dans l'affaire {d.Role} une requête doit être fournie mais il n'y a pas de requête numérisée en GED. Elle ne sera pas jointe à la décision envoyée.");
            }
            if (nom == Signer && d.GreffierConnecte)
                alertes.Add($"Dans l'affaire {d.Role} il n'y a pas de greffier renseigné dans la décision. Le nom du greffier signataire ajouté en surimpression sera le vôtre.");
            if (d.DocumentsGed > 0)
                alertes.Add($"Dans l'affaire {d.Role} la décision contient déjà "
                            + (d.DocumentsGed == 1 ? "un document en GED, il va être remplacé." : $"{d.DocumentsGed} documents en GED, ils vont être remplacés."));
        }
        return alertes;
    }

    /// <summary>Le greffier de l'agent : MetierSignJud.GreffierCourant (MetierSignJud.cs:206-217), GreffierAssermente.
    /// GetGreffierAssermenteByIdUtilisateur (GreffierAssermente.cs:105-110 : GRASS_ID_UTLST = l'utilisateur RIG v2 de l'agent,
    /// soc.Compte.IdV2) ; null si l'agent n'est pas un greffier.</summary>
    private static async Task<(int Id, string Nom, string Abrege, int Utilisateur)?> GreffierConnecteAsync(GesteEnCours geste, int? utilisateur, CancellationToken ct)
    {
        if (utilisateur is null) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) GRASS_ID_GRASS, LTRIM(RTRIM(ISNULL(GRASS_NOM, '') + ' ' + ISNULL(GRASS_PRENOM, ''))) AS Nom, ISNULL(GRASS_ABREGE, '') AS Abrege
            FROM v2.GREFFIER_ASSERMENTE WHERE GRASS_ID_UTLST = @u ORDER BY GRASS_ID_GRASS
            """, ct, new SqlParameter("@u", utilisateur.Value));
        return await r.ReadAsync(ct) ? (r.GetInt32(0), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Abrege"), utilisateur.Value) : null;
    }

    /// <summary>
    /// RIG v2 au chargement des decisions du greffier (MetierSignJud.cs:845-853) : une decision editee hors REDA (IsEditionHorsREDA) sans
    /// greffier prend celui de l'agent connecte, s'il en est un -- son greffier, son abrege, son utilisateur ; l'alerte « Greffier
    /// signataire » le dit (GetAlertesDecision, :321-326). Sinon la decision reste sans greffier : « Pas de greffier ».
    /// </summary>
    internal static Decision AvecGreffierConnecte(Decision d, (int Id, string Nom, string Abrege, int Utilisateur)? greffier)
        => EtatDe(d.EtatOodrive).Groupe == PourLeGreffier && d.EditionHorsReda && d.IdGreffier is null && greffier is { } g
            ? d with { IdGreffier = g.Id, Greffier = g.Nom, AbregeGreffier = g.Abrege, UtilisateurGreffier = g.Utilisateur, GreffierConnecte = true }
            : d;

    /// <summary>
    /// Le texte de la signature du greffier (TraiterDecisionsASignerParGreffier, MetierSignJud.cs:1044-1053) : « Signé électroniquement par
    /// <prenom nom> » (LibelleGreffier, :825 et :848), puis « , un greffier ayant assuré la mise à disposition » pour un greffier remplacant
    /// (DOCUMENT_DOSSIER.DCMDS_POUR_LE_GREFFIER, :456, :784), sinon « , <statut developpe> » (STATUT.R_STATUT_DEVELOPPE_EDIT du GRASS_STATUT,
    /// :827 et :850) -- rien de plus sans statut connu (STATUT.GetSTATUT rend null, STATUT.cs:39-50). Le greffier est celui de la decision,
    /// ou celui de l'agent (AvecGreffierConnecte) : le meme GRASS_ID_GRASS. Le document du dossier est le dernier, comme la liste
    /// (LecteurSignatureElectronique : DCMDS_POUR_LE_PRESIDENT).
    /// </summary>
    private static async Task<string> TexteSignatureGreffierAsync(GesteEnCours geste, Decision d, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT ISNULL(g.GRASS_PRENOM, '') + ' ' + ISNULL(g.GRASS_NOM, '') AS PrenomNom, s.R_STATUT_DEVELOPPE_EDIT AS Statut,
                   CONVERT(bit, ISNULL((SELECT TOP (1) dm.DCMDS_POUR_LE_GREFFIER FROM v2.DOCUMENT_DOSSIER AS dm
                                        WHERE dm.DCMDS_VALEUR_ID_METIER = @d ORDER BY dm.DCMDS_ID_DCMDS DESC), 0)) AS Remplacant
            FROM v2.GREFFIER_ASSERMENTE AS g LEFT JOIN v2.STATUT AS s ON s.R_STATUT_VALEUR = g.GRASS_STATUT
            WHERE g.GRASS_ID_GRASS = @g
            """, ct, new SqlParameter("@d", d.Id), new SqlParameter("@g", d.IdGreffier!.Value));
        // fix-ok: mesure -- RIG v2 ecrit OODDS_TEXT_SIGNATURE_GREFFIER et OODDS_GUID_DOSSIER_OO_GREFFIER avant CertSign (MetierSignJud.cs:1039-1053),
        // la V3 ne les ecrivait pas (UPDATE de « Signer les décisions » sans ces colonnes) : ecart releve par le controle du 8e passage.
        if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Greffier {d.IdGreffier} introuvable : il vient pourtant de la liste lue dans la même transaction.");
        var texte = "Signé électroniquement par " + FormeLigne.Texte(r, "PrenomNom");
        if (r["Remplacant"] is true) return texte + ", un greffier ayant assuré la mise à disposition";
        return r["Statut"] is DBNull ? texte : texte + ", " + FormeLigne.Texte(r, "Statut");
    }

    private static async Task<int> TaillePaquetJugeAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Valeur FROM soc.Reglage WHERE Code = 'SIGNJUD_NB_DJ_LOT_ENVOI_JUGE'", ct);
        return await r.ReadAsync(ct) && int.TryParse(FormeLigne.Texte(r, "Valeur"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 99999;
    }

    /// <summary>Les erreurs de RIG v2 qui interdisent le geste <paramref name="geste"/> sur <paramref name="d"/>, dans leur ordre ; vide
    /// sinon (CanSignature, :345-357 : une seule erreur metier et la decision ne se signe pas). <paramref name="utilisateur"/> : l'utilisateur
    /// RIG v2 de l'agent (soc.Compte.IdV2).</summary>
    internal static List<string> Erreurs(string geste, Decision d, int? utilisateur)
    {
        if (geste == Corriger)
            return d.EtatOodrive is null || d.EtatOodrive is "SIGNE_GREFFIER" or "A_CORRIGER"
                ? [$"la décision {(d.EtatOodrive is null ? "n'est pas passée par Oodrive" : d.EtatOodrive == "A_CORRIGER" ? "est déjà à corriger" : "est signée par le greffier")} : elle ne passe pas « à corriger »."]
                : [];
        var (groupe, etat) = EtatDe(d.EtatOodrive);
        if (geste == EnvoyerAuJuge && !(groupe == PourLeJuge && etat is "AFaire" or "EnCours"))
            return ["la décision n'est ni à envoyer ni à corriger : elle ne part pas au juge."];
        if (geste == Signer && !(groupe == PourLeGreffier && etat == "AFaire"))
            return ["la décision n'est pas signée par le juge : le greffier ne la contresigne pas."];
        return ErreursMetier(d, utilisateur, agentConnu: true);
    }

    /// <summary>
    /// TOUTES les erreurs metier de la decision pour son signataire -- le juge dans l'onglet « Pour le juge », le greffier dans l'autre --,
    /// au mot pres et dans l'ordre de SignJudDecision.UpdateErreursMetier (:500-553). Le geste les refuse (<see cref="Erreurs"/>), la liste
    /// les montre en rouge sur la ligne (LecteurSignatureElectronique, LigneLue.Erreur ; lot 1 du plan-0b5d53ce, 03/12/2026).
    /// <paramref name="agentConnu"/> faux (la liste, qui ne sait pas qui la lit) : « Vous n'êtes pas le greffier signataire » n'y est pas
    /// controle, le geste le controle. « Il y a deux juges (greffiers) différents » : le juge (greffier) de la REDA et celui de la decision,
    /// tous deux poses et differents (MetierSignJud.cs:804-809, :818-823) ; les requetes en GED (:802, :839 ; SignJudDecision.cs:516-517) :
    /// lot 10 du plan-0b5d53ce, 3e passage (03/12/2026).
    /// </summary>
    internal static List<string> ErreursMetier(Decision d, int? utilisateur, bool agentConnu)
    {
        var (groupe, etat) = EtatDe(d.EtatOodrive);
        var erreurs = new List<string>();
        if (d.IdJuge is null) erreurs.Add("Pas de juge");
        // Sans greffier, une decision du greffier editee hors REDA prend celui de l'agent qui signe (AvecGreffierConnecte) : la liste, qui ne
        // sait pas qui la lit, ne la refuse pas ; le geste la refuse si l'agent n'est pas greffier (RIG v2 : IdGreffier reste nul, :845-853).
        if (d.IdGreffier is null && (agentConnu || !(groupe == PourLeGreffier && d.EditionHorsReda))) erreurs.Add("Pas de greffier");
        if (d.DeuxJuges) erreurs.Add("Il y a deux juges différents définit dans la décision judiciaire et en REDA");
        if (d.DeuxGreffiers) erreurs.Add("Il y a deux greffiers différents définit dans la décision judiciaire et en REDA");
        if (etat == "Rejetee") erreurs.Add($"Erreur sur le traitement de la signature, état :{d.EtatOodrive}");
        if (d.Prevue is null && d.EditionsReda == 0) erreurs.Add("Date prévue vide");
        if (groupe == PourLeJuge)
        {
            if (d.EditionsHorsReda > 1) erreurs.Add("Plusieurs décisions éditées, allez en POOL_EDIT pour n'en garder qu'une");
            if (d.EditionsHorsReda == 0 && d.EditionsReda == 0) erreurs.Add("Pas d'édition de la décision");
            if (d.EditionsHorsReda != 0 && d.EditionsReda != 0) erreurs.Add("Édition de la décision en REDA et hors REDA");
            // IsRequeteObligatoire (SignJudDecision.cs:274-277) : une requete pour une IP ; NumberGedRequete : les requetes de l'instance
            // en GED (COUNT_GED_REQUETE, MetierSignJud.cs:492 -- LecteurSignatureElectronique.Requete).
            if (d.RequeteSaisine && d.TypeInstance == "IP" && d.RequetesGed == 0) erreurs.Add("Pas de requête en GED");
            if (d.RequeteSaisine && d.RequetesGed > 1) erreurs.Add("Plusieurs requêtes en GED");
            if (d.IdJuge is not null)
            {
                if (d.MailJuge.Length == 0) erreurs.Add("Pas de mail pour le juge");
                if (d.TypesDematJuge.Length == 0) erreurs.Add("Le juge n'a pas de clé électronique paramétré");
                else if (!d.TypesDematJuge.Contains(d.TypeInstance, StringComparison.Ordinal))
                    erreurs.Add("Le juge n'est pas paramétré pour signer électroniquement ce type d'instance");
            }
            if (d.EtatOodrive == "A_CORRIGER")
            {
                if (d.EtatRedaction is "" or "0" && d.Rendue is not null) erreurs.Add("L'ORDOSIGN a été fait");
                if (d.EtatRedaction is not ("" or "0" or "3")) erreurs.Add("L'état de rédaction en REDA n'est pas correct");
            }
            return erreurs;
        }
        // Le greffier : le signataire n'est controle que sur une decision a contresigner (EtatSignature AEnvoyer) qui a son greffier.
        if (etat == "AFaire" && d.IdGreffier is not null)
        {
            if (d.UtilisateurGreffier is null) erreurs.Add("Utilisateur RIG non paramétré pour le greffier");
            else if (agentConnu && d.UtilisateurGreffier != utilisateur) erreurs.Add("Vous n'êtes pas le greffier signataire");
        }
        if (!d.PieceNumerisee) erreurs.Add("Pièce numérisée non cochée dans la décision");
        return erreurs;
    }
}
