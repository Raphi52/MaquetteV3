using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurDestinatairesRedaction;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Destinataires » (PROC_DEST_REDA) : les trois gestes de la grille des destinataires d'une decision redigee, dans la base du greffe --
/// « Modifier » l'edition d'un destinataire et, sur le document REDA de sa decision, la date de delivrance des grosses et les
/// supplements ; « Ajouter » un destinataire divers ; « Supprimer » un destinataire divers. Mode d'emploi : EcrivainEcran.cs ; la grille :
/// LecteurDestinatairesRedaction.cs. Plan « RIG v3 100 % fonctionnel », lot 10, 27/11/2026.
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_DEST_REDA\OPE_DEST_REDA.cs (proc_dest_reda.md, Detail OPE) et la fenetre
/// d'ajout Outils\DLL\RigReda\Internal\FormAjouterDestinataire.cs.
///   MODIFIER -- le bouton VALIDER de l'operation (Toolbar_ButtonClick, :217-280) :
///   - l'edition : le code s'ecrit dans l'ordre G, C, E, L, celui que les cases de la grille recomposent (MetierDataGridView_
///     CellContentClick, :282-308) ; « T » vaut « GC », vide vaut « X » (DestinataireREDA.EditionJugement, :193-197) ; il s'ecrit sur la
///     colonne du destinataire (_EnregistrerDestinataires, :415-466 ; _EnregistrerMandataire, :468-487) ;
///   - le document REDA (DOCUMENT_DOSSIER) : les supplements DCMDS_SUPPLEMENT_GROSSE / _COPIE / _EXPEDI et la date de delivrance des
///     grosses DCMDS_DATE_IMPRESSION_MINUTE (:223-243) ; une date vide s'enregistre vide, avec l'avertissement « La date de délivrance
///     des grosses est obligatoire pour continuer. » (:244-251) -- un avertissement, pas un refus.
///   AJOUTER -- le menu « Ajouter » (_menuAjouter, :146-148 ; _AjouterDestinataire, :405-413) ouvre FormAjouterDestinataire, dont le
///   bouton « Ajouter » saisit un destinataire libre, libelle ET adresse remplis, refuse un doublon (« Ce destinataire est déjà dans la
///   liste ! », rigBtnAjouter_Click, :117-131) ; au retour (form_ShowModalClosed, :150-168), chaque destinataire devient un
///   DESTINATAIRE_DIVERS de la decision (DestinataireREDA(DestinatairePlus, decision), DestinataireREDA.cs:390-399 : DTDIV_ID_DCJDC,
///   DTDIV_TYPE = le code -- vide pour une saisie libre --, DTDIV_DESIGNATION, DTDIV_BLOC_ADRESSE aux « | » changes en retours a la
///   ligne), d'edition « X » s'il n'en a pas (:160), enregistre aussitot (:161).
///   SUPPRIMER -- le menu « Supprimer » (_menuSupprimer, :129-144) : un destinataire divers seulement (« Impossible de supprimer les
///   destinataires de l'instance », :134-135), supprime de DESTINATAIRE_DIVERS apres confirmation (:137-138).
/// CONTROLES, avant toute ecriture :
///   1. le destinataire existe (sa decision a un document REDA) ; pour un ajout, le role a UNE decision redigee (RIG v2 ajoute depuis la
///      decision ouverte, :409) ;
///   2. une edition faite des seules lettres G, C, E, L (une fois chacune), ou X, ou D (par defaut) -- les valeurs de la liste
///      ULT_COMBO_EDITION_JUGEMENT que la grille recompose ;
///   3. un supplement est un nombre (ult_int_*_supp : des champs entiers) ;
///   4. Modifier : quelque chose change, sinon « Veuillez modifier des données. » (:264).
/// Traces : famille « affaire » ; « a modifie » (l'edition, la date et les supplements avant et apres), « a cree » (le destinataire
/// ajoute), « a supprime » (le destinataire supprime).
///
/// LOT 10 DU PLAN-0b5d53ce (03/12/2026) :
///   - AJOUTER un destinataire DE L'INSTANCE (la liste de FormAjouterDestinataire, :55-90, hors parties) : la cellule « Destinataire » le
///     nomme par son code -- un destinataire institutionnel actif (son DTINS_CODE, ou « INST_<type> » s'il est seul de son type), le juge
///     principal (PRINC) ou le mediateur (MARD) de l'instance ; son libelle et son adresse sont repris, DTDIV_TYPE = son code d'entite ;
///   - MODIFIER (enregistrer) une reference de l'instance que les supplements nomment (ligne « I », LecteurDestinatairesRedaction.
///     References) : elle devient un destinataire divers de la decision, DTDIV_TYPE = son code, comme a la validation de la grille de
///     RIG v2 (_EnregistrerDestinataires, :428-438 ; DestinataireREDA.cs:389-396) ;
///   - chaque refus d'une cellule (edition, date, supplement, destinataire, adresse, role) la met EN ROUGE (ChampEnErreur sur le libelle de
///     la colonne ; forme Referentiel, web/src/ecrans/formes/FormeReferentiel.tsx).
///
///   - AJOUTER, toute la liste de l'instance hors parties (2e passage, 03/12/2026, voir CandidatsAsync) : les entites de la PC liee
///     (PC, juges, mandataires et « SC », entourage, dirigeants DIR/PDIR, intervenants, etablissements ETSEXT, creanciers CREAN et
///     CREAN_MDJ, RMPC), celles de la prevention liee (PRV, juges, mandataires, entourage EPRV, dirigeants) et les juridictions
///     exterieures des voies de recours (VREXT) ; un code porte par plusieurs destinataires se precise « CODE/valeur », sinon la cellule
///     passe en rouge avec la liste des choix.
///
/// HORS DE PORTEE (cause constatee, pas un oubli) : les debiteurs d'extension de la PC (DEBITEUR_PC_AUTRE, :1569-1604) -- la table n'existe
/// ni dans RIG_DEV (OBJECT_ID nul, lu le 03/12/2026) ni dans la base V3 qui en est la recopie ; l'instance de travail de la PC
/// (PC.instanceDeTravail, :1912-1925) -- un champ que RIG v2 ne pose qu'en creant la PC, nul pour une decision ouverte ; la comparaison au
/// code du greffe (Common.CodeGreffeRig) des etablissements exterieurs et des voies de recours -- la base V3 du greffe ne porte pas ce
/// code (meme regle qu'EditionsEvenement.OppositionExterieureAsync). Sans objet en V3 : document.ReinitialiserGUIDs et le rechargement du
/// document (la V3 relit la base) ; la boite de confirmation de la suppression (le geste « Supprimer » est l'acte confirme).
/// </summary>
internal sealed class EcrivainDestinatairesRedaction : IEcrivainEcran
{
    public string Procedure => "PROC_DEST_REDA";
    public string Ecran => "Destinataires";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    /// <summary>L'avertissement de RIG v2 sans date de delivrance (OPE_DEST_REDA.cs:246).</summary>
    internal const string DateObligatoire = "La date de délivrance des grosses est obligatoire pour continuer.";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Ajouter => AjouterAsync(geste, ct),
        TypeGeste.Supprimer => SupprimerAsync(geste, ct),
        _ => ModifierAsync(geste, ct),
    };

    /// <summary>Le refus d'une cellule : la colonne passe en rouge avec son message (mecanisme du lot 1, forme Referentiel : lot 10).</summary>
    private static IssueGeste Refus(string colonne, string message) => IssueGeste.Refuser(message, [new ChampEnErreur(colonne, message)]);

    /// <summary>La cellule saisie de la colonne <paramref name="colonne"/> ; null si la grille ne l'envoie pas (inchangee).</summary>
    private static string? Cellule(GesteEnCours geste, string colonne) => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v : null;

    /// <summary>L'edition saisie, normalisee comme RIG v2 (« T » -> « GC », vide -> « X », lettres dans l'ordre G, C, E, L) ; le refus si
    /// elle sort de la grammaire de la grille.</summary>
    private static (string? Code, string? Refus) Edition(string saisie)
    {
        var s = saisie.Trim().ToUpperInvariant();
        s = s switch { "" => "X", "T" => "GC", _ => s };
        if (s is "X" or "D") return (s, null);
        if (s.All(c => c is 'G' or 'C' or 'E' or 'L') && s.Distinct().Count() == s.Length)
            return (string.Concat("GCEL".Where(s.Contains)), null);
        return (null, $"Édition « {s} » inconnue : G (grosse), C (copie), E (expédition), L (lettre de notification), X (aucune) ou D (par défaut).");
    }

    /// <summary>Le document REDA tel que la saisie le laisse : la date et les trois supplements (une colonne absente garde sa valeur).</summary>
    private sealed record Document(DateTime? Date, string Grosses, string Copies, string Expeditions);

    private sealed record RefusCellule(string Colonne, string Message);

    private static (Document? Apres, RefusCellule? Refus) LireDocument(GesteEnCours geste, Document avant)
    {
        var date = avant.Date;
        if (Cellule(geste, ColDate) is { } dateSaisie)
        {
            if (dateSaisie.Trim().Length == 0) date = null;
            else if (CreationV2.Date(dateSaisie.Trim()) is { } lue) date = lue;
            else return (null, new RefusCellule(ColDate, $"« {ColDate} » : date illisible ({dateSaisie})."));
        }
        string Supplement(string colonne, string ancien, ref RefusCellule? refus)
        {
            if (Cellule(geste, colonne) is not { } v) return ancien;
            var t = v.Trim();
            if (t.Length > 0 && !int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out _)) refus ??= new RefusCellule(colonne, $"« {colonne} » : un nombre est attendu ({v}).");
            return t;
        }
        RefusCellule? r = null;
        var apres = new Document(date, Supplement(ColGrosses, avant.Grosses, ref r), Supplement(ColCopies, avant.Copies, ref r),
                                 Supplement(ColExpeditions, avant.Expeditions, ref r));
        return r is null ? (apres, null) : (null, r);
    }

    private static Task EcrireDocumentAsync(GesteEnCours geste, int idDocument, Document d, CancellationToken ct)
        => geste.EcrireAsync("""
            UPDATE v2.DOCUMENT_DOSSIER SET DCMDS_DATE_IMPRESSION_MINUTE = @date, DCMDS_SUPPLEMENT_GROSSE = @g, DCMDS_SUPPLEMENT_COPIE = @c,
                DCMDS_SUPPLEMENT_EXPEDI = @x WHERE DCMDS_ID_DCMDS = @doc
            """, ct, new SqlParameter("@date", (object?)d.Date ?? DBNull.Value), new SqlParameter("@g", d.Grosses), new SqlParameter("@c", d.Copies),
            new SqlParameter("@x", d.Expeditions), new SqlParameter("@doc", idDocument));

    private static object Etat(string edition, Document d)
        => new { Edition = edition, Delivrance = FormeLigne.Date(d.Date), Grosses = d.Grosses, Copies = d.Copies, Expeditions = d.Expeditions };

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (await DestinataireAsync((sql, p) => geste.LireAsync(sql, ct, p), id, ct) is not { } d)
            return IssueGeste.Refuser($"Destinataire introuvable parmi ceux des décisions rédigées ({id}).");

        var edition = d.Edition;
        if (Cellule(geste, ColEdition) is { } saisie)
        {
            var (code, refus) = Edition(saisie);
            if (refus is not null) return Refus(ColEdition, refus);
            edition = code!;
        }
        var avant = new Document(d.Delivrance, d.SupplementGrosse, d.SupplementCopie, d.SupplementExpedition);
        var (lu, refusDocument) = LireDocument(geste, avant);
        if (refusDocument is not null || lu is not { } apres) return Refus(refusDocument!.Colonne, refusDocument.Message);

        var editionChange = edition != d.Edition;
        var documentChange = apres != avant;
        if (!editionChange && !documentChange && d.Sorte != 'I') return IssueGeste.Refuser("Veuillez modifier des données.");

        if (d.Sorte == 'I')
        {
            // Une reference de l'instance que les supplements nomment (LecteurDestinatairesRedaction.References) devient, a l'enregistrement de
            // la grille, un destinataire divers de la decision (_EnregistrerDestinataires, OPE_DEST_REDA.cs:428-438) : DestinataireREDA(
            // DestinatairePlus, decision), DestinataireREDA.cs:389-396 -- DTDIV_TYPE = son code tel quel (PRV, EXPPC, CTRL...), sa designation,
            // son adresse (vide : NULL, comme l'ajout), l'edition.
            var type = d.CodeInstitutionnel;
            var idDivers = await geste.InsererAsync("v2.DESTINATAIRE_DIVERS", "DTDIV_ID_DTDIV", new Dictionary<string, object?>
            {
                ["DTDIV_ID_DCJDC"] = d.IdDecision, ["DTDIV_TYPE"] = type, ["DTDIV_DESIGNATION"] = d.Nom,
                ["DTDIV_BLOC_ADRESSE"] = d.Adresse.Length == 0 ? null : d.Adresse, ["DTDIV_EDITION_JUGEMENT"] = edition,
            }, ct);
            if (documentChange) await EcrireDocumentAsync(geste, d.IdDocument, apres, ct);
            var idLigne = "D-" + idDivers.ToString(CultureInfo.InvariantCulture);
            var traceI = new TraceGeste("affaire", $"le destinataire {d.Nom} de la décision du rôle {d.Role}", idLigne, "a cree", null,
                new { Destinataire = d.Nom, Type = type, Adresse = d.Adresse, Edition = edition });
            return IssueGeste.Ecrit($"Destinataire {d.Nom} ({type}) enregistré pour la décision du rôle {d.Role} : {LibelleEdition(edition)}."
                                    + (apres.Date is null ? " " + DateObligatoire : ""), [idLigne], traceI);
        }
        if (editionChange)
        {
            var (table, colonne, cle) = d.Sorte switch
            {
                'D' => ("v2.DESTINATAIRE_DIVERS", "DTDIV_EDITION_JUGEMENT", "DTDIV_ID_DTDIV"),
                'M' => ("v2.PARTIE", "PRT_MANDATAIRE_EDITION_JUGEMENT", "PRT_ID_PRT"),
                'L' => ("v2.PARTIE", "PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT", "PRT_ID_PRT"),
                _ => ("v2.PARTIE", "PRT_EDITION_JUGEMENT", "PRT_ID_PRT"),
            };
            await geste.EcrireAsync($"UPDATE {table} SET {colonne} = @e WHERE {cle} = @k", ct, new SqlParameter("@e", edition), new SqlParameter("@k", d.IdDestinataire));
        }
        if (documentChange) await EcrireDocumentAsync(geste, d.IdDocument, apres, ct);

        var trace = new TraceGeste("affaire", $"le destinataire {d.Nom} de la décision du rôle {d.Role}", d.Id, "a modifie", Etat(d.Edition, avant), Etat(edition, apres));
        var message = $"Destinataire {d.Nom} enregistré : {LibelleEdition(edition)}." + (apres.Date is null ? " " + DateObligatoire : "");
        return IssueGeste.Ecrit(message, [d.Id], trace);
    }

    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var role = (Cellule(geste, ColRole) ?? "").Replace(" ", "", StringComparison.Ordinal).Trim();
        if (role.Length == 0) return Refus(ColRole, $"« {ColRole} » : le rôle de la décision rédigée qui reçoit le destinataire est obligatoire.");
        var decisions = await DecisionsDuRoleAsync((sql, p) => geste.LireAsync(sql, ct, p), role, ct);
        if (decisions.Count == 0) return Refus(ColRole, $"Aucune décision rédigée (document REDA) pour le rôle {role} : RIG v2 n'ouvre les destinataires que d'une décision rédigée.");
        if (decisions.Count > 1)
            return Refus(ColRole, $"Le rôle {role} a {decisions.Count} décisions rédigées : RIG v2 ajoute le destinataire depuis la décision ouverte, ajoutez-le depuis RIG v2.");
        var (decision, idDocument) = decisions[0];

        // FormAjouterDestinataire : un destinataire DE L'INSTANCE coche dans la liste (ChargerDestinataires, :55-90 : son code, son libelle, son
        // adresse ; DTDIV_TYPE = ce code, DestinataireREDA.cs:390-399), ou une saisie libre (rigBtnAjouter_Click, :117-131 : libelle et adresse,
        // tous deux remplis ; code vide). La cellule « Destinataire » nomme le destinataire de l'instance par son code (voir InstanceAsync).
        var saisi = Cellule(geste, ColDestinataire)?.Trim() ?? "";
        var (retenu, ambigu) = await InstanceAsync(geste, saisi, decision, ct);
        if (ambigu is not null) return Refus(ColDestinataire, ambigu);
        var (type, libelle, adresse) = retenu is not null ? (retenu.Code, retenu.Libelle, retenu.Adresse) : ((string?)null, saisi,
            (Cellule(geste, ColAdresse) ?? "").Replace("|", Environment.NewLine, StringComparison.Ordinal).Trim());
        if (libelle.Length == 0)
            return Refus(ColDestinataire, "Le libellé du destinataire est obligatoire (ou le code d'un destinataire de l'instance : PC, PRV, une fonction de juge ou de mandataire, DIR, PDIR, CREAN, VREXT, RMPC, PRINC, MARD, INST_<type>, le code d'un destinataire institutionnel...).");
        if (adresse.Length == 0 && type is null)
            return Refus(ColAdresse, "L'adresse du destinataire est obligatoire : RIG v2 n'ajoute pas un destinataire libre sans elle.");

        var edition = "X";
        if (Cellule(geste, ColEdition) is { } saisie && saisie.Trim().Length > 0)
        {
            var (code, refus) = Edition(saisie);
            if (refus is not null) return Refus(ColEdition, refus);
            edition = code!;
        }

        // Le doublon (FormAjouterDestinataire._Existe, :136-143 : meme code, libelle et adresse) parmi les destinataires divers de la decision.
        await using (var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM v2.DESTINATAIRE_DIVERS WHERE DTDIV_ID_DCJDC = @dj AND ISNULL(DTDIV_TYPE, '') = @t AND DTDIV_DESIGNATION = @l
                AND REPLACE(ISNULL(DTDIV_BLOC_ADRESSE, ''), CHAR(13), '') = REPLACE(@a, CHAR(13), '')
            """, ct, new SqlParameter("@dj", decision), new SqlParameter("@t", type ?? ""), new SqlParameter("@l", libelle), new SqlParameter("@a", adresse)))
        {
            await r.ReadAsync(ct);
            if (r.GetInt32(0) > 0) return Refus(ColDestinataire, "Ce destinataire est déjà dans la liste !");
        }

        // La date et les supplements de la decision, si la ligne ajoutee les porte (les memes colonnes que Modifier).
        Document? avant = null, apres = null;
        if (new[] { ColDate, ColGrosses, ColCopies, ColExpeditions }.Any(c => !string.IsNullOrWhiteSpace(Cellule(geste, c))))
        {
            await using (var r = await geste.LireAsync("""
                SELECT DCMDS_DATE_IMPRESSION_MINUTE, DCMDS_SUPPLEMENT_GROSSE, DCMDS_SUPPLEMENT_COPIE, DCMDS_SUPPLEMENT_EXPEDI FROM v2.DOCUMENT_DOSSIER WHERE DCMDS_ID_DCMDS = @doc
                """, ct, new SqlParameter("@doc", idDocument)))
            {
                await r.ReadAsync(ct);
                avant = new Document(FormeLigne.DateDe(r, "DCMDS_DATE_IMPRESSION_MINUTE"), FormeLigne.Texte(r, "DCMDS_SUPPLEMENT_GROSSE"),
                                     FormeLigne.Texte(r, "DCMDS_SUPPLEMENT_COPIE"), FormeLigne.Texte(r, "DCMDS_SUPPLEMENT_EXPEDI"));
            }
            // Une cellule vide de la ligne ajoutee ne vide pas le document : seules les cellules remplies s'appliquent.
            var (lu, refus) = LireDocument(geste, avant);
            if (refus is not null) return Refus(refus.Colonne, refus.Message);
            apres = new Document(string.IsNullOrWhiteSpace(Cellule(geste, ColDate)) ? avant.Date : lu!.Date,
                                 string.IsNullOrWhiteSpace(Cellule(geste, ColGrosses)) ? avant.Grosses : lu!.Grosses,
                                 string.IsNullOrWhiteSpace(Cellule(geste, ColCopies)) ? avant.Copies : lu!.Copies,
                                 string.IsNullOrWhiteSpace(Cellule(geste, ColExpeditions)) ? avant.Expeditions : lu!.Expeditions);
        }

        var id = await geste.InsererAsync("v2.DESTINATAIRE_DIVERS", "DTDIV_ID_DTDIV", new Dictionary<string, object?>
        {
            // Une entite sans adresse (un juge sans JUG_ID_ADRBS) laisse la colonne NULL, comme RIG v2 (RIG_DEV : les lignes JCT, lu le 03/12/2026).
            ["DTDIV_ID_DCJDC"] = decision, ["DTDIV_TYPE"] = type, ["DTDIV_DESIGNATION"] = libelle, ["DTDIV_BLOC_ADRESSE"] = adresse.Length == 0 ? null : adresse,
            ["DTDIV_EDITION_JUGEMENT"] = edition,
        }, ct);
        if (apres is not null && apres != avant) await EcrireDocumentAsync(geste, idDocument, apres, ct);

        var idLigne = "D-" + id.ToString(CultureInfo.InvariantCulture);
        var trace = new TraceGeste("affaire", $"le destinataire {libelle} de la décision du rôle {role}", idLigne, "a cree", null,
            new { Destinataire = libelle, Code = type ?? "", Adresse = adresse, Edition = edition });
        return IssueGeste.Ecrit($"Destinataire {libelle} ajouté à la décision du rôle {role} : {LibelleEdition(edition)}.", [idLigne], trace);
    }

    /// <summary>Un destinataire de la liste de l'instance (une ENTITE de RecupDestEditLot2FROMInstance, hors parties) : son code
    /// (DTDIV_TYPE a l'ajout), sa valeur (la cle de l'entite chez RIG v2), son libelle et son adresse (lignes separees par des retours).</summary>
    private sealed record Candidat(string Code, string Valeur, string Libelle, string Adresse);

    /// <summary>
    /// Le destinataire DE L'INSTANCE que la cellule <paramref name="saisi"/> nomme (la liste de FormAjouterDestinataire, :55-90 :
    /// instance.destinataireEditionLot2.listeEntites hors parties, ou l'agent coche une ligne) : « CODE », ou « CODE/valeur » quand
    /// plusieurs destinataires portent ce code (deux dirigeants « DIR », deux mandataires « MDJ »...) ; un destinataire institutionnel
    /// se nomme aussi par son DTINS_CODE. Rend le destinataire retenu, ou le refus d'un code ambigu (la cellule en rouge, avec la liste
    /// des « CODE/valeur » possibles) ; (null, null) si la cellule ne nomme aucun d'eux : une saisie libre.
    /// </summary>
    private static async Task<(Candidat? Retenu, string? Refus)> InstanceAsync(GesteEnCours geste, string saisi, int decision, CancellationToken ct)
    {
        if (saisi.Length == 0) return (null, null);
        var barre = saisi.IndexOf('/', StringComparison.Ordinal);
        var code = (barre < 0 ? saisi : saisi[..barre]).Trim();
        var valeur = barre < 0 ? null : saisi[(barre + 1)..].Trim();
        var candidats = await CandidatsAsync(geste, decision, ct);
        var retenus = candidats.Where(c => c.Code.Equals(code, StringComparison.OrdinalIgnoreCase)
                                           && (valeur is null || c.Valeur.Equals(valeur, StringComparison.OrdinalIgnoreCase))).ToList();
        if (retenus.Count == 0 && valeur is null)
            retenus = candidats.Where(c => c.Code.StartsWith("INST_", StringComparison.Ordinal) && c.Valeur.Equals(code, StringComparison.OrdinalIgnoreCase)).ToList();
        if (retenus.Count == 1) return (retenus[0], null);
        if (retenus.Count > 1)
            return (null, $"Plusieurs destinataires « {code.ToUpperInvariant()} » dans l'instance : précisez lequel -- "
                          + string.Join(", ", retenus.Select(c => $"{c.Code}/{c.Valeur} ({c.Libelle})")) + ".");
        return (null, null);
    }

    /// <summary>La facon dont RIG v2 compose le libelle d'une entite a partir des colonnes P1, P2, P3 lues.</summary>
    private enum Nom { Texte, Complet, Entourage, Dirigeant }

    /// <summary>
    /// La liste des destinataires de l'instance de la decision <paramref name="decision"/>, hors parties, dans l'ordre de RIG v2
    /// (DestinatairesEditionsLot2.RecupDestEditLot2FROMInstance, :1232-1523) :
    ///   - la PROCEDURE COLLECTIVE liee (INSTN_ID_PRCLL ; RecupDestEditLot2FROMProcedureCollective, :1526-1936) : la PC elle-meme « PC »
    ///     (PRCLL_NOM_AFFAIRE, son adresse, :1532-1567) ; ses juges en mission, code = leur fonction (ETRE_JUGE_COMM, :1607-1626) ; ses
    ///     mandataires en mission, code = leur fonction, et sous « fonction + SC » ceux sans coffre (GERER_PC, :1628-1677) ; son
    ///     entourage, « RSAL », « CAC », « DELP », « CSE » ou « E », trie par role (:1680-1709) ; ses dirigeants « DIR », le premier
    ///     aussi en « PDIR » (:1711-1767) ; ses intervenants « HUI », « COMP », « EXPPC », « CTRL », « CI » puis les autres en « IPC »,
    ///     tries par fonction (:1769-1812) ; ses etablissements dans un autre greffe « ETSEXT », nommes par ce greffe (CODE_GREFFE,
    ///     GetAdresse, CODE_GREFFE.cs:273-291 ; :1814-1830) ; ses creanciers « CREAN » et leurs mandataires « CREAN_MDJ », chacun une
    ///     fois par libelle et adresse (:1832-1878) ; le registre du commerce dont elle depend « RMPC » (PRCLL_RM_DEPENDANT), sinon
    ///     tous les destinataires institutionnels actifs de type RM (:1880-1910) ;
    ///   - la PREVENTION liee (INSTN_ID_PREVE ; RecupDestEditLot2FROMPrevention, :1938-2100) : « PRV », ses juges, ses mandataires,
    ///     son entourage (« EPRV » hors RSAL, CAC, DELP, CSE), ses dirigeants ;
    ///   - les juridictions exterieures des voies de recours des decisions de l'instance « VREXT », libelle et adresse de
    ///     JURIDICTION_EXTERIEURE composes comme RIG v2 (:1414-1462) ;
    ///   - le juge principal et le mediateur de l'instance « PRINC », « MARD » (ListeJugesInstance, :1466-1489) ;
    ///   - les destinataires institutionnels actifs « INST_&lt;type&gt; », valeur = leur DTINS_CODE (:1520, :2216-2235).
    /// Les noms : Outils.FormerNomComplet (Outils.cs:663-669 : civilite abregee, nom, complement ; sans civilite pour PM et ND) pour
    /// juges, mandataires, intervenants et creanciers ; EntouragePC.NomDestinataire (EntouragePC.cs:30-45) ; DirigeantPC.NomDestinataire
    /// (DirigeantPC.cs:29-44). Une table absente de la base du greffe n'apporte personne.
    /// </summary>
    private static async Task<List<Candidat>> CandidatsAsync(GesteEnCours geste, int decision, CancellationToken ct)
    {
        var liste = new List<Candidat>();
        async Task<HashSet<string>> Col(string table) => await RelancesRsurv.ColonnesAsync(geste, table, ct);
        var colCiv = await Col("v2.CIVILITE");
        string Abr(string civ) => colCiv.Contains("R_CIVILITE_ABREGE_EDIT")
            ? $"(SELECT TOP (1) cv.R_CIVILITE_ABREGE_EDIT FROM v2.CIVILITE AS cv WHERE cv.R_CIVILITE_VALEUR = {civ})" : "CAST(NULL AS varchar(40))";

        // Les lignes d'une source : Code, Code2 (le meme sous un 2e code : « PDIR », « <fonction>SC »), Valeur, Civ, Abr, P1, P2, P3,
        // IdAdr (rec.Adresse), Adresse (un texte deja compose).
        async Task Source(string sql, Nom nom, params SqlParameter[] p)
        {
            var lus = new List<(string Code, string Code2, string Valeur, string Libelle, int? IdAdr, string Adresse)>();
            await using (var r = await geste.LireAsync(sql, ct, p))
                while (await r.ReadAsync(ct))
                {
                    string T(string c) => FormeLigne.Texte(r, c);
                    var (civ, abr, p1, p2, p3) = (T("Civ"), T("Abr"), T("P1"), T("P2"), T("P3"));
                    if (abr.Length == 0) abr = civ;
                    var pm = civ is "PM" or "ND";
                    var libelle = nom switch
                    {
                        Nom.Complet => pm ? $"{p1} {p2}".Trim() : $"{abr} {p1} {p2}".Trim(),
                        Nom.Entourage => pm ? $"{p3} {p1} {p2}".Trim() : $"{abr} {p1} {p2}".Trim(),
                        Nom.Dirigeant => pm ? (p3 + ($"{p1} {p2}".Trim() != p3 ? " " + $"{p1} {p2}".Trim() : "")).Trim() : $"{abr} {p1} {p2}".Trim(),
                        _ => p1.Trim(),
                    };
                    lus.Add((T("Code"), T("Code2"), T("Valeur"), libelle,
                             r["IdAdr"] is DBNull ? null : Convert.ToInt32(r["IdAdr"], CultureInfo.InvariantCulture), T("Adresse")));
                }
            foreach (var l in lus)
            {
                var adresse = l.IdAdr is { } a
                    ? (await EditionsEvenement.BlocAdresseAsync(geste, a, ct)).Replace("|", Environment.NewLine, StringComparison.Ordinal)
                    : l.Adresse;
                if (l.Code2.Length > 0 && l.Code2 == "PDIR") liste.Add(new Candidat(l.Code2, l.Valeur, l.Libelle, adresse));
                if (l.Code.Length > 0) liste.Add(new Candidat(l.Code, l.Valeur, l.Libelle, adresse));
                if (l.Code2.Length > 0 && l.Code2 != "PDIR") liste.Add(new Candidat(l.Code2, l.Valeur, l.Libelle, adresse));
            }
        }
        const string Vide = "CAST(NULL AS varchar(40))";
        string Ou(HashSet<string> col, string colonne, string alias) => col.Contains(colonne) ? $"{alias}.{colonne}" : Vide;
        // Une source ne se lit que si sa table porte les colonnes que sa requete nomme (une table de banc peut n'en porter qu'une partie).
        static bool Toutes(HashSet<string> col, params string[] colonnes) => colonnes.All(col.Contains);

        // L'instance de la decision et ses entites liees.
        var colInst = await Col("v2.INSTANCE");
        int instance;
        int? pc = null, pv = null;
        await using (var r = await geste.LireAsync($"""
            SELECT i.INSTN_ID_INSTN, {Ou(colInst, "INSTN_ID_PRCLL", "i")} AS Pc, {Ou(colInst, "INSTN_ID_PREVE", "i")} AS Pv
            FROM v2.DECISION_JUDICIAIRE AS d JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN WHERE d.DCJDC_ID_DCJDC = @dj
            """, ct, new SqlParameter("@dj", decision)))
        {
            if (!await r.ReadAsync(ct)) return liste;
            instance = r.GetInt32(0);
            pc = r["Pc"] is DBNull ? null : Convert.ToInt32(r["Pc"], CultureInfo.InvariantCulture);
            pv = r["Pv"] is DBNull ? null : Convert.ToInt32(r["Pv"], CultureInfo.InvariantCulture);
        }

        var (colEj, colJug, colGer, colMnd, colEnt, colDir) =
            (await Col("v2.ETRE_JUGE_COMM"), await Col("v2.JUGE"), await Col("v2.GERER_PC"), await Col("v2.MANDATAIRE_PC"),
             await Col("v2.ENTOURAGE_PC"), await Col("v2.DIRIGEANT_PC"));
        // Juges, mandataires, entourage, dirigeants : memes tables pour la PC (…_ID_PRCLL) et la prevention (…_ID_PREVE).
        async Task Acteurs(string lien, int id, bool estPc)
        {
            SqlParameter Pid() => new("@id", id);                     // un parametre par requete : SqlClient refuse de le partager
            if (Toutes(colEj, "ETJCM_ID_" + lien, "ETJCM_ID_ETJCM", "ETJCM_FONCTION_PC", "ETJCM_FIN_MISSION") && Toutes(colJug, "JUG_ID_JUG", "JUG_CIVILITE", "JUG_NOM", "JUG_PRENOM"))
                await Source($"""
                    SELECT ej.ETJCM_FONCTION_PC AS Code, '' AS Code2, CONVERT(varchar(40), ej.ETJCM_ID_JUG) AS Valeur, j.JUG_CIVILITE AS Civ,
                           {Abr("j.JUG_CIVILITE")} AS Abr, j.JUG_NOM AS P1, j.JUG_PRENOM AS P2, {Vide} AS P3, {Ou(colJug, "JUG_ID_ADRBS", "j")} AS IdAdr, '' AS Adresse
                    FROM v2.ETRE_JUGE_COMM AS ej JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
                    WHERE ej.ETJCM_ID_{lien} = @id AND ISNULL(ej.ETJCM_FIN_MISSION, 0) = 0 ORDER BY ej.ETJCM_ID_ETJCM
                    """, Nom.Complet, Pid());
            if (Toutes(colGer, "GRRPC_ID_" + lien, "GRRPC_ID_GRRPC", "GRRPC_FONCTION_PC", "GRRPC_FIN_MISSION") && Toutes(colMnd, "MNDPC_ID_MNDPC", "MNDPC_CIVILITE", "MNDPC_NOM"))
            {
                // MandatairePC.NomCoffre (MandatairePC.cs:86-93) : vide avant la date de demarrage du coffre ; « SC » : PC seulement (:1655-1676).
                var sansCoffre = !estPc || !colMnd.Contains("MNDPC_NOM_COFFRE") ? "''"
                    : $"CASE WHEN ISNULL(CASE WHEN {Ou(colMnd, "MNDPC_DATE_DEMARRAGE_COFFRE", "m")} > @auj THEN '' ELSE m.MNDPC_NOM_COFFRE END, '') = '' THEN g.GRRPC_FONCTION_PC + 'SC' ELSE '' END";
                await Source($"""
                    SELECT g.GRRPC_FONCTION_PC AS Code, {sansCoffre} AS Code2, CONVERT(varchar(40), g.GRRPC_ID_MNDPC) AS Valeur, m.MNDPC_CIVILITE AS Civ,
                           {Abr("m.MNDPC_CIVILITE")} AS Abr, m.MNDPC_NOM AS P1, {Ou(colMnd, "MNDPC_COMPLEMENT_NOM", "m")} AS P2, {Vide} AS P3,
                           {Ou(colMnd, "MNDPC_ID_ADRBS", "m")} AS IdAdr, '' AS Adresse
                    FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
                    WHERE g.GRRPC_ID_{lien} = @id AND ISNULL(g.GRRPC_FIN_MISSION, 0) = 0 ORDER BY g.GRRPC_ID_GRRPC
                    """, Nom.Complet, Pid(), new SqlParameter("@auj", geste.Maintenant.Date));
            }
            if (Toutes(colEnt, "ERGPC_ID_" + lien, "ERGPC_ID_ERGPC", "ERGPC_ROLE_ENTOURAGE", "ERGPC_CIVILITE"))
                await Source($"""
                    SELECT CASE WHEN e.ERGPC_ROLE_ENTOURAGE IN ('RSAL', 'CAC', 'DELP', 'CSE') THEN e.ERGPC_ROLE_ENTOURAGE ELSE '{(estPc ? "E" : "EPRV")}' END AS Code,
                           '' AS Code2, CONVERT(varchar(40), {Ou(colEnt, "ERGPC_NUMERO_SOURCE", "e")}) AS Valeur, e.ERGPC_CIVILITE AS Civ, {Abr("e.ERGPC_CIVILITE")} AS Abr,
                           {Ou(colEnt, "ERGPC_NOM_USAGE", "e")} AS P1, {Ou(colEnt, "ERGPC_PRENOMS", "e")} AS P2, {Ou(colEnt, "ERGPC_DENOMINATION", "e")} AS P3,
                           {Ou(colEnt, "ERGPC_ID_ADRBS", "e")} AS IdAdr, '' AS Adresse
                    FROM v2.ENTOURAGE_PC AS e WHERE e.ERGPC_ID_{lien} = @id
                    ORDER BY {(estPc ? "e.ERGPC_ROLE_ENTOURAGE, " : "")}e.ERGPC_ID_ERGPC
                    """, Nom.Entourage, Pid());
            if (Toutes(colDir, "DRGPC_ID_" + lien, "DRGPC_ID_DRGPC", "DRGPC_NUM_ORDRE", "DRGPC_CIVILITE"))
                await Source($"""
                    SELECT 'DIR' AS Code, CASE WHEN d.DRGPC_NUM_ORDRE = 1 THEN 'PDIR' ELSE '' END AS Code2,
                           CONVERT(varchar(40), {Ou(colDir, "DRGPC_NUMERO_SOURCE", "d")}) AS Valeur, d.DRGPC_CIVILITE AS Civ, {Abr("d.DRGPC_CIVILITE")} AS Abr,
                           {Ou(colDir, "DRGPC_NOM_USAGE", "d")} AS P1, {Ou(colDir, "DRGPC_PRENOMS", "d")} AS P2, {Ou(colDir, "DRGPC_DENOMINATION", "d")} AS P3,
                           {Ou(colDir, "DRGPC_ID_ADRBS", "d")} AS IdAdr, '' AS Adresse
                    FROM v2.DIRIGEANT_PC AS d WHERE d.DRGPC_ID_{lien} = @id ORDER BY d.DRGPC_NUM_ORDRE, d.DRGPC_ID_DRGPC
                    """, Nom.Dirigeant, Pid());
        }

        if (pc is { } idPc)
        {
            var colPc = await Col("v2.PROCEDURE_COLLECTIVE");
            if (colPc.Contains("PRCLL_NOM_AFFAIRE"))
                await Source($"""
                    SELECT 'PC' AS Code, '' AS Code2, CONVERT(varchar(40), {Ou(colPc, "PRCLL_NUMERO_SOURCE", "p")}) AS Valeur, '' AS Civ, '' AS Abr,
                           p.PRCLL_NOM_AFFAIRE AS P1, {Vide} AS P2, {Vide} AS P3, {Ou(colPc, "PRCLL_ID_ADRBS", "p")} AS IdAdr, '' AS Adresse
                    FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @id
                    """, Nom.Texte, new SqlParameter("@id", idPc));
            await Acteurs("PRCLL", idPc, true);

            var colInt = await Col("v2.INTERVENANT_PC");
            if (Toutes(colInt, "INTRP_ID_PRCLL", "INTRP_ID_INTRP", "INTRP_FONCTION_PC", "INTRP_CIVILITE", "INTRP_NOM"))
                await Source($"""
                    SELECT CASE i.INTRP_FONCTION_PC WHEN 'EXP' THEN 'EXPPC' WHEN 'HUI' THEN 'HUI' WHEN 'COMP' THEN 'COMP' WHEN 'CTRL' THEN 'CTRL'
                                WHEN 'CI' THEN 'CI' ELSE 'IPC' END AS Code, '' AS Code2, CONVERT(varchar(40), {Ou(colInt, "INTRP_NUMERO_SOURCE", "i")}) AS Valeur,
                           i.INTRP_CIVILITE AS Civ, {Abr("i.INTRP_CIVILITE")} AS Abr, i.INTRP_NOM AS P1, {Ou(colInt, "INTRP_COMPLEMENT_NOM", "i")} AS P2,
                           {Vide} AS P3, {Ou(colInt, "INTRP_ID_ADRBS", "i")} AS IdAdr, '' AS Adresse
                    FROM v2.INTERVENANT_PC AS i WHERE i.INTRP_ID_PRCLL = @id
                    ORDER BY CASE WHEN i.INTRP_FONCTION_PC IN ('HUI', 'COMP', 'EXP', 'CTRL', 'CI') THEN 0 ELSE 1 END, i.INTRP_FONCTION_PC, i.INTRP_ID_INTRP
                    """, Nom.Complet, new SqlParameter("@id", idPc));

            // ETSEXT : un etablissement dont le greffe est renseigne (ListeEtablissementsPCExterieurs, ProcedureCollective.cs:956-959 ;
            // RIG v2 l'exige aussi different du code du greffe, que la base V3 du greffe ne porte pas : meme regle qu'EditionsEvenement.
            // OppositionExterieureAsync). Libelle et adresse du greffe (CODE_GREFFE.GetAdresse : voie, puis code postal et localite).
            var (colEtb, colCg, colTv) = (await Col("v2.ETABLISSEMENT_PC"), await Col("v2.CODE_GREFFE"), await Col("v2.TYPE_VOIE"));
            if (Toutes(colEtb, "ETBPC_ID_PRCLL", "ETBPC_ID_ETBPC", "ETBPC_NUM_ORDRE", "ETBPC_CODE_GREFFE")
                && Toutes(colCg, "R_CODEGREFFE_NOM_GREFFE", "R_CODEGREFFE_NUM_VOIE", "R_CODEGREFFE_COMPLEMENT_NO", "R_CODEGREFFE_TYPE_VOIE", "R_CODEGREFFE_NOM_VOIE",
                           "R_CODEGREFFE_CODE_POSTAL", "R_CODEGREFFE_LOCALITE_POSTALE"))
            {
                var typeVoie = colTv.Contains("R_TYPEVOIE_SIMPLIFIE_EDIT")
                    ? $"ISNULL((SELECT TOP (1) tv.R_TYPEVOIE_SIMPLIFIE_EDIT FROM v2.TYPE_VOIE AS tv WHERE tv.R_TYPEVOIE_VALEUR = cg.R_CODEGREFFE_TYPE_VOIE), ISNULL(cg.R_CODEGREFFE_TYPE_VOIE, ''))"
                    : "ISNULL(cg.R_CODEGREFFE_TYPE_VOIE, '')";
                await Source($"""
                    SELECT 'ETSEXT' AS Code, '' AS Code2, e.ETBPC_CODE_GREFFE AS Valeur, '' AS Civ, '' AS Abr, cg.R_CODEGREFFE_NOM_GREFFE AS P1,
                           {Vide} AS P2, {Vide} AS P3, CAST(NULL AS int) AS IdAdr,
                           LTRIM(RTRIM(ISNULL(cg.R_CODEGREFFE_NUM_VOIE, '') + ' ' + ISNULL(cg.R_CODEGREFFE_COMPLEMENT_NO, '') + ' ' + {typeVoie} + ' '
                                       + ISNULL(cg.R_CODEGREFFE_NOM_VOIE, ''))) + CHAR(13) + CHAR(10)
                           + LTRIM(RTRIM(ISNULL(cg.R_CODEGREFFE_CODE_POSTAL, '') + ' ' + ISNULL(cg.R_CODEGREFFE_LOCALITE_POSTALE, ''))) AS Adresse
                    FROM v2.ETABLISSEMENT_PC AS e JOIN v2.CODE_GREFFE AS cg ON cg.R_CODEGREFFE_VALEUR = e.ETBPC_CODE_GREFFE
                    WHERE e.ETBPC_ID_PRCLL = @id AND ISNULL(e.ETBPC_CODE_GREFFE, '') <> '' ORDER BY e.ETBPC_NUM_ORDRE, e.ETBPC_ID_ETBPC
                    """, Nom.Texte, new SqlParameter("@id", idPc));
            }

            // CREAN, CREAN_MDJ : une seule fois par libelle et adresse (:1834-1837, :1857-1860).
            var (colCrn, colCre, colMdt) = (await Col("v2.CREANCE_PC"), await Col("v2.CREANCIER_PC"), await Col("v2.MANDATAIRE"));
            if (Toutes(colCrn, "CRNPC_ID_PRCLL", "CRNPC_ID_CRNPC", "CRNPC_NUM_ORDRE", "CRNPC_ID_CREPC") && Toutes(colCre, "CREPC_ID_CREPC", "CREPC_CIVILITE", "CREPC_NOM"))
            {
                var avant = liste.Count;
                await Source($"""
                    SELECT 'CREAN' AS Code, '' AS Code2, CONVERT(varchar(40), c.CRNPC_ID_CREPC) AS Valeur, cr.CREPC_CIVILITE AS Civ, {Abr("cr.CREPC_CIVILITE")} AS Abr,
                           cr.CREPC_NOM AS P1, {Vide} AS P2, {Vide} AS P3, {Ou(colCre, "CREPC_ID_ADRBS", "cr")} AS IdAdr, '' AS Adresse
                    FROM v2.CREANCE_PC AS c JOIN v2.CREANCIER_PC AS cr ON cr.CREPC_ID_CREPC = c.CRNPC_ID_CREPC
                    WHERE c.CRNPC_ID_PRCLL = @id ORDER BY c.CRNPC_NUM_ORDRE, c.CRNPC_ID_CRNPC
                    """, Nom.Complet, new SqlParameter("@id", idPc));
                if (colCre.Contains("CREPC_ID_MNDTR") && Toutes(colMdt, "MNDTR_ID_MNDTR", "MNDTR_NOM"))
                    await Source($"""
                        SELECT 'CREAN_MDJ' AS Code, '' AS Code2, CONVERT(varchar(40), m.MNDTR_ID_MNDTR) AS Valeur, {Ou(colMdt, "MNDTR_CIVILITE", "m")} AS Civ,
                               {(colMdt.Contains("MNDTR_CIVILITE") ? Abr("m.MNDTR_CIVILITE") : Vide)} AS Abr, m.MNDTR_NOM AS P1, {Vide} AS P2, {Vide} AS P3,
                               {Ou(colMdt, "MNDTR_ID_ADRBS", "m")} AS IdAdr, '' AS Adresse
                        FROM v2.CREANCE_PC AS c JOIN v2.CREANCIER_PC AS cr ON cr.CREPC_ID_CREPC = c.CRNPC_ID_CREPC
                        JOIN v2.MANDATAIRE AS m ON m.MNDTR_ID_MNDTR = cr.CREPC_ID_MNDTR
                        WHERE c.CRNPC_ID_PRCLL = @id ORDER BY c.CRNPC_NUM_ORDRE, c.CRNPC_ID_CRNPC
                        """, Nom.Complet, new SqlParameter("@id", idPc));
                var creanciers = liste.Skip(avant).DistinctBy(c => (c.Code, c.Libelle, c.Adresse)).ToList();
                liste.RemoveRange(avant, liste.Count - avant);
                liste.AddRange(creanciers);
            }

            // RMPC : le registre dont la PC depend (PRCLL_RM_DEPENDANT) s'il est actif, sinon tous les RM actifs (:1880-1910).
            var colDi = await Col("v2.DESTINATAIRE_INSTITUTIONNEL");
            if (Toutes(colDi, "DTINS_TYPE", "DTINS_CODE", "DTINS_LIBELLE", "DTINS_ACTIF"))
                await Source($"""
                    SELECT 'RMPC' AS Code, '' AS Code2, di.DTINS_CODE AS Valeur, '' AS Civ, '' AS Abr, di.DTINS_LIBELLE AS P1, {Vide} AS P2, {Vide} AS P3,
                           CAST(NULL AS int) AS IdAdr, ISNULL(di.DTINS_BLOC_ADRESSE, '') AS Adresse
                    FROM v2.DESTINATAIRE_INSTITUTIONNEL AS di
                    CROSS APPLY (SELECT {(colPc.Contains("PRCLL_RM_DEPENDANT") ? "p.PRCLL_RM_DEPENDANT" : Vide)} AS Rm
                                 FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @id) AS pc
                    WHERE di.DTINS_ACTIF = 1
                      AND (di.DTINS_CODE = pc.Rm OR (di.DTINS_TYPE = 'RM' AND NOT EXISTS (SELECT 1 FROM v2.DESTINATAIRE_INSTITUTIONNEL AS d2
                                                                                         WHERE d2.DTINS_CODE = pc.Rm AND d2.DTINS_ACTIF = 1)))
                    ORDER BY di.DTINS_TYPE, di.DTINS_CODE
                    """, Nom.Texte, new SqlParameter("@id", idPc));
        }

        if (pv is { } idPv)
        {
            var colPv = await Col("v2.PREVENTION");
            if (colPv.Contains("PREVE_NOM_AFFAIRE"))
                await Source($"""
                    SELECT 'PRV' AS Code, '' AS Code2, CONVERT(varchar(40), {Ou(colPv, "PREVE_NUMERO_SOURCE", "p")}) AS Valeur, '' AS Civ, '' AS Abr,
                           p.PREVE_NOM_AFFAIRE AS P1, {Vide} AS P2, {Vide} AS P3, {Ou(colPv, "PREVE_ID_ADRBS", "p")} AS IdAdr, '' AS Adresse
                    FROM v2.PREVENTION AS p WHERE p.PREVE_ID_PREVE = @id
                    """, Nom.Texte, new SqlParameter("@id", idPv));
            await Acteurs("PREVE", idPv, false);
        }

        // VREXT : la juridiction exterieure de chaque voie de recours des decisions de l'instance (:1414-1462), adresse composee comme RIG v2.
        var (colVr, colJe) = (await Col("v2.VOIE_RECOURS"), await Col("v2.JURIDICTION_EXTERIEURE"));
        if (colVr.Contains("VRCRS_JURIDICTION_EXTERIEURE") && colJe.Contains("R_JURIDICTIO_LIBELLE_ECRAN"))
        {
            var colTv = await Col("v2.TYPE_VOIE");
            string J(string c) => Ou(colJe, "R_JURIDICTIO_" + c, "je");
            var typeVoie = colTv.Contains("R_TYPEVOIE_LIBELLE_ECRAN")
                ? $"ISNULL((SELECT TOP (1) tv.R_TYPEVOIE_LIBELLE_ECRAN FROM v2.TYPE_VOIE AS tv WHERE tv.R_TYPEVOIE_VALEUR = {J("TYPE_VOIE")}), {J("TYPE_VOIE")})"
                : J("TYPE_VOIE");
            var lus = new List<(string Valeur, string Libelle, string[] P)>();
            await using (var r = await geste.LireAsync($"""
                SELECT v.VRCRS_JURIDICTION_EXTERIEURE AS Valeur, je.R_JURIDICTIO_LIBELLE_ECRAN AS Libelle, {J("NUM_VOIE")} AS NumVoie,
                       {J("COMPLEMENT_NO")} AS Complement, {typeVoie} AS TypeVoie, {J("NOM_VOIE")} AS NomVoie, {J("SUITE_ADRESSE")} AS Suite,
                       {J("BOITE_POSTALE")} AS Bp, {J("CODE_POSTAL")} AS Cp, {J("LOCALITE_POSTALE")} AS Localite, {J("CEDEX")} AS Cedex
                FROM v2.VOIE_RECOURS AS v JOIN v2.DECISION_JUDICIAIRE AS d ON d.DCJDC_ID_DCJDC = v.VRCRS_ID_DCJDC
                LEFT JOIN v2.JURIDICTION_EXTERIEURE AS je ON je.R_JURIDICTIO_VALEUR = v.VRCRS_JURIDICTION_EXTERIEURE
                WHERE d.DCJDC_ID_INSTN = @i AND ISNULL(v.VRCRS_JURIDICTION_EXTERIEURE, '') <> ''
                ORDER BY d.DCJDC_NUM_ORDRE, d.DCJDC_ID_DCJDC, {(colVr.Contains("VRCRS_NUM_ORDRE") ? "v.VRCRS_NUM_ORDRE, " : "")}v.VRCRS_ID_VRCRS
                """, ct, new SqlParameter("@i", instance)))
                while (await r.ReadAsync(ct))
                    lus.Add((FormeLigne.Texte(r, "Valeur"), FormeLigne.Texte(r, "Libelle"),
                             new[] { "NumVoie", "Complement", "TypeVoie", "NomVoie", "Suite", "Bp", "Cp", "Localite", "Cedex" }.Select(c => r[c] is DBNull ? "\0" : FormeLigne.Texte(r, c)).ToArray()));
            foreach (var (valeur, libelle, p) in lus)
                liste.Add(new Candidat("VREXT", valeur, libelle, AdresseJuridiction(p)));
        }

        // Le juge principal et le mediateur de l'instance (:1466-1489).
        if (Toutes(await Col("v2.INSTANCE_JUGE"), "JUGIN_QUALIF_JUGE", "JUGIN_ID_JUG", "JUGIN_ID_INSTN", "JUGIN_ID_JUGIN") && Toutes(colJug, "JUG_ID_JUG", "JUG_CIVILITE", "JUG_NOM", "JUG_PRENOM"))
            await Source($"""
                SELECT ji.JUGIN_QUALIF_JUGE AS Code, '' AS Code2, CONVERT(varchar(40), j.JUG_ID_JUG) AS Valeur, j.JUG_CIVILITE AS Civ, {Abr("j.JUG_CIVILITE")} AS Abr,
                       j.JUG_NOM AS P1, j.JUG_PRENOM AS P2, {Vide} AS P3, {Ou(colJug, "JUG_ID_ADRBS", "j")} AS IdAdr, '' AS Adresse
                FROM v2.INSTANCE_JUGE AS ji JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ji.JUGIN_ID_JUG
                WHERE ji.JUGIN_ID_INSTN = @i AND ji.JUGIN_QUALIF_JUGE IN ('PRINC', 'MARD') ORDER BY ji.JUGIN_ID_JUGIN
                """, Nom.Complet, new SqlParameter("@i", instance));

        // Les destinataires institutionnels actifs (:1520, :2216-2235).
        if (Toutes(await Col("v2.DESTINATAIRE_INSTITUTIONNEL"), "DTINS_TYPE", "DTINS_CODE", "DTINS_LIBELLE", "DTINS_ACTIF"))
            await Source($"""
                SELECT 'INST_' + di.DTINS_TYPE AS Code, '' AS Code2, di.DTINS_CODE AS Valeur, '' AS Civ, '' AS Abr, di.DTINS_LIBELLE AS P1, {Vide} AS P2,
                       {Vide} AS P3, CAST(NULL AS int) AS IdAdr, ISNULL(di.DTINS_BLOC_ADRESSE, '') AS Adresse
                FROM v2.DESTINATAIRE_INSTITUTIONNEL AS di WHERE di.DTINS_ACTIF = 1 ORDER BY di.DTINS_TYPE, di.DTINS_CODE
                """, Nom.Texte);
        return liste;
    }

    /// <summary>L'adresse d'une juridiction exterieure telle que RIG v2 la compose (DestinatairesEditionsLot2.cs:1438-1455) ; les
    /// parties <paramref name="p"/> : n° de voie, complement, type de voie (libelle), nom de voie, suite, boite postale, code postal,
    /// localite, cedex (« \0 » : colonne nulle, que RIG v2 saute pour la boite postale, le code postal et le cedex).</summary>
    private static string AdresseJuridiction(string[] p)
    {
        string V(int i) => p[i] == "\0" ? "" : p[i];
        const string Rl = "\r\n";
        var a = $"{V(0)} {V(1)} {V(2)} {V(3)}".Trim();
        if (a != "") a += Rl;
        a = (a + V(4)).Trim();
        if (a != "") a += Rl;
        if (p[5] != "\0") a = (a + "BP " + V(5)).Trim();
        if (a != "") a += Rl;
        if (p[6] != "\0") a = (a + " " + V(6)).Trim();
        a = (a + " " + V(7)).Trim();
        if (a != "") a += Rl;
        if (p[8] != "\0") a = (a + "CEDEX " + V(8)).Trim();
        return a.Replace("  ", " ", StringComparison.Ordinal).Replace(Rl + Rl, Rl, StringComparison.Ordinal);
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (await DestinataireAsync((sql, p) => geste.LireAsync(sql, ct, p), id, ct) is not { } d)
            return IssueGeste.Refuser($"Destinataire introuvable parmi ceux des décisions rédigées ({id}).");
        if (d.Sorte != 'D') return IssueGeste.Refuser("Impossible de supprimer les destinataires de l'instance");
        await geste.EcrireAsync("DELETE FROM v2.DESTINATAIRE_DIVERS WHERE DTDIV_ID_DTDIV = @id", ct, new SqlParameter("@id", d.IdDestinataire));
        var trace = new TraceGeste("affaire", $"le destinataire {d.Nom} de la décision du rôle {d.Role}", d.Id, "a supprime",
            new { Destinataire = d.Nom, Adresse = d.Adresse, Edition = d.Edition }, null);
        return IssueGeste.Ecrit($"Destinataire {d.Nom} supprimé de la décision du rôle {d.Role}.", [d.Id], trace);
    }
}
