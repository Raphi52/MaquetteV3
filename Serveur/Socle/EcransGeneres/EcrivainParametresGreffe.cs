using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurParametresGreffe;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Paramètres du greffe » (PROC_PARAM) : ENREGISTRER les parametres du greffe, depuis la fiche (la fenetre entiere, ouverte par un onglet). Mode d'emploi : EcrivainEcran.cs ; les
/// lignes et la fiche : LecteurParametresGreffe.cs. Lot 15 du plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : Source\VB6\Exe\Rig\RIG_Factu_Expresso\FrmGreffeParametre.frm, cmdValider_Click (:1931-2345). Les controles, au mot
/// pres, EN ROUGE sur leur champ, tous joues avant de refuser (la V2 s'arrete au premier) :
///   « Vous devez saisir un montant de rompus valide » (txtRompu vide ou non numerique) ; « Vous devez saisir un taux de base valide »,
///   « Vous devez saisir un taux de base de transmission valide » ; « Vous devez saisir un compte de centralisation avocat valide » (la
///   centralisation cochee, le compte vide ou non numerique) ; « Vous devez saisir la fonction du signataire de l'ordonnace au TPG ! » ;
///   « Le code banque, le code guichet, le N° compte, la clé RIB doivent sont indissociable (tous vides ou tous remplis) ». Un montant se
///   saisit en chiffres (IsNumeric), une case vaut 1 ou 0 (« GRPAR_… = 1 »).
/// ECRITURE : la V2 reecrit toute la ligne GREFFE_PARAMETRE ; la V3 controle toute la fenetre et ecrit les seuls parametres CHANGES, chacun par
///   GesteEnCours.ModifierParametreGreffeAsync (soc.ParametreGreffe, auteur et date ; une ligne du journal par parametre), converti au type
///   de sa colonne (TypeV2 : bit, money, numeric, varchar...).
/// LA MISE A JOUR DES TARIFS (les deux boutons de l'onglet, lot 15, 4e reprise du controle final, 04/12/2026) : cochees, les cases
///   « Mettre à jour les nombres de taux de base des articles » (cmdInitTxBase_Click, :1887-1907 : « update article set artcl_nb_tx_base =
///   round(artcl_prix_uht / <taux de base>, 2) WHERE artcl_statut = 'A' and artcl_type_article = 'PR' ») et « Mettre à jour les tarifs des
///   articles » (cmdMAJTxBase_Click, :1909-1925 : « update article set artcl_prix_uht = round((<taux de base> * artcl_nb_tx_base) +
///   (<taux de transmission> * artcl_nb_tx_base_frais), 2) WHERE … and artcl_nb_tx_base is not null and artcl_nb_tx_base_frais is not null »)
///   reecrivent les articles EN MASSE, apres les parametres et avec les taux retenus de la fenetre, comme la V2 avec ceux qu'elle affiche
///   (la confirmation « Confirmez-vous ? » de la V2 est la case cochee). Les deux cochees : les nombres d'abord, puis les tarifs. Controles,
///   en rouge : « Utiliser le taux de base » coche (les boutons n'existent qu'avec lui, chkUseTxBase_Click :1874-1882) ; un taux de base
///   non nul (la division). Le message dit le nombre de lignes d'articles mises a jour, au mot de la V2.
/// NON REPRIS (nomme) : le compte « TVA à décaisser » (:1860-1872, un fournisseur de la comptabilite) -- la comptabilite d'Expresso est le
///   lot 23 ; les comptes comptables de la fenetre se lisent seulement.
/// TRACE : famille « reglage », « a modifie », une ligne par parametre change.
/// </summary>
internal sealed class EcrivainParametresGreffe : IEcrivainEcran
{
    public string Procedure => "PROC_PARAM";
    public string Ecran => "Paramètres du greffe";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    internal const string RibIndissociable = "Le code banque, le code guichet, le N° compte, la clé RIB doivent sont indissociable (tous vides ou tous remplis)";
    internal const string CentralisationInvalide = "Vous devez saisir un compte de centralisation avocat valide";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var onglet = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (!Onglets.Contains(onglet)) return IssueGeste.Refuser($"Onglet inconnu des paramètres du greffe : « {onglet} ».");
        var valeurs = await ValeursAsync(geste.Base, geste.Transaction, ct);
        // La fenetre entiere, comme cmdValider_Click : tous les parametres presents, chacun sous sa section (« Section › Libelle »).
        var parametres = Parametres.Where(p => valeurs.ContainsKey(p.Colonne)).ToArray();

        // La valeur retenue de chaque parametre : la saisie, sinon celle de la base (la V2 relit toute la fenetre).
        string Retenue(Parametre p) => geste.Valeur(p.Section, p.Libelle)?.Trim() ?? Texte(p.Nature, valeurs[p.Colonne].Valeur);
        var erreurs = new List<ChampEnErreur>();
        var aEcrire = new List<(Parametre P, object? Valeur, string Texte)>();
        foreach (var p in parametres)
        {
            if (geste.Valeur(p.Section, p.Libelle) is not { } saisie) continue;
            if (p.Nature == Nature.Lu) { erreurs.Add(IssueGeste.Champ(p.Section, p.Libelle, $"{p.Libelle} se règle dans la comptabilité d'Expresso, pas ici : il est lu seulement.")); continue; }
            var texte = saisie.Trim();
            if (texte == Texte(p.Nature, valeurs[p.Colonne].Valeur)) continue;
            switch (Convertir(p, texte))
            {
                case (_, { } refus): erreurs.Add(IssueGeste.Champ(p.Section, p.Libelle, refus)); break;
                case (var v, null): aEcrire.Add((p, v, texte)); break;
            }
        }
        // Les controles de cmdValider_Click, sur les valeurs retenues de la fenetre.
        foreach (var p in parametres.Where(p => p.Exige is not null))
        {
            var v = Retenue(p);
            if (v.Length == 0 || (p.Nature == Nature.Montant && CriteresConsultation.Montant(v) is null))
                if (!erreurs.Any(e => e.Champ == GesteEcran.Cle(p.Section, p.Libelle))) erreurs.Add(IssueGeste.Champ(p.Section, p.Libelle, p.Exige!));
        }
        if (parametres.FirstOrDefault(p => p.Colonne == "GRPAR_CENTRALISATION") is { } centralisation
            && Retenue(centralisation) == "oui" && parametres.FirstOrDefault(p => p.Colonne == "GRPAR_CENTRALISATION_COMPTE") is { } compte
            && (Retenue(compte) is var c && (c.Length == 0 || !c.All(char.IsAsciiDigit))))
            erreurs.Add(IssueGeste.Champ(compte.Section, compte.Libelle, CentralisationInvalide));
        {
            var rib = parametres.Where(p => p.Colonne is "GRPAR_TPG_CODE_BANQUE" or "GRPAR_TPG_CODE_GUICHET" or "GRPAR_TPG_NUM_COMPT" or "GRPAR_TPG_CLE_RIB").ToArray();
            var remplis = rib.Where(p => Retenue(p).Length > 0).ToArray();
            if (remplis.Length > 0 && remplis.Length < rib.Length)
                foreach (var p in rib.Except(remplis)) erreurs.Add(IssueGeste.Champ(p.Section, p.Libelle, RibIndissociable));
        }
        // Les deux boutons de mise a jour des tarifs (cmdInitTxBase, cmdMAJTxBase), sur les taux retenus de la fenetre.
        var majNombres = Action(geste, MajNombresTauxBase, erreurs);
        var majTarifs = Action(geste, MajTarifs, erreurs);
        decimal tauxBase = 0, tauxTransmission = 0;
        if (majNombres || majTarifs)
        {
            var usage = parametres.FirstOrDefault(p => p.Colonne == "GRPAR_USE_TX_BASE");
            var taux = parametres.FirstOrDefault(p => p.Colonne == "GRPAR_TX_BASE");
            var transmission = parametres.FirstOrDefault(p => p.Colonne == "GRPAR_TX_BASE_FRAIS");
            if (usage is null || Retenue(usage) != "oui")
                foreach (var libelle in new[] { MajNombresTauxBase, MajTarifs }.Where(l => l == MajNombresTauxBase ? majNombres : majTarifs))
                    erreurs.Add(IssueGeste.Champ(TauxBase, libelle, "Cochez « Utiliser le taux de base » : RIG v2 n'offre la mise à jour des tarifs qu'avec le taux de base (chkUseTxBase_Click)."));
            if (taux is not null && CriteresConsultation.Montant(Retenue(taux)) is { } t) tauxBase = t;
            if (transmission is not null && CriteresConsultation.Montant(Retenue(transmission)) is { } tt) tauxTransmission = tt;
            if (taux is not null && tauxBase == 0 && !erreurs.Any(e => e.Champ == GesteEcran.Cle(taux.Section, taux.Libelle)))
                erreurs.Add(IssueGeste.Champ(taux.Section, taux.Libelle, taux.Exige!));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());
        if (aEcrire.Count == 0 && !majNombres && !majTarifs) return IssueGeste.Refuser("Rien à enregistrer : les paramètres du greffe gardent leurs valeurs.");

        var traces = new List<TraceGeste>();
        foreach (var (p, v, _) in aEcrire)
            if (await geste.ModifierParametreGreffeAsync(p.Colonne, v, ct) is { } ecrit) traces.Add(ecrit.Trace);
        var phrases = new List<string>();
        if (aEcrire.Count > 0)
            phrases.Add($"Paramètres du greffe enregistrés : {string.Join(", ", aEcrire.Select(a => $"{a.P.Libelle} = {(a.Texte.Length > 0 ? a.Texte : "vide")}"))}.");
        if (majNombres)
        {
            var n = await geste.EcrireAsync("UPDATE v2.ARTICLE SET ARTCL_NB_TX_BASE = ROUND(ARTCL_PRIX_UHT / @tx, 2) WHERE ARTCL_STATUT = 'A' AND ARTCL_TYPE_ARTICLE = 'PR'", ct,
                new SqlParameter("@tx", tauxBase));
            phrases.Add(n > 0 ? $"Mise à jour des nombres de taux de base effectuée : {n} lignes d'articles ont été mises à jour."
                              : "Mise à jour des nombres de taux de base effectuée : aucune ligne d'article n'a été mise à jour.");
            traces.Add(new TraceGeste("reglage", "les nombres de taux de base des articles", onglet, "a modifie", null,
                new { TauxBase = tauxBase.ToString("0.00##", CultureInfo.InvariantCulture), Articles = n }));
        }
        if (majTarifs)
        {
            var n = await geste.EcrireAsync("""
                UPDATE v2.ARTICLE SET ARTCL_PRIX_UHT = ROUND((@tx * ARTCL_NB_TX_BASE) + (@txf * ARTCL_NB_TX_BASE_FRAIS), 2)
                WHERE ARTCL_STATUT = 'A' AND ARTCL_TYPE_ARTICLE = 'PR' AND ARTCL_NB_TX_BASE IS NOT NULL AND ARTCL_NB_TX_BASE_FRAIS IS NOT NULL
                """, ct, new SqlParameter("@tx", tauxBase), new SqlParameter("@txf", tauxTransmission));
            phrases.Add(n > 0 ? $"Mise à jour des tarifs effectuée : {n} lignes d'articles ont été mises à jour."
                              : "Mise à jour des tarifs effectuée : aucune ligne d'article n'a été mise à jour. Veuillez vérifier que les nombres de taux de base ont bien été définis pour les articles à mettre à jour.");
            traces.Add(new TraceGeste("reglage", "les tarifs des articles", onglet, "a modifie", null,
                new { TauxBase = tauxBase.ToString("0.00##", CultureInfo.InvariantCulture), TauxTransmission = tauxTransmission.ToString("0.00##", CultureInfo.InvariantCulture), Articles = n }));
        }
        return IssueGeste.Ecrit(string.Join(" ", phrases), [onglet], [.. traces]);
    }

    // fix-ok: mesure par le controle final du lot 15 (04/12/2026) -- l'en-tete (:21-23) nommait « non repris » les deux boutons de mise a jour
    // des tarifs (FrmGreffeParametre.frm:1887-1925) : aucun geste de la V3 ne recalculait ARTCL_NB_TX_BASE ni ARTCL_PRIX_UHT par le taux de base.
    /// <summary>Une case d'action de l'onglet « Taux de base » : cochee (« oui ») ou non ; une autre saisie est refusee en rouge.</summary>
    private static bool Action(GesteEnCours geste, string libelle, List<ChampEnErreur> erreurs)
    {
        if (geste.Valeur(TauxBase, libelle) is not { } saisie || saisie.Trim().Length == 0) return false;
        if (CriteresConsultation.OuiNon(saisie) is { } coche) return coche;
        erreurs.Add(IssueGeste.Champ(TauxBase, libelle, $"« {libelle} » est une case : « oui » ou vide, pas « {saisie.Trim()} »."));
        return false;
    }

    /// <summary>La longueur des colonnes texte de GREFFE_PARAMETRE (INFORMATION_SCHEMA de RIG_DEV, lu le 04/12/2026).</summary>
    private static readonly Dictionary<string, int> Longueurs = new(StringComparer.Ordinal)
    {
        ["GRPAR_GREFFE_ADR_COMPLETE"] = 512, ["GRPAR_NUM_TVA_INTRACOMM"] = 25, ["GRPAR_PUB_COMPTE_LIGNE1"] = 100, ["GRPAR_PUB_COMPTE_LIGNE2"] = 100,
        ["GRPAR_PUB_DIVERS_LIGNE1"] = 100, ["GRPAR_PUB_DIVERS_LIGNE2"] = 100, ["GRPAR_TPG_FONCTION_SIGNATAIRE_ORDONNANCE"] = 50,
        ["GRPAR_TPG_NOM_SIGNATAIRE_ORDONNANCE"] = 100, ["GRPAR_TPG_NOM_GREFFIER"] = 100, ["GRPAR_TPG_DOMICILIATION_BANCAIRE"] = 100,
        ["GRPAR_TPG_TITULAIRE_BANCAIRE"] = 100, ["GRPAR_TPG_ADRESSE_BANCAIRE"] = 200, ["GRPAR_TPG_CODE_BANQUE"] = 10, ["GRPAR_TPG_CODE_GUICHET"] = 10,
        ["GRPAR_TPG_NUM_COMPT"] = 12, ["GRPAR_TPG_CLE_RIB"] = 10, ["GRPAR_CENTRALISATION_COMPTE"] = 8, ["GRPAR_LIEU_CONTEST_CREANCE"] = 255,
    };

    /// <summary>La saisie convertie (une case, un montant -- IsNumeric de la V2 --, un texte borne a sa colonne), ou le refus ; le socle la pose
    /// au type de sa colonne V2 (TypeV2).</summary>
    private static (object? Valeur, string? Refus) Convertir(Parametre p, string texte)
    {
        switch (p.Nature)
        {
            case Nature.Case:
                return CriteresConsultation.OuiNon(texte.Length == 0 ? "non" : texte) is { } coche
                    ? (coche, null)
                    : (null, $"{p.Libelle} est une case : « oui » ou vide (RIG v2 écrit 1 ou 0), pas « {texte} ».");
            case Nature.Montant:
                if (texte.Length == 0) return (null, null);
                if (CriteresConsultation.Montant(texte) is not { } m) return (null, $"{p.Libelle} se saisit en chiffres (RIG v2 : IsNumeric) : « {texte} ».");
                return (m, null); // le socle le pose au type de sa colonne (ModifierParametreGreffeAsync)
            default:
                return Longueurs.TryGetValue(p.Colonne, out var max) && texte.Length > max
                    ? (null, $"{p.Libelle} a {max} caractères au plus (colonne {p.Colonne} de RIG v2) : la saisie en a {texte.Length}.")
                    : (texte, null);
        }
    }
}
