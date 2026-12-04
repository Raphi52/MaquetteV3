using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurEditionsAttente;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// ENREGISTRER LES CHANGEMENTS DU PANNEAU EDITIONS sur les demandes d'edition EN ATTENTE d'une affaire (v2.DEMANDE_EDITION de la base du
/// greffe). Plan « Panneau Editions : lire les vraies editions en attente de l'affaire, Valider les » (plan-8b84ee34, fil chef conv-2338),
/// lot 2, 03/12/2026. Route : RoutesEditionsAttente.Enregistrer (ModuleEditionsAttente.cs) ; contrat : Contrats/Socle/EditionsAttente.cs ;
/// la lecture, le tableau phases x canaux et ses sources ([PH], [SAV], [GRP], [DIF], [TAB]...) : en-tete de LecteurEditionsAttente.cs.
/// Joue dans la transaction et le journal des gestes du socle (GesteEnCours, EcrivainsEcrans.JouerAsync pour un ecran fait main), comme
/// EcrivainEditionsDifferees.cs : un refus annule tout, RIEN n'est ecrit ni trace.
///
/// LE GESTE DE RIG v2 REPRIS : PROC_EDT_DIFF, le seul qui modifie EN PLACE une edition deja en file parmi les sources lues ([DIF],
/// OPE_LISTE_LOT.cs:53-87) ; le tableau d'editions (PROC_TABLEAU_LOT3, [TAB]) cree une nouvelle edition, ce que le plan exclut. D'ou :
/// UPDATE v2.DEMANDE_EDITION des SEULES colonnes changees, AUCUNE ligne inseree (ni edition, ni ligne Tribunal digital, ni groupe).
///
/// CONTROLES, tous joues avant la premiere ecriture, chaque faute rendue sur sa ligne (ChampEnErreur, Id = l'edition, Champ = la colonne
/// du panneau, ColonnesEditionAttente) :
///   1. l'envoi porte au moins un changement, une fois par edition ;
///   2. l'affaire est rattachee : rec.DossierRcs par numero de gestion ET SIREN (LecteurEditionsAttente.RequeteDossier, le meme motif) ;
///   3. l'edition existe et APPARTIENT a l'affaire : sa demande porte ce dossier (DMND_ID_DSRCS, GetIEDITION_VGEDByDossierRCS) ;
///   4. elle est ENCORE EN ATTENTE : phase de PhasesModifiables ou PhasesEnCours ; E, EZ et toute autre = emise, rien n'y change ;
///   5. le CANAL est encore modifiable dans cette phase (tableau du lot 1) : en cours (CT, IT, GT, PT) rien ; imprimante et lot figes des
///      que l'edition est dans un groupe d'impression ([GRP]) ; Tribunal digital : la case ne change pas ici (ci-dessous) ;
///   6. les regles de RIG v2, OPE_TAB_LOT3._VerifierLot2 (RIG\DLL\Processus\PROC_TABLEAU_LOT3\Processus\OPE_TAB_LOT3.cs), au mot pres, sur
///      l'etat qu'aurait l'edition apres le changement, pour le canal change :
///        - courriel coche : chaque adresse (separees par « ; ») suit RegEx.Email (Outils\DLL\RigTools\TOOLS\RegEx.cs:17-19, IsMatch :61-68)
///          -- « Le courriel (x) n'est pas correct. » (:644-649) ; sans adresse, ou sans modele de courriel (DMNED_EMAIL_TYPE, celui que le
///          batch d'envoi lit : EditionLot2EnvoieMail.cs:104-110) -- les deux messages de :651-660 ;
///        - impression cochee sans imprimante ni file differee -- « Vous n'avez pas sélectionné de file différée ni d'imprimante. »
///          (:698-699 ; RIG v2 refuse le meme cas en :680-683 par « L'imprimante  n'existe pas. ») ;
///        - exemplaires : plus de 0 -- « Attention, le nombre d'exemplaire d'une édition doit être positif » (:695-696) ;
///   7. une edition a imprimer, hors de tout groupe, dans une file differee (DMNED_LOT d'un lot non direct) rejoint le groupe EN COURS de
///      son lot, comme a la validation de RIG v2 (TableauEditionLot2Parametre.cs:204-232, GroupeImpression.GetGroupeImpressionEnCoursParLot,
///      GroupeImpression.cs:63-71 : phase I, sans date de fin, le plus recent) ; RIG v2 en cree un s'il n'y en a pas -- ICI refuse, rien
///      n'est insere. Un lot direct (v2.LOT.LOT_DIRECT, ou aucun lot) n'a pas de groupe : le moteur le cree (:219-224).
///
/// ECRITURE : les colonnes changees seules ; decochee, une edition prete a imprimer (P) passe emise (E) -- RequeteSauve, DemandeEdition.cs:
/// 1124-1131, et [DIF] :58-63 ; elle RESTE dans son groupe, barree, comme dans EcrivainEditionsDifferees.cs (le retrait du groupe se fait
/// a la cloture du lot, EcrivainEditionsDifferees.CloturerAsync). Trace : famille « demande », « a modifie », une par edition, avant et apres
/// des seules colonnes changees.
///
/// NON REPRIS (nomme) :
///   - la case Tribunal digital : cochee, il faudrait AJOUTER la ligne v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL (RIG v2 la pose a la creation de
///     l'edition, DemandeEdition.cs:3310-3319) ; decochee, la RETIRER -- le flux Tribunal digital prend toute ligne d'une edition emise
///     ([TRD], TRIDEdiSortantDETD.cs:115-118) : ni l'un ni l'autre n'est une mise a jour. Refuse, avec son motif ;
///   - DMNED_MODE_ENVOI, que DemandeEdition._MAJModeEnvoi (:1235-1280) recalcule quand le parametre MODE_ENVOI_LRAR_ACTIF du greffe est
///     actif ; le sujet et le corps du courriel (le batch prend ceux du modele quand ils sont vides, EditionLot2EnvoieMail.cs:113-114) ;
///   - les controles de RIG v2 sur ce que le panneau ne montre pas : existence de l'imprimante et du type de papier (_IsImprimanteExists,
///     _IsTypePapierExists), document interne, avertissement non bloquant au-dela de 20 exemplaires (:692-693) ; le coffre-fort d'un
///     greffe qui n'en a pas (IEditionIsEnvoiAuCoffre, DemandeEdition.cs:3602-3607).
/// </summary>
// fix-ok: pas un correctif -- fichier neuf du lot 2 (plan-8b84ee34) ; ses deux retouches, a la redaction, rangent les regles d'impression
// sous le refus « imprimante figee » : une edition groupee ne recoit pas un second refus sur le meme canal.
internal static partial class EcrivainEditionsAttente
{
    /// <summary>Le nom de l'ecran au journal des gestes : le panneau Editions de la vue du dossier.</summary>
    internal const string Ecran = "Éditions de l'affaire";

    internal const string AucunChangement = "Aucun changement : rien n'est enregistré.";

    /// <summary>OPE_TAB_LOT3.cs:698-699, au mot pres.</summary>
    internal const string SansImprimante = "Vous n'avez pas sélectionné de file différée ni d'imprimante.";

    /// <summary>OPE_TAB_LOT3.cs:695-696, au mot pres.</summary>
    internal const string ExemplairesNuls = "Attention, le nombre d'exemplaire d'une édition doit être positif";

    /// <summary>OPE_TAB_LOT3.cs:647, au mot pres.</summary>
    internal static string CourrielIncorrect(string faux) => $"Le courriel ({faux}) n'est pas correct.";

    /// <summary>OPE_TAB_LOT3.cs:654-655, au mot pres (l'adresse vide est ecrite telle quelle, comme RIG v2).</summary>
    internal static string CourrielVide(string adresse)
        => $"L'envoi par courriel nécessite un courriel valide et le type de message à envoyer. Le courriel {adresse} n'est pas correct.";

    /// <summary>OPE_TAB_LOT3.cs:657-658, au mot pres.</summary>
    internal static string SansModeleCourriel(string type)
        => $"L'envoi par courriel nécessite le type de message à envoyer. Le modèle de courriel {type} n'est pas correct.";

    internal static string AutreAffaire(int id, string numero) => $"L'édition {id} n'est pas une édition de l'affaire {numero} : rien n'y est modifié.";

    internal static string PlusEnAttente(string document, string phase)
        => $"L'édition « {document} » n'est plus en attente (phase « {Libelles.GetValueOrDefault(phase, phase)} ») : rien n'y est modifiable.";

    internal static string EnCours(string document, string phase)
        => $"L'édition « {document} » est en cours de traitement par la chaîne d'édition de RIG v2 (phase « {Libelles.GetValueOrDefault(phase, phase)} ») : "
           + "rien n'y est modifiable.";

    internal static string ImprimanteFigee(string document, string groupe)
        => $"L'édition « {document} » est déjà dans le groupe d'impression {groupe} : elle s'imprime sur l'imprimante et dans le lot du groupe, "
           + "qui ne se changent plus.";

    internal static string TribunalFige(string document, bool coche)
        => $"Le Tribunal digital de l'édition « {document} » ne se {(coche ? "coche" : "décoche")} pas sur une édition déjà en file : "
           + "RIG v2 le pose à la création de l'édition.";

    internal static string SansLotOuvert(string document, string lot)
        => $"Aucun lot « {lot} » ouvert dans les éditions différées : l'édition « {document} » ne peut pas y être rangée (rien n'est créé ici).";

    /// <summary>RegEx.Email de RIG v2 (RegEx.cs:17-19) : une adresse simple, ou nommee « Nom &lt;adresse&gt; ».</summary>
    [GeneratedRegex(@"^([a-zA-Z0-9]+(([\.\-_+][a-zA-Z0-9]+)+)?)@(([a-zA-Z0-9]+[\.\-_])+[a-zA-Z]+)$|^[^;<]*<([a-zA-Z0-9]+(([\.\-_+][a-zA-Z0-9]+)+)?)@(([a-zA-Z0-9]+[\.\-_])+[a-zA-Z]+)>$",
                    RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    /// <summary>L'edition telle que la base la porte, verrouillee jusqu'a la fin du geste (UPDLOCK) : le service d'edition de RIG v2 ne
    /// change pas sa phase entre le controle et l'ecriture.</summary>
    private const string RequeteEdition = """
        SELECT e.DMNED_ID_DMNED, d.DMND_ID_DSRCS, e.DMNED_PHASE_TRAITEMENT, e.DMNED_LIBELLE_DOCUMENT, e.DMNED_DESIGNATION_DESTINATAIRE,
               e.DMNED_NUM_GROUPE, e.DMNED_LOT, g.GPIMP_NOM_LOT, g.GPIMP_NOM_IMPRIMANTE, e.DMNED_IMPRESSION, e.DMNED_NOMBRE_EXEMPLAIRE,
               e.DMNED_IMPRIMANTE, e.DMNED_ENVOI_AU_COFFRE, e.DMNED_NOM_COFFRE_FORT, e.DMNED_ENVOI_PAR_MAIL, e.DMNED_ADRESSE_MAIL_DESTINATAIRE,
               e.DMNED_EMAIL_TYPE,
               CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION_TRIBUNAL_DIGITAL AS t WHERE t.DETD_ID_DMNED = e.DMNED_ID_DMNED)
                                 THEN 1 ELSE 0 END) AS TRIBUNAL
        FROM v2.DEMANDE_EDITION AS e WITH (UPDLOCK, ROWLOCK)
        LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND
        LEFT JOIN v2.GROUPE_IMPRESSION AS g ON g.GPIMP_NUM_GROUPE = e.DMNED_NUM_GROUPE
        WHERE e.DMNED_ID_DMNED = @id
        """;

    /// <summary>Le groupe en cours d'un lot non direct (GroupeImpression.cs:63-71) ; vide si le lot est direct (v2.LOT.LOT_DIRECT) ;
    /// null s'il n'y en a pas.</summary>
    private const string RequeteGroupeDuLot = """
        SELECT CASE WHEN EXISTS (SELECT 1 FROM v2.LOT AS l WHERE UPPER(l.LOT_NOM) = UPPER(@lot) AND l.LOT_DIRECT = 1) THEN ''
                    ELSE (SELECT TOP (1) g.GPIMP_NUM_GROUPE FROM v2.GROUPE_IMPRESSION AS g
                          WHERE g.GPIMP_PHASE_TRAITEMENT = 'I' AND g.GPIMP_NOM_LOT = UPPER(@lot) AND g.GPIMP_DATE_FIN IS NULL
                          ORDER BY g.GPIMP_DATE_DEBUT DESC) END
        """;

    private sealed record Edition(int Id, int? Dossier, string Phase, string Document, string Destinataire, string Groupe, string Lot,
                                  string Imprimante, bool Impression, int? Exemplaires, bool Coffre, string NomCoffre, bool Courriel,
                                  string Adresse, string TypeCourriel, bool Tribunal);

    /// <summary>Une colonne changee : son nom dans la base, sa valeur, et ce que la trace en dit avant et apres.</summary>
    private sealed record Colonne(string Nom, object? Valeur, string Libelle, string Avant, string Apres);

    /// <summary>Joue <paramref name="demande"/> : les controles (en-tete), puis l'ecriture des colonnes changees.</summary>
    internal static async Task<IssueGeste> JouerAsync(GesteEnCours geste, ChangementsEditionsAttente demande, CancellationToken ct)
    {
        var changements = demande.Changements ?? [];
        if (changements.Length == 0) return IssueGeste.Refuser(AucunChangement);
        if (changements.GroupBy(c => c.Id).FirstOrDefault(g => g.Count() > 1) is { } deux)
            return IssueGeste.Refuser($"L'édition {deux.Key} est changée deux fois dans le même envoi : rien n'est enregistré.");

        var numero = (demande.Numero ?? "").Trim();
        var siren = Siren(demande.Siren);
        int? dossier = null;
        if (numero.Length > 0)
            await using (var r = await geste.LireAsync(RequeteDossier, ct, new SqlParameter("@numero", numero), new SqlParameter("@siren", siren)))
                if (await r.ReadAsync(ct)) dossier = r.GetInt32(0);
        if (dossier is null) return IssueGeste.Refuser(MotifNonRattachee(numero, siren));

        var erreurs = new List<ChampEnErreur>();
        var ecritures = new List<(Edition Edition, List<Colonne> Colonnes)>();
        foreach (var c in changements)
        {
            var id = c.Id.ToString(CultureInfo.InvariantCulture);
            void Faute(string colonne, string message) => erreurs.Add(new ChampEnErreur(colonne, message) { Id = id });

            if (await EditionAsync(geste, c.Id, ct) is not { } e) { Faute("", $"L'édition {c.Id} n'est pas dans la file des éditions de la base."); continue; }
            if (e.Dossier != dossier) { Faute("", AutreAffaire(c.Id, numero)); continue; }
            if (PhasesEnCours.Contains(e.Phase)) { Faute("", EnCours(e.Document, e.Phase)); continue; }
            if (!PhasesModifiables.Contains(e.Phase)) { Faute("", PlusEnAttente(e.Document, e.Phase)); continue; }

            var colonnes = new List<Colonne>();
            static string OuiNon(bool b) => b ? "oui" : "non";
            static string Texte(string? s) => (s ?? "").Trim();

            // IMPRESSION : la case, les exemplaires (toute phase en attente) ; l'imprimante et le lot, hors groupe seulement ([GRP]).
            var impression = c.Impression ?? e.Impression;
            if (impression != e.Impression)
            {
                colonnes.Add(new("DMNED_IMPRESSION", impression, "Impression", OuiNon(e.Impression), OuiNon(impression)));
                // RequeteSauve (DemandeEdition.cs:1129-1131) et [DIF] (OPE_LISTE_LOT.cs:61-63) : decochee, une P passe E.
                if (!impression && e.Phase == "P") colonnes.Add(new("DMNED_PHASE_TRAITEMENT", "E", "Phase", Libelles["P"], Libelles["E"]));
            }
            if (c.Exemplaires is { } n)
            {
                if (n <= 0) Faute(ColonnesEditionAttente.Impression, ExemplairesNuls);
                else if (n != e.Exemplaires)
                    colonnes.Add(new("DMNED_NOMBRE_EXEMPLAIRE", n, "Exemplaires", e.Exemplaires?.ToString(CultureInfo.InvariantCulture) ?? "",
                                     n.ToString(CultureInfo.InvariantCulture)));
            }
            var imprimante = c.Imprimante is null ? e.Imprimante : Texte(c.Imprimante);
            var lot = c.Lot is null ? e.Lot : Texte(c.Lot);
            var lotChange = !string.Equals(lot, e.Lot, StringComparison.OrdinalIgnoreCase);
            if ((imprimante != e.Imprimante || lotChange) && e.Groupe.Length > 0)
                Faute(ColonnesEditionAttente.Impression, ImprimanteFigee(e.Document, e.Groupe));
            else if (impression && (impression != e.Impression || imprimante != e.Imprimante || lotChange) && imprimante.Length == 0 && lot.Length == 0)
                Faute(ColonnesEditionAttente.Impression, SansImprimante);
            else
            {
                if (imprimante != e.Imprimante) colonnes.Add(new("DMNED_IMPRIMANTE", NullSiVide(imprimante), "Imprimante", e.Imprimante, imprimante));
                if (lotChange) colonnes.Add(new("DMNED_LOT", NullSiVide(lot), "Lot", e.Lot, lot));
                if (impression && e.Groupe.Length == 0 && lot.Length > 0 && (impression != e.Impression || lotChange))
                {
                    // La validation de RIG v2 range l'edition a imprimer dans le groupe en cours de son lot (en-tete, 7).
                    string? groupe;
                    await using (var r = await geste.LireAsync(RequeteGroupeDuLot, ct, new SqlParameter("@lot", lot)))
                        groupe = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
                    if (groupe is null) Faute(ColonnesEditionAttente.Impression, SansLotOuvert(e.Document, lot));
                    else if (groupe.Length > 0) colonnes.Add(new("DMNED_NUM_GROUPE", groupe, "Groupe d'impression", "", groupe));
                }
            }

            // COFFRE-FORT : la case et le nom du coffre.
            var coffre = c.CoffreFort ?? e.Coffre;
            if (coffre != e.Coffre) colonnes.Add(new("DMNED_ENVOI_AU_COFFRE", coffre, "Coffre-fort", OuiNon(e.Coffre), OuiNon(coffre)));
            if (c.NomCoffreFort is { } nom && Texte(nom) != e.NomCoffre)
                colonnes.Add(new("DMNED_NOM_COFFRE_FORT", NullSiVide(Texte(nom)), "Nom du coffre-fort", e.NomCoffre, Texte(nom)));

            // COURRIEL : la case et les adresses ; les regles de :644-660 sur l'etat d'apres.
            var courriel = c.Courriel ?? e.Courriel;
            var adresse = c.AdresseCourriel is null ? e.Adresse : Texte(c.AdresseCourriel);
            if (courriel != e.Courriel) colonnes.Add(new("DMNED_ENVOI_PAR_MAIL", courriel, "Courriel", OuiNon(e.Courriel), OuiNon(courriel)));
            if (adresse != e.Adresse)
                colonnes.Add(new("DMNED_ADRESSE_MAIL_DESTINATAIRE", NullSiVide(adresse), "Adresse du courriel", e.Adresse, adresse));
            if (courriel && (courriel != e.Courriel || adresse != e.Adresse))
            {
                if (adresse.Length > 0 && adresse.Split(';').FirstOrDefault(a => !Email().IsMatch(a)) is { } faux)
                    Faute(ColonnesEditionAttente.Courriel, CourrielIncorrect(faux));
                if (adresse.Length == 0) Faute(ColonnesEditionAttente.Courriel, CourrielVide(adresse));
                else if (e.TypeCourriel.Length == 0) Faute(ColonnesEditionAttente.Courriel, SansModeleCourriel(e.TypeCourriel));
            }

            // TRIBUNAL DIGITAL : la case ne change pas ici (en-tete, NON REPRIS).
            if (c.TribunalDigital is { } td && td != e.Tribunal) Faute(ColonnesEditionAttente.TribunalDigital, TribunalFige(e.Document, td));

            ecritures.Add((e, colonnes));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());
        var changees = ecritures.Where(x => x.Colonnes.Count > 0).ToList();
        if (changees.Count == 0) return IssueGeste.Refuser(AucunChangement);

        var traces = new List<TraceGeste>();
        foreach (var (e, colonnes) in changees)
        {
            var parametres = colonnes.Select((col, i) => new SqlParameter("@v" + i.ToString(CultureInfo.InvariantCulture), col.Valeur ?? DBNull.Value))
                                     .Append(new SqlParameter("@id", e.Id)).ToArray();
            var ensemble = string.Join(", ", colonnes.Select((col, i) => $"{col.Nom} = @v{i.ToString(CultureInfo.InvariantCulture)}"));
            await geste.EcrireAsync($"UPDATE v2.DEMANDE_EDITION SET {ensemble} WHERE DMNED_ID_DMNED = @id", ct, parametres);
            traces.Add(new TraceGeste("demande", $"l'édition « {e.Document} » pour {e.Destinataire}", e.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                colonnes.ToDictionary(col => col.Libelle, col => col.Avant), colonnes.ToDictionary(col => col.Libelle, col => col.Apres)));
        }
        var message = changees.Count == 1 ? $"Édition « {changees[0].Edition.Document} » enregistrée." : $"{changees.Count} éditions enregistrées.";
        return IssueGeste.Ecrit(message, [.. changees.Select(x => x.Edition.Id.ToString(CultureInfo.InvariantCulture))], [.. traces]);
    }

    /// <summary>L'edition <paramref name="id"/>, verrouillee ; null si la file ne la porte pas. Imprimante et lot : ceux que la lecture
    /// montre (ceux du groupe quand elle y est, LecteurEditionsAttente.Ligne), pour qu'une valeur renvoyee telle quelle ne soit pas un changement.</summary>
    private static async Task<Edition?> EditionAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(RequeteEdition, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string T(string colonne) => FormeLigne.Texte(r, colonne);
        bool Coche(string colonne) => r[colonne] is bool b && b;
        var groupe = T("DMNED_NUM_GROUPE");
        var document = T("DMNED_LIBELLE_DOCUMENT");
        return new Edition(id, r["DMND_ID_DSRCS"] is DBNull ? null : Convert.ToInt32(r["DMND_ID_DSRCS"], CultureInfo.InvariantCulture),
            T("DMNED_PHASE_TRAITEMENT"), document.Length > 0 ? document : $"Édition {id}", T("DMNED_DESIGNATION_DESTINATAIRE"), groupe,
            T("DMNED_LOT") is { Length: > 0 } lot ? lot : T("GPIMP_NOM_LOT"),
            groupe.Length > 0 && T("GPIMP_NOM_IMPRIMANTE") is { Length: > 0 } duGroupe ? duGroupe : T("DMNED_IMPRIMANTE"),
            Coche("DMNED_IMPRESSION"),
            r["DMNED_NOMBRE_EXEMPLAIRE"] is DBNull ? null : Convert.ToInt32(r["DMNED_NOMBRE_EXEMPLAIRE"], CultureInfo.InvariantCulture),
            Coche("DMNED_ENVOI_AU_COFFRE"), T("DMNED_NOM_COFFRE_FORT"), Coche("DMNED_ENVOI_PAR_MAIL"), T("DMNED_ADRESSE_MAIL_DESTINATAIRE"),
            T("DMNED_EMAIL_TYPE"), Coche("TRIBUNAL"));
    }

    private static string? NullSiVide(string s) => s.Length == 0 ? null : s;
}
