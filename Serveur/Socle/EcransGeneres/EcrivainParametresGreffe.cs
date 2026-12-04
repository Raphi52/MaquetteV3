using System.Globalization;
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
/// NON REPRIS (nommes) : les deux boutons de mise a jour des tarifs par le taux de base (« Mise à jour des nombres de taux de base par
///   article », « Mise à jour des tarifs articles », :1893-1925, qui reecrivent ARTICLE en masse) et le compte « TVA à décaisser » (:1868,
///   un fournisseur de la comptabilite) -- la comptabilite d'Expresso est le lot 23 ; les comptes comptables de la fenetre se lisent seulement.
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
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());
        if (aEcrire.Count == 0) return IssueGeste.Refuser("Rien à enregistrer : les paramètres du greffe gardent leurs valeurs.");

        var traces = new List<TraceGeste>();
        foreach (var (p, v, _) in aEcrire)
            if (await geste.ModifierParametreGreffeAsync(p.Colonne, v, ct) is { } ecrit) traces.Add(ecrit.Trace);
        return IssueGeste.Ecrit($"Paramètres du greffe enregistrés : {string.Join(", ", aEcrire.Select(a => $"{a.P.Libelle} = {(a.Texte.Length > 0 ? a.Texte : "vide")}"))}.",
            [onglet], [.. traces]);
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
