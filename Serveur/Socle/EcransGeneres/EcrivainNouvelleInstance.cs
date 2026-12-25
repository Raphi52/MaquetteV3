using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurNouvelleInstance;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Correction d'instance » (PROC_XAFF) : ENREGISTRER une instance corrigee. Mode d'emploi : EcrivainEcran.cs ; la fiche et ce qui s'y
/// modifie : LecteurNouvelleInstance.cs (Modifiables). Plan « RIG v3 100 % fonctionnel », lot 5, 26/11/2026 ; code affaire, natures et
/// acte de saisine, lot 16 du plan-0b5d53ce, 04/12/2026.
///
/// SOURCE (ancien RIG) : ETP_CORRECT_INSTANCE / OPE_CORRECT_INSTANCE (PROC_XAFF\ETP_CORRECT_INSTANCE) ; DoSauve =
/// instance.Sauve puis demande.Sauve (OPE_CORRECT_INSTANCE.cs:95-98).
///
/// CONTROLES DE RIG v2, avant toute ecriture (chaque champ fautif en rouge, IssueGeste.Champ) :
///   1. l'instance existe et est d'un type de numero de role de XAFF (« Instance introuvable ») ;
///   2. elle n'est pas tenue par une autre demande (VerrouDemandeV2, sequenceur 2J) ;
///   3. chaque champ envoye se modifie dans la V3 (LecteurNouvelleInstance.Modifiables) ;
///   4. obligatoires (MetierObligatoire, OPE_CORRECT_INSTANCE.Designer.cs) : Code affaire (:91), Date d'enrôlement (:102), Date saisine
///      tribunal (:112), Nature de l'affaire (:166), Nature particulière (:175), Acte de saisine (:184) ; une date se lit ;
///   5. LE CODE AFFAIRE : un code de la liste de ComboCodeAffaire, CODE_AFFAIRE du type de l'instance (« WHERE
///      R_CODEAFFAIR_TYPE_INSTANCE = <type> », DoInitZoneSaisie, :29-30) ; il se saisit par son code, « code · libellé » se lit aussi ;
///   6. LA NATURE ET L'ACTE, revalides quand le code affaire OU eux-memes changent (ComboCodeAffaire_ChangementValeur, :46-93) : dans
///      la liste du code affaire (CODE_AFFAIRE.GetLstNaturesAffairesPossible et GetLstCodesActesProcePossible, TableRef\CODE_AFFAIRE.cs:
///      89-157) -- avec « plus » (R_CODEAFFAIR_NATURE_AFF_PLUS, _CODE_ACTE_PRO_PLUS), toute la table filtree par les expressions OUI et
///      NON (ConstructionRegEx, :220-241 : EcrivainInjonctionsDePayer.TypesDecision, la meme lecture) ; sans « plus », la seule valeur par
///      defaut du code (R_CODEAFFAIR_NATURE_AFF, _CODE_ACTE_PRO). Hors liste, au mot pres de RIG v2 (:58, :76) : « La nature affaire de
///      l'instance n'est pas compatible avec le code affaire selectionné. », « L'acte de saisine de l'instance n'est pas compatible avec
///      le code affaire selectionné » -- RIG v2 le dit puis VIDE le champ (:63, :81), que l'obligatoire refuse a la sauvegarde ; la V3
///      refuse au champ, avec ce message, ce qui revient au meme sans rien perdre de la saisie ;
///   7. la nature particuliere est un code de NAT_AFF_PART (ULT_COMBO_NAT_AFF_PART, makeSqlStandard sur la table entiere) ;
///   8. « Délivrance de l'acte » est un code de la table DELIVRANCE (ComboDelivranceActe, liste de la table).
/// RIG v2 ne controle pas l'ordre des dates dans cette etape (aucun VerifierDates dans OPE_CORRECT_INSTANCE) : la V3 non plus.
///
/// CE QUI S'ECRIT : instance.Sauve puis demande.Sauve (OPE_CORRECT_INSTANCE.cs:95-98), lot 16 du plan-0b5d53ce (04/12/2026) pour la demande :
///   - v2.INSTANCE : les champs modifies (un code par son code), et ce qu'Instance.Sauve y ajoute (SauvegardeInstanceV2.SauverAsync, commun
///     avec EcrivainInstanceJudiciaire : date de mise a jour Infogreffe et effet du declencheur T_INSTANCE_MAJ_TOP_EXPERIAN, numero source,
///     MAJNomInstance -- un nom courant vide est refait des parties, Instance.cs:849-878) ;
///   - LA DEMANDE XAFF validee (MetierFacture = false, PROC_XAFF.Designer.cs:271 : sans facture) : etat V, l'affaire et le nom courant de
///     l'instance (pas le nom des parties, a la difference de MJUD : RIG_DEV, 27 contre 0 hors postes de developpement ; D2632800135
///     « SITA#MCA DE ANDRADE » = le nom courant saisi), indicatif = le role, numeros d'Instance.Demande_LesNumeros (« role repertoire » puis le numero de la PC, Instance.cs:
///     425-436, pose par l'etape de selection, OPE_SELECT_ENTITE_JUDICIAIRE.cs:116-117), dossiers 2J puis 2P ou 2R, date de validation,
///     arrivee, categorie et ligne du rapport general (SauvegardeInstanceV2.DemandeInstanceAsync). RIG_DEV : 2 100 demandes XAFF validees
///     depuis 2025, toutes avec 2J ; 553 des 567 sur une instance a PC avec 2P (D2633800046 sur 2025J00061). Leurs numeros y portent apres
///     le role un second numero que le code de RIG v2 ne pose pas (« 2025J00061  2532300008 ») : 417 viennent du banc automatique
///     (SRVAZUREDEVOPS), l'echantillon des autres de postes de developpement (PCDUDZICW11, RIGAPPDEVMOTEUR), sur 187 instances en tout ;
///     la V3 suit le code.
/// Trace : famille « affaire », « a modifie », avant et apres ; la demande.
///
/// LES SOUS-LISTES (lot 42 du plan-0b5d53ce, 09/12/2026) : les etapes que PROC_XAFF.SetPhase charge (PROC_XAFF.cs:69-162) -- parties
/// (modifiees ou supprimees : XAFF n'en ajoute pas, OPE_PARTIE.cs:460-466), appels d'affaire, decision judiciaire, chef de demande,
/// calendrier de procedure et evenements survenus et futurs avec leurs editions -- se saisissent et s'ecrivent par EtapesInstanceV2.cs
/// (son en-tete), apres l'instance, comme les sous-listes d'Instance.Sauve ; XAFF n'ouvre le prochain appel, la decision, le chef de
/// demande d'une RP et le calendrier que s'ils existent deja (MetierNature = Entree sinon) : il n'en cree pas le premier.
/// SANS OBJET : la note sur l'instance (son chargement est en commentaire, PROC_XAFF.cs:158-162) et la reponse du defendeur (region vide,
/// PROC_XAFF.cs:141-143) -- RIG v2 ne les charge pas en XAFF ; elles se saisissent par l'ecran « Instance judiciaire » (MJUD).
/// Les zones de chaque sous-liste sont celles de PROC_MJUD (EtapesInstanceV2, en-tete : avocats, adresse, repertorie, naissance et aide
/// juridictionnelle d'une partie ; heure d'appel et commentaire ; juge, greffier, relance des editions et voie de recours d'une decision ;
/// auteur et texte d'un evenement). PROC_XAFF declare 17 etapes (PROC_XAFF.Designer.cs:26-42) : toutes sont faites ou sans objet ; aucune
/// n'est renvoyee, le message du geste n'a plus de « Non repris ».
/// </summary>
internal sealed class EcrivainNouvelleInstance : IEcrivainEcran
{
    internal const string NomEcran = "Correction d'instance";

    public string Procedure => "PROC_XAFF";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    /// <summary>Les messages de ComboCodeAffaire_ChangementValeur, au mot pres (OPE_CORRECT_INSTANCE.cs:58, :76).</summary>
    internal const string NatureIncompatible = "La nature affaire de l'instance n'est pas compatible avec le code affaire selectionné.",
                          ActeIncompatible = "L'acte de saisine de l'instance n'est pas compatible avec le code affaire selectionné";

    private enum Sorte { Texte, Date, Code }

    /// <summary>Les champs ecrits et leur colonne de v2.INSTANCE (OPE_CORRECT_INSTANCE.cs:33-43).</summary>
    private static readonly (string Champ, string Colonne, Sorte Sorte)[] Colonnes =
    [
        (ChampCodeAffaire, "INSTN_CODE_AFFAIRE", Sorte.Code), (ChampNature, "INSTN_NATURE_AFFAIRE", Sorte.Code),
        (ChampNatureParticuliere, "INSTN_NAT_AFF_PART", Sorte.Code), (ChampActe, "INSTN_CODE_ACTE_PROCE", Sorte.Code),
        (ChampEnrolement, "INSTN_DATE_ENROLEMENT", Sorte.Date), (ChampSaisine, "INSTN_DATE_SAISINE_GREFFE", Sorte.Date),
        (ChampPremiereAudience, "INSTN_PREMIERE_AUDIENCE", Sorte.Date), (ChampNomCourant, "INSTN_NOM_COURANT", Sorte.Texte),
        (ChampDateActe, "INSTN_DATE_ACTE", Sorte.Date), (ChampDelivrance, "INSTN_DELIVRANCE", Sorte.Texte), (ChampTexteActe, "INSTN_TEXTE_ACTE", Sorte.Texte),
    ];

    /// <summary>Les champs obligatoires (MetierObligatoire du Designer).</summary>
    private static readonly string[] Obligatoires = [ChampCodeAffaire, ChampEnrolement, ChampSaisine, ChampNature, ChampNatureParticuliere, ChampActe];

    /// <summary>Un code saisi : son code seul (la fiche lit « code · libellé », FormeLigne.Joindre).</summary>
    internal static string Code(string saisi) => saisi.Split(" · ", 2)[0].Trim();

    private static ChampEnErreur Erreur(string champ, string message) => IssueGeste.Champ(SectionInstance, champ, message);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var id] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            || await LireInstanceAsync(geste.Base, geste.Transaction, n, ct) is not { } i)
            return IssueGeste.Refuser($"Instance introuvable dans la base du greffe ({string.Join(", ", geste.Demande.Ids)}).");
        if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Instance", VerrouDemandeV2.SequenceurInstance, id, ct) is { } verrou)
            return IssueGeste.Refuser(verrou);

        var prefixe = GesteEcran.Cle(SectionInstance, "");
        var saisis = new Dictionary<string, string>(StringComparer.Ordinal);
        // Les sous-listes de l'instance que PROC_XAFF charge (lot 42 du plan-0b5d53ce : EtapesInstanceV2).
        var etapes = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var (cle, valeur) in geste.Demande.Valeurs)
        {
            if (EtapesInstanceV2.Reconnaitre(cle) is { } etape && !EtapesInstanceV2.TextesProcedure.Contains(etape.Champ))
            {
                if (!etapes.TryGetValue(etape.Section, out var champsEtape)) etapes[etape.Section] = champsEtape = new(StringComparer.Ordinal);
                champsEtape[etape.Champ] = valeur.Trim();
                continue;
            }
            var libelle = cle.StartsWith(prefixe, StringComparison.Ordinal) ? cle[prefixe.Length..] : null;
            if (libelle is null || !Modifiables.Contains(libelle))
                return IssueGeste.Refuser($"« {cle} » ne se modifie pas sur l'instance {i.Role} dans la V3.");
            saisis[libelle] = valeur.Trim();
        }
        // Un code se compare et s'ecrit par son code ; la base porte le code brut.
        var bruts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ChampCodeAffaire] = i.CodeAffaireBrut, [ChampNature] = i.NatureBrute, [ChampNatureParticuliere] = i.NatureParticuliere,
            [ChampActe] = i.ActeBrut,
        };
        foreach (var (champ, _, _) in Colonnes.Where(c => c.Sorte == Sorte.Code && saisis.ContainsKey(c.Champ)))
            saisis[champ] = Code(saisis[champ]);

        // 4. Obligatoires et dates.
        var erreurs = new List<ChampEnErreur>();
        foreach (var (champ, _, sorte) in Colonnes.Where(c => saisis.ContainsKey(c.Champ)))
        {
            var v = saisis[champ];
            if (v.Length == 0 && Obligatoires.Contains(champ)) erreurs.Add(Erreur(champ, CreationV2.Obligatoire(champ)));
            else if (sorte == Sorte.Date && v.Length > 0 && CreationV2.Date(v) is null) erreurs.Add(Erreur(champ, $"« {champ} » : date illisible ({v})."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // 5. Le code affaire, dans la liste de son type d'instance.
        var code = saisis.TryGetValue(ChampCodeAffaire, out var c) ? c : i.CodeAffaireBrut;
        var codeChange = !string.Equals(code, i.CodeAffaireBrut, StringComparison.Ordinal);
        Listes? listes = null;
        if (codeChange || saisis.ContainsKey(ChampNature) || saisis.ContainsKey(ChampActe))
        {
            listes = await ListesAsync(geste, code, i.TypeInstance, ct);
            if (listes is null)
                return IssueGeste.Refuser(Erreur(ChampCodeAffaire,
                    $"« {ChampCodeAffaire} » : « {code} » n'est pas un code affaire du type d'instance {i.TypeInstance} (table CODE_AFFAIRE)."));
        }
        // 6. Nature et acte, revalides contre le code affaire (le saisi, sinon celui de l'instance).
        if (listes is { } l)
        {
            var nature = saisis.TryGetValue(ChampNature, out var na) ? na : i.NatureBrute;
            var acte = saisis.TryGetValue(ChampActe, out var ac) ? ac : i.ActeBrut;
            if ((codeChange || saisis.ContainsKey(ChampNature)) && nature.Length > 0 && !await l.NaturePermiseAsync(geste, nature, ct))
                erreurs.Add(Erreur(ChampNature, NatureIncompatible));
            if ((codeChange || saisis.ContainsKey(ChampActe)) && acte.Length > 0 && !await l.ActePermisAsync(geste, acte, ct))
                erreurs.Add(Erreur(ChampActe, ActeIncompatible));
            // RIG v2 vide puis exige (:63, :81) : une nature ou un acte vides de l'instance, sous un code change, sont a saisir.
            if (codeChange && nature.Length == 0) erreurs.Add(Erreur(ChampNature, CreationV2.Obligatoire(ChampNature)));
            if (codeChange && acte.Length == 0) erreurs.Add(Erreur(ChampActe, CreationV2.Obligatoire(ChampActe)));
        }
        // 7. et 8. Les tables de la nature particuliere et de la delivrance.
        if (saisis.TryGetValue(ChampNatureParticuliere, out var part) && part.Length > 0
            && !await ExisteAsync(geste, "SELECT COUNT(*) FROM v2.NAT_AFF_PART WHERE R_NATAFFPART_VALEUR = @v", part, ct))
            erreurs.Add(Erreur(ChampNatureParticuliere, $"« {ChampNatureParticuliere} » : « {part} » n'est pas une nature particulière de la table NAT_AFF_PART."));
        if (saisis.TryGetValue(ChampDelivrance, out var delivrance) && delivrance.Length > 0
            && !await ExisteAsync(geste, "SELECT COUNT(*) FROM v2.DELIVRANCE WHERE R_DELIVRANCE_VALEUR = @v", delivrance, ct))
            erreurs.Add(Erreur(ChampDelivrance, $"« {ChampDelivrance} » : « {delivrance} » n'est pas une délivrance de la table DELIVRANCE."));
        // Les sous-listes, controlees avant toute ecriture.
        var cible = new EtapesInstanceV2.Cible(n, i.Role, i.TypeInstance, Code(code), Xaff: true);
        var planEtapes = await EtapesInstanceV2.PreparerAsync(geste, cible, etapes, erreurs, ct);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var avant = i.Valeurs;
        string Avant(string champ) => bruts.TryGetValue(champ, out var b) ? b : avant[champ];
        var changes = saisis.Where(s => Avant(s.Key) != s.Value).ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        if (changes.Count == 0 && planEtapes.Vide) return IssueGeste.Refuser($"Aucun champ n'est modifié : l'instance {i.Role} garde ses valeurs.");

        var affectations = new List<string>();
        var parametres = new List<SqlParameter>();
        foreach (var (champ, colonne, sorte) in Colonnes.Where(x => changes.ContainsKey(x.Champ)))
        {
            affectations.Add($"{colonne} = @{colonne}");
            var v = changes[champ];
            parametres.Add(new SqlParameter($"@{colonne}", v.Length == 0 ? DBNull.Value : sorte == Sorte.Date ? CreationV2.Date(v)!.Value : v));
        }
        // instance.Sauve puis demande.Sauve (OPE_CORRECT_INSTANCE.cs:95-98) : Instance.Sauve (SauvegardeInstanceV2), puis la demande XAFF
        // validee, ses numeros poses par l'etape de selection (Instance.Demande_LesNumeros : role, repertoire, puis la PC).
        var sauvegarde = await SauvegardeInstanceV2.SauverAsync(geste, n, affectations, parametres, ct);
        var ecritesEtapes = await EtapesInstanceV2.EcrireAsync(geste, cible, planEtapes, ct);
        var (demande, refusDemande) = await SauvegardeInstanceV2.DemandeInstanceAsync(geste, CodeProcessus, n, numerosAvecProcedure: true,
            SauvegardeInstanceV2.NomDemande.NomCourant, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);

        var editions = await EtapesInstanceV2.EditionsAsync(geste, ecritesEtapes, demande.Id, demande.Numero, ct);

        var champs = string.Join(", ", Colonnes.Where(x => changes.ContainsKey(x.Champ)).Select(x => $"« {x.Champ} »"));
        var precisions = new List<string>();
        if (champs.Length > 0) precisions.Add(champs);
        precisions.AddRange(ecritesEtapes.Precisions);
        if (sauvegarde.NomCourantRefait is { } nomRefait) precisions.Add($"nom courant refait des parties : « {nomRefait} »");
        precisions.Add($"demande {demande.Numero} validée");
        precisions.AddRange(editions);
        var traces = new List<TraceGeste>();
        if (changes.Count > 0) traces.Add(new TraceGeste("affaire", $"l'instance {i.Role}", id, "a modifie", changes.Keys.ToDictionary(x => x, Avant), changes));
        traces.AddRange(ecritesEtapes.Traces);
        traces.Add(new TraceGeste("demande", $"la demande {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Numero = demande.Numero, Processus = CodeProcessus, Etat = "V", Instance = i.Role }));
        return IssueGeste.Ecrit($"Instance {i.Role} corrigée dans la base du greffe : {string.Join(" ; ", precisions)}.", [id], [.. traces]);
    }

    private const string CodeProcessus = "XAFF";


    private static async Task<bool> ExisteAsync(GesteEnCours geste, string sql, string valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur));
        await r.ReadAsync(ct);
        return r.GetInt32(0) > 0;
    }

    /// <summary>
    /// Les listes de la nature et de l'acte d'un code affaire (GetLstNaturesAffairesPossible, GetLstCodesActesProcePossible,
    /// TableRef\CODE_AFFAIRE.cs:89-157). Une base sans les colonnes de ces listes (un jeu ancien) ne les restreint pas, comme
    /// EcrivainInjonctionsDePayer.TypePermisAsync pour les types de decision.
    /// </summary>
    private sealed record Listes(bool NaturePlus, string NatureOui, string NatureNon, string NatureDefaut,
                                 bool ActePlus, string ActeOui, string ActeNon, string ActeDefaut, bool Restreint)
    {
        public Task<bool> NaturePermiseAsync(GesteEnCours geste, string nature, CancellationToken ct)
            => PermisAsync(geste, "SELECT COUNT(*) FROM v2.NATURE_AFFAIRE WHERE R_NATUREAFFA_VALEUR = @v", nature, NaturePlus, NatureOui, NatureNon, NatureDefaut, ct);

        public Task<bool> ActePermisAsync(GesteEnCours geste, string acte, CancellationToken ct)
            => PermisAsync(geste, "SELECT COUNT(*) FROM v2.CODE_ACTE_PROCE WHERE R_CODEACTEPR_VALEUR = @v", acte, ActePlus, ActeOui, ActeNon, ActeDefaut, ct);

        // Avec « plus » : toute la table, sous OUI et hors de NON ; sans : la seule valeur par defaut, qui doit exister dans la table.
        private async Task<bool> PermisAsync(GesteEnCours geste, string table, string valeur, bool plus, string oui, string non, string defaut,
                                             CancellationToken ct)
        {
            if (!await ExisteAsync(geste, table, valeur, ct)) return false;
            if (!Restreint) return true;
            if (!plus) return string.Equals(valeur, defaut, StringComparison.Ordinal);
            var possible = EcrivainInjonctionsDePayer.TypesDecision(oui);
            var impossible = EcrivainInjonctionsDePayer.TypesDecision(non);
            return (possible is null || possible.IsMatch(valeur)) && (impossible is null || !impossible.IsMatch(valeur));
        }
    }

    /// <summary>Le code affaire <paramref name="code"/> du type d'instance <paramref name="type"/> et ses listes ; null s'il n'est pas dans la
    /// liste de ComboCodeAffaire (OPE_CORRECT_INSTANCE.cs:29-30).</summary>
    private static async Task<Listes?> ListesAsync(GesteEnCours geste, string code, string type, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_AFFAIRE", ct);
        string[] listes = ["R_CODEAFFAIR_NATURE_AFF_PLUS", "R_CODEAFFAIR_NATURE_AFF_OUI", "R_CODEAFFAIR_NATURE_AFF_NON", "R_CODEAFFAIR_NATURE_AFF",
                           "R_CODEAFFAIR_CODE_ACTE_PRO_PLUS", "R_CODEAFFAIR_CODE_ACTE_PRO_OUI", "R_CODEAFFAIR_CODE_ACTE_PRO_NON", "R_CODEAFFAIR_CODE_ACTE_PRO"];
        var restreint = listes.All(colonnes.Contains);
        var choix = restreint ? ", " + string.Join(", ", listes) : "";
        await using var r = await geste.LireAsync($"SELECT R_CODEAFFAIR_VALEUR{choix} FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c AND R_CODEAFFAIR_TYPE_INSTANCE = @t",
            ct, new SqlParameter("@c", code), new SqlParameter("@t", type));
        if (!await r.ReadAsync(ct)) return null;
        if (!restreint) return new Listes(true, "", "", "", true, "", "", "", false);
        bool Case(string colonne) => r[colonne] is true;
        string Texte(string colonne) => FormeLigne.Texte(r, colonne);
        return new Listes(Case(listes[0]), Texte(listes[1]), Texte(listes[2]), Texte(listes[3]),
                          Case(listes[4]), Texte(listes[5]), Texte(listes[6]), Texte(listes[7]), true);
    }
}
