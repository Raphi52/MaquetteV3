using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Courriers;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE COURRIER JUDICIAIRE de la fiche PROC_MPC (lot 30 du plan-0b5d53ce, 09/12/2026) : l'étape « Courrier Divers (Dont Réclamation) » de RIG v2
/// (ETP_COURRIER_RECLAMATION, PROC_MPC.Designer.cs:157-162, visible en PC comme en prévention, PROC_MPC.cs:645 et :707). Un courrier à la fois.
///
/// SOURCE (ancien RIG) : OPE_COURRIER_RECLAMATION.cs (Rig_Etape_Instance\ENTITE_JUDICIAIRE (ALL)\Saisie\ETP_COURRIER_RECLAMATION) et son Designer.
///   - LE TYPE DE COURRIER (ultCBCourrier, obligatoire, Designer:74) : un modèle de COURRIER_JUDICIAIRE filtré sur l'entité (SetFiltreEntite, :36) --
///     COUJU_TYPE_ENTITE « PROCEDURE_COLLECTIVE » pour une PC, « PREVENTION » pour une prévention --, actif ;
///   - LE DESTINATAIRE (ultCBDestinataire, obligatoire, Designer:84) : « DI » (le document interne) d'office pour un modèle sans destinataire
///     (COUJU_WITH_DEST faux, :208-210) ; sinon un destinataire de la liste de la PC ou de la prévention (PC_ALL / PRV_ALL, :148-190 : la liste des
///     éditions de l'entité, EditionsEvenementV2.ListePcAsync / ListePreventionAsync, lue par DepotsPcV2.AutresDestinatairesAsync) ;
///   - L'ÉDITION (DoGenererLesEditions, :231-425) : sur la demande du processus, par le paramètre COUJU_CODE_PRMED et le libellé COUJU_LIBELLE du
///     modèle, imprimée (DMNED_IMPRESSION), source l'entité (PROC_COLL ou PREVENTION, son numéro source, :280-317), au destinataire choisi
///     (document interne coché par défaut, :329-330 ; sinon l'entité de la liste, :389-405). Un modèle sans paramètre d'édition : RIG v2 l'arrête
///     (:423-426, « n'a pas de Code de Paramètre Edition ») ; la V3 aussi, champ en rouge, rien d'écrit.
///
///   - LE DESTINATAIRE « AUTRE » (:196, :214-218, :331-358 ; lot 30b du 09/12/2026) : sa désignation (txtDesignation, obligatoire, Designer:104), son
///     adresse (Adresse, obligatoire, Designer:94) et ses courriels (ULT_TEXT_MULTIMAIL, facultatif). RIG v2 n'en garde dans l'édition que l'entité
///     (CODE et VALEUR NULL, LIBELLE = la désignation, ADRESSE = AdresseMultiLignesPourEdition de l'adresse choisie, EMAIL) : la V3 écrit ce bloc adresse
///     tel que l'agent le saisit (une ligne par ligne d'adresse, séparées par « | » comme EditionsEvenement.BlocAdresseAsync). Avec un courriel, l'édition
///     part aussi par courriel (:346-361) : DMNED_ADRESSE_MAIL_DESTINATAIRE, DMNED_ENVOI_PAR_MAIL, le type DIVJUDN, le sujet = le libellé du document,
///     le corps « Bonjour, ... Le Greffier. » suivi de la signature judiciaire du greffe (RigGreffe.SignatureJudiciaire(true), RigTools\TOOLS\RigGreffe.cs:1018-1029).
///     L'adresse que le contrôle Ult_Adresse de RIG v2 choisit dans le référentiel n'y est pas recopiée : seul son bloc va dans l'édition.
/// Les parties, postulants et plaidants de l'instance (INS_D, INS_POD... :160-175) : l'instance liée est au lot 42.
/// </summary>
internal static class CourrierJudiciairePcV2
{
    /// <summary>La section « Courrier » de la fiche et ses saisies.</summary>
    internal const string Section = "Courrier", ChampModeles = "Courriers proposés", ChampCourrier = "Courrier judiciaire",
                          ChampDestinataire = "Destinataire du courrier",
                          // Le destinataire « AUTRE » (OPE_COURRIER_RECLAMATION.cs:214-218 : visibles pour lui seul).
                          ChampDesignationAutre = "Désignation du destinataire", ChampAdresseAutre = "Adresse du destinataire",
                          ChampCourrielAutre = "Courriel du destinataire";

    /// <summary>Le destinataire « AUTRE » de RIG v2 (« Autre destinataire », :198).</summary>
    internal const string Autre = "AUTRE";

    /// <summary>Le destinataire « document interne » de RIG v2 (« DI », :208).</summary>
    internal const string DocumentInterne = "DI";

    internal static readonly string[] Saisies =
    [
        GesteEcran.Cle(Section, ChampCourrier), GesteEcran.Cle(Section, ChampDestinataire), GesteEcran.Cle(Section, ChampDesignationAutre),
        GesteEcran.Cle(Section, ChampAdresseAutre), GesteEcran.Cle(Section, ChampCourrielAutre),
        GesteEcran.Cle(Section, ChampAutresCourriers),
    ];

    /// <summary>Les courriers de plus de la meme modification (l'etape « Courrier Divers » se repete dans RIG v2 ; RIG_DEV depuis 2025 : 438 des 659 demandes MPC d'une instance avec courrier en ont
    /// plusieurs, la fiche d'instance et le PV d'audience) : une ligne par courrier, « CODE » ou « CODE ; destinataire ». Lot 38 du plan-9ec7f16d.</summary>
    internal const string ChampAutresCourriers = "Autres courriers";

    /// <summary>Le courrier principal (null : celui des champs) puis chaque ligne des autres.</summary>
    internal static IEnumerable<(string Code, string Destinataire)?> Lignes(GesteEnCours geste)
        => (geste.Valeur(Section, ChampAutresCourriers) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split(';', 2, StringSplitOptions.TrimEntries)).Select(l => ((string, string)?)(l[0], l.Length > 1 ? l[1] : "")).Prepend(null);

    /// <summary>Le courrier prévu, contrôlé avant toute écriture : le modèle, son paramètre d'édition, son destinataire (null : le document interne) et
    /// la source de l'édition (l'entité et son numéro source).</summary>
    internal sealed record CourrierPrevu(CourriersDuDossier.ModeleJudiciaire Modele, EditionsV2.ParametreEdition Parametre, EditionsEvenementV2.Destinataire? Destinataire,
                                         string CodeSource, string? ValeurSource, string? LibelleSource, string? CorpsCourriel = null);

    private static string TypeEntite(ProcedureLue p) => p.Pc ? "PROCEDURE_COLLECTIVE" : "PREVENTION";

    private static IssueGeste Rouge(string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(Section, libelle, message)]);

    /// <summary>Les modèles proposés pour la PC ou la prévention (actifs, de son type d'entité), dans l'ordre du code ; <paramref name="code"/> : ce
    /// modèle, quels que soient son type et son état. Lus par la lecture commune des modèles (CourriersDuDossier.ModelesAsync, lot 23 du
    /// plan-78e3a1ea). Table absente : aucun.</summary>
    internal static Task<List<CourriersDuDossier.ModeleJudiciaire>> ModelesAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct,
                                                                                string? code = null)
        => CourriersDuDossier.ModelesAsync(cn, tx, [TypeEntite(p)], ct, code);

    /// <summary>Les lignes du tableau « Courriers proposés » : « Code », « Courrier », « Destinataire ».</summary>
    internal static async Task<string[][]> LignesAsync(SqlConnection cn, ProcedureLue p, CancellationToken ct)
        => [.. (await ModelesAsync(cn, null, p, ct)).Select(m => new[] { m.Code, m.Libelle, m.AvecDestinataire ? "à choisir" : "document interne" })];

    /// <summary>
    /// LE COURRIER SAISI, contrôlé avant toute écriture (chaque refus met son champ en rouge) : le type de courrier est obligatoire dès que la section
    /// est remplie (Designer:74) ; le modèle existe, il est actif et de l'entité ; il a un paramètre d'édition, présent dans la base du greffe ; le
    /// destinataire, obligatoire (Designer:84), est « DI » pour un modèle sans destinataire, et sinon « DI » ou un destinataire de la liste de la PC ou
    /// de la prévention (« CODE », « CODE/valeur »). Rend (null, null) quand rien n'est saisi.
    /// </summary>
    internal static async Task<(CourrierPrevu? Prevu, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, ProcedureLue p, CancellationToken ct,
        (string Code, string Destinataire)? ligne = null)
    {
        // Une ligne de « Autres courriers » : son code et son destinataire, ses fautes sur ce champ.
        IssueGeste Rouge(string champ, string message) => CourrierJudiciairePcV2.Rouge(ligne is null ? champ : ChampAutresCourriers, message);
        var code = ligne?.Code ?? (geste.Valeur(Section, ChampCourrier) ?? "").Trim();
        var destinataire = ligne?.Destinataire ?? (geste.Valeur(Section, ChampDestinataire) ?? "").Trim();
        if (ligne is not null && destinataire.Equals(Autre, StringComparison.OrdinalIgnoreCase))
            return (null, Rouge(ChampAutresCourriers, $"« {Autre} » (désignation et adresse libres) se saisit au premier courrier : inversez les deux."));
        var designationAutre = (geste.Valeur(Section, ChampDesignationAutre) ?? "").Trim();
        var adresseAutre = (geste.Valeur(Section, ChampAdresseAutre) ?? "").Trim();
        var courrielAutre = (geste.Valeur(Section, ChampCourrielAutre) ?? "").Trim();
        // Les champs du destinataire « AUTRE » ne sont visibles que pour lui (:214-218) : saisis pour un autre destinataire, ils passent en rouge.
        if (ligne is null && !destinataire.Equals(Autre, StringComparison.OrdinalIgnoreCase)
            && new[] { (ChampDesignationAutre, designationAutre), (ChampAdresseAutre, adresseAutre), (ChampCourrielAutre, courrielAutre) }
                .FirstOrDefault(c => c.Item2.Length > 0) is { Item1: { } champAutre })
            return (null, Rouge(champAutre, $"« {champAutre} » ne vaut que pour le destinataire « {Autre} » (RIG v2 : « Autre destinataire ») : videz-le, " +
                                            $"ou choisissez « {Autre} » dans « {ChampDestinataire} »."));
        if (code.Length == 0 && destinataire.Length == 0) return (null, null);
        if (code.Length == 0)
            return (null, Rouge(ChampCourrier, $"« {ChampCourrier} » est obligatoire pour éditer un courrier (RIG v2 : « Type courrier ») : choisissez-le, ou videz « {ChampDestinataire} »."));
        var proposes = await ModelesAsync(geste.Base, geste.Transaction, p, ct);
        if ((await ModelesAsync(geste.Base, geste.Transaction, p, ct, code)).FirstOrDefault() is not { } modele)
            return (null, Rouge(ChampCourrier, $"Le courrier « {code} » n'existe pas dans la base du greffe (COURRIER_JUDICIAIRE). Courriers proposés pour {p.EnMots} : " +
                                               (proposes.Count == 0 ? "aucun." : string.Join(", ", proposes.Select(m => m.Code)) + ".")));
        if (!modele.Actif || modele.TypeEntite != TypeEntite(p))
            return (null, Rouge(ChampCourrier, $"Le courrier « {modele.Code} » n'est pas proposé pour {p.EnMots} ({(modele.Actif ? $"courrier d'une entité {modele.TypeEntite}" : "courrier inactif")}). " +
                                               "Courriers proposés : " + (proposes.Count == 0 ? "aucun." : string.Join(", ", proposes.Select(m => m.Code)) + ".")));
        if (modele.Parametre is null)
            return (null, Rouge(ChampCourrier, $"Le paramétrage du courrier judiciaire {modele.Code} - {modele.Libelle} n'a pas de code de paramètre d'édition : RIG v2 ne l'édite pas. Merci de contacter AMITEL."));
        if (await EditionsV2.ParametreAsync(geste, modele.Parametre, ct) is not { } parametre)
            return (null, Rouge(ChampCourrier, $"Le paramètre d'édition {modele.Parametre} du courrier {modele.Code} n'existe pas dans la base du greffe : RIG v2 ne peut pas éditer ce courrier."));

        EditionsEvenementV2.Destinataire? retenu = null;
        if (!modele.AvecDestinataire)
        {
            if (destinataire.Length > 0 && !destinataire.Equals(DocumentInterne, StringComparison.OrdinalIgnoreCase))
                return (null, Rouge(ChampDestinataire, $"Le courrier {modele.Code} n'a pas de destinataire (COUJU_WITH_DEST) : RIG v2 l'adresse au document interne (« {DocumentInterne} »). Videz ce champ."));
        }
        else if (destinataire.Length == 0)
            return (null, Rouge(ChampDestinataire, $"Le destinataire du courrier {modele.Code} est obligatoire : « {DocumentInterne} » (document interne) ou un destinataire de la liste de {p.EnMots} (« LIQ », « DIR », « CODE/valeur »)."));
        else if (destinataire.Equals(Autre, StringComparison.OrdinalIgnoreCase))
        {
            // Le destinataire « AUTRE » (:331-358) : la désignation et l'adresse sont obligatoires (Designer:94, :104) ; les courriels, facultatifs,
            // se contrôlent comme ULT_TEXT_MULTIMAIL (plusieurs adresses séparées par « ; »).
            if (designationAutre.Length == 0)
                return (null, Rouge(ChampDesignationAutre, $"« {ChampDesignationAutre} » est obligatoire pour le destinataire « {Autre} » (RIG v2 : « Désignation »)."));
            var lignesAdresse = adresseAutre.Split(['\n', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (lignesAdresse.Length == 0)
                return (null, Rouge(ChampAdresseAutre, $"« {ChampAdresseAutre} » est obligatoire pour le destinataire « {Autre} » (RIG v2 : « Adresse ») : une ligne " +
                                                       "par ligne de l'adresse, le code postal et la localité sur la dernière."));
            var courriels = courrielAutre.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (courriels.FirstOrDefault(m => !System.Text.RegularExpressions.Regex.IsMatch(m, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) is { } invalide)
                return (null, Rouge(ChampCourrielAutre, $"« {ChampCourrielAutre} » : l'adresse « {invalide} » n'est pas une adresse de courriel valide."));
            retenu = new EditionsEvenementV2.Destinataire
            {
                ParDefaut = "1", Libelle = designationAutre, Adresse = string.Join("|", lignesAdresse), Email = string.Join(";", courriels),
            };
        }
        else if (!destinataire.Equals(DocumentInterne, StringComparison.OrdinalIgnoreCase))
        {
            if (DepotsPcV2.Lignes(destinataire).Skip(1).Any())
                return (null, Rouge(ChampDestinataire, "Un seul destinataire par courrier (RIG v2 : une liste à choix unique)."));
            var (lus, refus) = await DepotsPcV2.AutresDestinatairesAsync(geste, p.Pc ? "PRCLL" : "PREVE", p.Id, destinataire, ct);
            if (lus is not [var unique]) return (null, Rouge(ChampDestinataire, refus ?? $"Aucun destinataire « {destinataire} » dans la liste de {p.EnMots}."));
            retenu = unique;
        }

        string? source = p.NumeroSource.Length > 0 ? p.NumeroSource : null;
        if (!p.Pc && (await EditionsV2.ColonnesAsync(geste, "pcol.Prevention", ct)).Contains("NumeroSource"))
            await using (var r = await geste.LireAsync("SELECT NumeroSource AS PREVE_NUMERO_SOURCE FROM pcol.Prevention WHERE Id = @id", ct, new SqlParameter("@id", p.Id)))
                source = await r.ReadAsync(ct) && r[0] is string s && s.Trim().Length > 0 ? s.Trim() : null;
        // Le libellé de la source : le nom de l'affaire de l'entité mère (EntiteMere.NomDemande, :286 ; posé par le tableau des éditions,
        // DemandeEdition.cs:3350-3366), comme l'édition Facture de la modification.
        // Le corps du courriel d'un destinataire « AUTRE » qui en a un (:350-357) : lu ici, avant toute écriture.
        string? corps = null;
        if (destinataire.Equals(Autre, StringComparison.OrdinalIgnoreCase) && retenu is { Email.Length: > 0 })
            corps = "Bonjour, \r\n \r\nVous trouverez en pièce jointe le Document '" + modele.Libelle + "'\r\n  \r\nLe Greffier.\r\n \r\n"
                    + (await SignatureJudiciaireAsync(geste, ct)).Replace("<br>", "\r\n").Replace("<br />", "\r\n");
        return (new CourrierPrevu(modele, parametre, retenu, p.Pc ? "PROC_COLL" : "PREVENTION", source, p.Nom.Length > 0 ? p.Nom : null, corps), null);
    }

    /// <summary>
    /// RigGreffe.SignatureJudiciaire(true) (RigTools\TOOLS\RigGreffe.cs:1018-1029) : le nom du greffe des éditions (TypeEtNomGreffeMin,
    /// DepotsPcV2.GreffeNomAsync), « Service judiciaire », la ligne d'adresse, le code postal et la ville du greffe (INFO_GREFFE), le site
    /// d'Infogreffe et le site local s'il existe ; lignes terminées par « &lt;br /&gt; ». Une colonne absente de la base reste vide.
    /// </summary>
    internal static async Task<string> SignatureJudiciaireAsync(GesteEnCours geste, CancellationToken ct)
    {
        const string br = "<br />";
        string ligne = "", cp = "", ville = "", site = "";
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(ig.LigneAdresse, N''), ISNULL(ig.CodePostal, N''), ISNULL(ig.Ville, N''), ISNULL(ig.SiteLocal, N'') FROM ref.InformationGreffe AS ig
            """, ct))
            if (await r.ReadAsync(ct)) (ligne, cp, ville, site) = (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3));
        var signature = await DepotsPcV2.GreffeNomAsync(geste, ct) + ' ' + br + "Service judiciaire" + br + ligne + br + cp + ' ' + ville + br + "https://www.infogreffe.fr" + br;
        return site.Length > 0 ? signature + site + br : signature;
    }

    /// <summary>
    /// L'ÉDITION DU COURRIER sur la demande <paramref name="idDemande"/> (CreateDemandeEditionByParametreGeneration, :235-241, imprimée :241) : le
    /// libellé du modèle, sa source, son destinataire -- le document interne (DemandeEdition.SauveIEdition : « Document interne », ni adresse ni coffre),
    /// ou l'entité de la liste (code, valeur, nom, adresse, courriel, référence, coffre-fort : l'ENTITE de DestinatairesEditionsLot2) --, et ses
    /// paramètres de génération HAS_OBSERVATION et NUM_DEMANDE, comme le certificat de dépôt (DepotsPcV2.EcrireCertificatAsync). Rend son id.
    /// </summary>
    internal static async Task<int> EcrireAsync(GesteEnCours geste, CourrierPrevu c, int idDemande, string numeroDemande, CancellationToken ct, string? numeros = null)
    {
        var colonnes = new Dictionary<string, object?>
        {
            ["DMNED_PARAMETRE_GENERATION"] = DepotsPcV2.Generation(new Dictionary<string, string>
            {
                ["HAS_OBSERVATION"] = await DepotsPcV2.ObservationAsync(geste, c.Parametre.Code, ct), ["NUM_DEMANDE"] = numeroDemande,
            }),
            ["DMNED_TYPE_DESTINATAIRE"] = "ENTITE", ["DMNED_IMPRESSION"] = true, ["DMNED_LIBELLE_SOURCE"] = c.LibelleSource,
        };
        // Son processus, celui du reglage (EDIT_INS, EDIT_PC ; RIG_DEV : 1 047 fiches et proces-verbaux sur 1 047, lot 38 du plan-9ec7f16d).
        // Sa maquette et son recto verso de meme ; ses numeros : ceux de l'affaire, « role repertoire » ou le numero de la procedure.
        if (await EditionsEvenementV2.ReglageEditionAsync(geste, c.Parametre.Code, ct) is { } reglage)
        {
            string P(string cle) => reglage.Parametres.GetValueOrDefault(cle, "").Trim();
            if (P("CODE_PROCESSUS").Length > 0) colonnes["DMNED_CODE_PROCESSUS"] = P("CODE_PROCESSUS");
            if (P("CODE_MAQUETTE").Length > 0) colonnes["DMNED_CODE_MAQUETTE"] = P("CODE_MAQUETTE");
            if (P("RECTO_VERSO") is "1" or "True" or "true") colonnes["DMNED_RECTO_VERSO"] = true;
        }
        if (numeros is { Length: > 0 }) colonnes["DMNED_LES_NUMEROS"] = numeros;
        if (c.Destinataire is { } d)
        {
            // Le destinataire « AUTRE » n'a pas de code d'entité : RIG v2 écrit NULL, pas '' (une chaîne vide affectée à une colonne DBString la
            // passe à isNull, RigTools\SQL\DBObject.cs:165-167). fix-ok: cause lue le 10/12/2026 (lot 48) -- '' était écrit, que le banc masquait par ISNULL.
            colonnes["DMNED_CODE_ENTITE_DESTINATAIRE"] = d.Code.Length == 0 ? null : d.Code;
            colonnes["DMNED_VALEUR_ID_DESTINATAIRE"] = d.Valeur.Length == 0 ? null : d.Valeur;
            colonnes["DMNED_DESIGNATION_DESTINATAIRE"] = d.Libelle;
            colonnes["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = d.Adresse.Length == 0 ? null : d.Adresse;
            colonnes["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = d.Email.Length == 0 ? null : d.Email;
            colonnes["DMNED_REFERENCE_DESTINATAIRE"] = d.Reference;
            colonnes["DMNED_NOM_COFFRE_FORT"] = d.NomCoffre.Length == 0 ? null : d.NomCoffre;
            colonnes["DMNED_ENVOI_AU_COFFRE"] = d.NomCoffre.Length > 0;
            // Le destinataire « AUTRE » qui a un courriel (:346-357) : l'édition part aussi par courriel.
            if (c.CorpsCourriel is { } corps)
            {
                colonnes["DMNED_ENVOI_PAR_MAIL"] = true;
                colonnes["DMNED_EMAIL_TYPE"] = "DIVJUDN";
                colonnes["DMNED_EMAIL_SUJET"] = c.Modele.Libelle;
                colonnes["DMNED_EMAIL_CORPS"] = corps;
            }
        }
        else
        {
            colonnes["DMNED_DESIGNATION_DESTINATAIRE"] = "Document interne";
            colonnes["DMNED_ENVOI_AU_COFFRE"] = false;
        }
        return await EditionsV2.DemandeEditionAsync(geste, idDemande, c.Parametre, c.Modele.Libelle, c.CodeSource, c.ValeurSource, null, null, ct, colonnes);
    }

    /// <summary>La trace du courrier écrit (famille « demande », comme le certificat de dépôt).</summary>
    internal static TraceGeste Trace(int id, CourrierPrevu c, string numeroDemande) =>
        new("demande", $"le courrier {c.Modele.Code} - {c.Modele.Libelle}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Courrier"] = c.Modele.Code, ["Destinataire"] = c.Destinataire?.Libelle ?? "Document interne", ["Demande"] = numeroDemande,
            });
}
