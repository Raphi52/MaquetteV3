using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurKbisInterne;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Édition interne d'un Kbis » (PROC_XEX) : « Éditer le Kbis » valide la demande XEX du dossier choisi, comme RIG v2. Mode d'emploi :
/// EcrivainEcran.cs ; les lignes : LecteurKbisInterne.cs. Plan « RIG v3 100 % fonctionnel », lot 13, 27/11/2026.
///
/// SOURCE (ancien RIG) : PROC_XEX (proc_xex.md, Detail OPE) : code processus XEX, non facture (MetierFacture = false,
/// PROC_XEX.Designer.cs:56-58), date de travail = le jour (MetierCodeDateTravail = null, PROC_XEX.cs:18). A la selection du dossier,
/// la demande recoit DMND_ID_DSRCS, DMND_NUM_INDICATIF = DSSRC_NUM_GESTION, DMND_NOM = la designation sans civilite
/// (PROC_XEX.cs:24-27) ; DoValider refuse sans dossier (« if (MetierBase == null) return false », PROC_XEX.cs:37-40). Les demandes XEX
/// de RIG_DEV sont validees (etat V), sans DOSSIER_DEMANDE ni DEMANDE_EDITION.
/// CE QUI S'ECRIT : une demande rcs.Demande validee, numero DMD (EditionsV2.DemandeProcessusValideeAsync), puis son dossier, son
/// indicatif et son nom ; la demande porte l'historique des Kbis internes du dossier (LecteurKbisInterne).
/// L'EXTRAIT POSE POUR LE SERVICE KBIS (lot 12 du plan-0b5d53ce, 04/12/2026) : la ligne d'edition « lot un » que le parametrage du
/// processus XEX prevoit a la validation (v2.PARAMETRE_LIGNE_EDITION, PLGEDT_CODE_PROC = « XEX », mode de selection « Validee » : dans
/// RIG_DEV une seule, KBISXML_1_PDF, rang 1, un exemplaire, non differee, « sceau-et-signature », bac SB, recto verso), ecrite par
/// LignesEditionV2 (LigneEdition.CreateLigneEdition) ; le generateur du Kbis la lit (PlugIn_G_KBIS.cs:22 :
/// ParametreLigneEdition.GetParametreLigneEdition(« XEX », « KBISXML_1_PDF »)). Mesure dans RIG_DEV le 04/12/2026 : les 171 XEX validees
/// depuis 2024 portent chacune UNE ligne KBISXML_1_PDF (transmission PDF, etat I) -- l'ancienne note « aucune demande d'edition » ne
/// regardait que DEMANDE_EDITION. Une base sans ce parametrage ne pose aucune ligne, et le message le dit. L'imprimante est celle du
/// parametre (PLGEDT_IMPRIMANTE) : RIG v2 y met celle du poste de l'agent (« Brouillon » sur les lignes de RIG_DEV), que la V3 ne connait pas.
/// NON REPRIS (nommes) : l'affaire de la demande (DMND_ID_AFFRE), que le moteur de RIG v2 pose et que la fiche rcs.Dossier ne porte pas ;
/// l'agent de la ligne d'edition (LGEDT_ID_UTLST : la V3 identifie l'agent par son compte, voir LignesEditionV2).
/// TRACE : famille « dossier », « a cree », la demande et son numero.
/// </summary>
internal sealed class EcrivainKbisInterne : IEcrivainEcran
{
    public string Procedure => "PROC_XEX";
    public string Ecran => "Édition interne d'un Kbis";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Confirmer];

    internal const string SansDossier = "Choisissez un dossier RCS par son numéro de gestion : RIG v2 ne valide pas sans dossier.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var id] || CriteresConsultation.Entier(id) is not { } idDossier) return IssueGeste.Refuser(SansDossier);
        string numero, designation;
        await using (var r = await geste.LireAsync($"""
            SELECT s.NumeroGestion, {Designation} AS Designation FROM rcs.Dossier AS s
            LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite WHERE s.Id = @id
            """, ct, new SqlParameter("@id", idDossier)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser($"Dossier RCS introuvable dans la base du greffe ({id}).");
            numero = FormeLigne.Texte(r, "NumeroGestion");
            designation = FormeLigne.Texte(r, "Designation");
        }
        var (idDemande, numeroDemande, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, "XEX", designation, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        await geste.EcrireAsync("UPDATE rcs.Demande SET NumeroIndicatif = @numero WHERE Id = @demande;" + DemandesRcs.Lier("IdDossier", "@dossier", "@demande"), ct,
            new SqlParameter("@dossier", idDossier), new SqlParameter("@numero", numero.Length > 14 ? numero[..14] : numero),
            new SqlParameter("@demande", idDemande));
        // L'extrait pose pour le service Kbis : les lignes « lot un » du parametrage XEX (en-tete), lues puis ecrites dans la transaction.
        var lignes = new List<(string Code, string? Imprimante, string Sceau, string Bac, short Ordre, short Nombre, bool Differe, bool RectoVerso)>();
        if (await DemandeClotureeV2.TableAsync(geste, "v2.PARAMETRE_LIGNE_EDITION", ct))
            await using (var p = await geste.LireAsync("""
                SELECT PLGEDT_CODE_MODELE_DOC, PLGEDT_IMPRIMANTE, PLGEDT_SIGNATURE, PLGEDT_IMP_BAC, PLGEDT_NUM_ORDRE, PLGEDT_NB_EXEMPLAIRE,
                       PLGEDT_DIFFERE, PLGEDT_RECTO_VERSO
                FROM v2.PARAMETRE_LIGNE_EDITION WHERE PLGEDT_CODE_PROC = 'XEX' AND PLGEDT_MODE_SELECTION = 'Validee' ORDER BY PLGEDT_NUM_ORDRE, PLGEDT_ID_PLGEDT
                """, ct))
                while (await p.ReadAsync(ct))
                    lignes.Add((FormeLigne.Texte(p, "PLGEDT_CODE_MODELE_DOC"), FormeLigne.Texte(p, "PLGEDT_IMPRIMANTE") is { Length: > 0 } imp ? imp : null,
                        FormeLigne.Texte(p, "PLGEDT_SIGNATURE") is { Length: > 0 } sceau ? sceau : LignesEditionV2.SansSceau,
                        FormeLigne.Texte(p, "PLGEDT_IMP_BAC") is { Length: > 0 } bac ? bac : "NORMAL",
                        Convert.ToInt16(p["PLGEDT_NUM_ORDRE"] is DBNull ? 1 : p["PLGEDT_NUM_ORDRE"], System.Globalization.CultureInfo.InvariantCulture),
                        Convert.ToInt16(p["PLGEDT_NB_EXEMPLAIRE"] is DBNull ? 1 : p["PLGEDT_NB_EXEMPLAIRE"], System.Globalization.CultureInfo.InvariantCulture),
                        p["PLGEDT_DIFFERE"] is true, p["PLGEDT_RECTO_VERSO"] is true));
        foreach (var l in lignes)
            await LignesEditionV2.AjouterAsync(geste, idDemande, l.Code, l.Ordre, l.Imprimante, l.Sceau, ct, l.Nombre, l.Bac, l.RectoVerso, differe: l.Differe);
        var trace = new TraceGeste("dossier", $"le Kbis interne du dossier {numero}", id, "a cree", null,
            new { Demande = numeroDemande, Processus = "XEX", Dossier = numero, Designation = designation, Editions = lignes.Select(l => l.Code).ToArray() });
        var extrait = lignes.Count == 0
            ? " Aucune édition n'est posée : la base du greffe n'a pas le paramétrage des éditions du processus XEX (PARAMETRE_LIGNE_EDITION)."
            : $" Extrait posé pour le service Kbis : {string.Join(", ", lignes.Select(l => l.Code))}.";
        return IssueGeste.Ecrit($"Kbis interne du dossier {numero} édité : demande {numeroDemande} validée.{extrait}", [id], trace);
    }
}
