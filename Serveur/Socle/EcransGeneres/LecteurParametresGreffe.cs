using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Paramètres du greffe » (PROC_PARAM) : les parametres globaux de la facturation du greffe, une ligne par onglet de la fenetre de la V2,
/// sa fiche porte les parametres de l'onglet. Mode d'emploi : LecteurEcran.cs ; Enregistrer : EcrivainParametresGreffe.cs. Lot 15 du
/// plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : l'outil PARAM d'Expresso (PROCESSUS_ET_FONCTIONALITE de RIG_DEV : « Paramètres globaux » ; frmLeft.frm:604-607 ouvre
/// FrmGreffeParametre), Source\VB6\Exe\Rig\RIG_Factu_Expresso\FrmGreffeParametre.frm : Form_Load lit la ligne GREFFE_PARAMETRE du greffe,
/// cmdValider_Click (:1931-2345) la reecrit d'un seul « UPDATE GREFFE_PARAMETRE SET … ». La V3 tient cette ligne dans soc.ParametreGreffe
/// (une ligne par colonne, SOC-003 ; RepriseReglages.cs) : c'est elle que la facturation de la V3 relit deja (GRPAR_ROMPU,
/// GRPAR_USE_LC_TROP_PERCU : EcrivainDepotsBeneficiaires ; GRPAR_COMPTA_TRESO_USED : DemandeClotureeV2 ; GRPAR_COMPTE_CLT_DIVERS :
/// GuichetCommandesWeb ; GRPAR_TPG_NOM_GREFFIER : ValeursGreffe).
/// LES PARAMETRES : ceux que cmdValider_Click ecrit, chacun sous le controle de la V2 qui le saisit (case, montant, texte) et range dans
/// l'onglet de la fenetre ; un parametre absent de la base du greffe n'est pas montre. Les comptes comptables de la fenetre (emoluments,
/// TVA et debours par taux, banque de paiement de la TVA, payeur par defaut : listes du plan comptable et des tiers payeurs) se lisent
/// dans la section « Comptes » sans s'enregistrer ici -- la comptabilite d'Expresso est le lot 23 (decision du chef, 03/12/2026).
/// GROUPES : une ligne par onglet (son libelle) ; sa fiche est la fenetre entiere (toutes les sections), comme la V2. REGLE D'ETAT : un parametre que la V2 exige (rompus, taux de base, fonction du signataire)
/// vide -> AFaire « À renseigner », la ligne en rouge avec le message de la V2 ; sinon Validee « Enregistré ».
/// </summary>
internal sealed class LecteurParametresGreffe : IFicheEcran
{
    public string Procedure => "PROC_PARAM";

    /// <summary>La nature d'un parametre : le controle de saisie de la fenetre de la V2.</summary>
    internal enum Nature { Case, Montant, Texte, Lu }

    /// <summary>Un parametre de la fenetre : l'onglet (la section de la fiche), son libelle, sa colonne GREFFE_PARAMETRE, sa nature, et le
    /// message de la V2 s'il est exige (cmdValider_Click).</summary>
    internal sealed record Parametre(string Section, string Libelle, string Colonne, Nature Nature, string? Exige = null);

    internal const string Facturation = "Facturation", TauxBase = "Taux de base", Releves = "Relevés et publicité", LettresCheques = "Lettres-chèques",
        Tresor = "Trésor public", Rib = "RIB du Trésor", Comptabilite = "Comptabilité", Comptes = "Comptes";

    /// <summary>Les deux boutons de l'onglet « Taux de base » (cmdInitTxBase, cmdMAJTxBase, FrmGreffeParametre.frm:1887-1925) : des cases de la
    /// fiche, vides a la lecture ; cochees, Enregistrer joue la mise a jour en masse des articles (EcrivainParametresGreffe.cs). Lot 15 du
    /// plan-0b5d53ce, 4e reprise du controle final (04/12/2026).</summary>
    // fix-ok: mesure par le controle final du lot 15 (04/12/2026) -- EcrivainParametresGreffe.cs:21-23 nommait ces deux boutons « non repris » :
    // la fiche n'avait aucun champ pour les declencher, la mise a jour des tarifs par le taux de base etait impossible dans la V3.
    internal const string MajNombresTauxBase = "Mettre à jour les nombres de taux de base des articles", MajTarifs = "Mettre à jour les tarifs des articles";

    internal static readonly Parametre[] Parametres =
    [
        new(Facturation, "Rompus", "GRPAR_ROMPU", Nature.Montant, "Vous devez saisir un montant de rompus valide"),
        new(Facturation, "Adresse du greffe en pied de facture", "GRPAR_GREFFE_ADR_COMPLETE", Nature.Texte),
        new(Facturation, "Adresse principale du client", "GRPAR_ADRESSE_IS_PRINCIPALE", Nature.Case),
        new(Facturation, "Facturer les M au rôle", "GRPAR_FACTURER_M_AU_ROLE", Nature.Case),
        new(Facturation, "Montant de la demande de provision", "GRPAR_MONTANT_DMND_PROVISION", Nature.Montant),
        new(Facturation, "N° de TVA intracommunautaire", "GRPAR_NUM_TVA_INTRACOMM", Nature.Texte),
        new(TauxBase, "Utiliser le taux de base", "GRPAR_USE_TX_BASE", Nature.Case),
        new(TauxBase, "Taux de base", "GRPAR_TX_BASE", Nature.Montant, "Vous devez saisir un taux de base valide"),
        new(TauxBase, "Taux de base de transmission", "GRPAR_TX_BASE_FRAIS", Nature.Montant, "Vous devez saisir un taux de base de transmission valide"),
        new(Releves, "Relevé client en solde", "GRPAR_RELEVE_CLT_IS_SOLDE", Nature.Case),
        new(Releves, "Commentaire des clients en compte", "GRPAR_COMMENTAIRE_COMPTE", Nature.Case),
        new(Releves, "Commentaire des clients divers", "GRPAR_COMMENTAIRE_DIVERS", Nature.Case),
        new(Releves, "Commentaire des comptes PC", "GRPAR_COMMENTAIRE_COMPTE_PC", Nature.Case),
        new(Releves, "Éditer la facture d'un compte PC", "GRPAR_EDIT_FACT_COMPTE_PC", Nature.Case),
        new(Releves, "Publicité des clients en compte, ligne 1", "GRPAR_PUB_COMPTE_LIGNE1", Nature.Texte),
        new(Releves, "Publicité des clients en compte, ligne 2", "GRPAR_PUB_COMPTE_LIGNE2", Nature.Texte),
        new(Releves, "Publicité des clients divers, ligne 1", "GRPAR_PUB_DIVERS_LIGNE1", Nature.Texte),
        new(Releves, "Publicité des clients divers, ligne 2", "GRPAR_PUB_DIVERS_LIGNE2", Nature.Texte),
        new(LettresCheques, "Duplicata des lettres-chèques", "GRPAR_DUPLICATA_LETTRE_CHEQUE", Nature.Case),
        new(LettresCheques, "Lettre-chèque des trop-perçus", "GRPAR_USE_LC_TROP_PERCU", Nature.Case),
        new(LettresCheques, "Lettre-chèque si paiement de la TVA", "GRPAR_LC_SI_PAIE_TVA", Nature.Case),
        new(Tresor, "Fonction du signataire de l'ordonnance", "GRPAR_TPG_FONCTION_SIGNATAIRE_ORDONNANCE", Nature.Texte,
            "Vous devez saisir la fonction du signataire de l'ordonnace au TPG !"),
        new(Tresor, "Nom du signataire de l'ordonnance", "GRPAR_TPG_NOM_SIGNATAIRE_ORDONNANCE", Nature.Texte),
        new(Tresor, "Nom du greffier", "GRPAR_TPG_NOM_GREFFIER", Nature.Texte),
        new(Tresor, "Signature du juge-commissaire", "GRPAR_TPG_USE_SIGNATURE_JC", Nature.Case),
        new(Tresor, "Générer les ordonnances au Trésor", "GRPAR_GENERATION_OP_TPG", Nature.Case),
        new(Tresor, "Gestion simplifiée des tiers payeurs", "GRPAR_GESTION_TP_SIMPLIFIE", Nature.Case),
        new(Rib, "Domiciliation bancaire", "GRPAR_TPG_DOMICILIATION_BANCAIRE", Nature.Texte),
        new(Rib, "Titulaire du compte", "GRPAR_TPG_TITULAIRE_BANCAIRE", Nature.Texte),
        new(Rib, "Adresse bancaire", "GRPAR_TPG_ADRESSE_BANCAIRE", Nature.Texte),
        new(Rib, "Code banque", "GRPAR_TPG_CODE_BANQUE", Nature.Texte),
        new(Rib, "Code guichet", "GRPAR_TPG_CODE_GUICHET", Nature.Texte),
        new(Rib, "N° de compte", "GRPAR_TPG_NUM_COMPT", Nature.Texte),
        new(Rib, "Clé RIB", "GRPAR_TPG_CLE_RIB", Nature.Texte),
        new(Comptabilite, "Centralisation des comptes avocats", "GRPAR_CENTRALISATION", Nature.Case),
        new(Comptabilite, "Compte de centralisation avocat", "GRPAR_CENTRALISATION_COMPTE", Nature.Texte),
        new(Comptabilite, "Trésorerie tenue dans Expresso", "GRPAR_COMPTA_TRESO_USED", Nature.Case),
        new(Comptabilite, "Blocage automatique des écritures", "GRPAR_COMPTA_BLOCAGE_AUTO", Nature.Case),
        new(Comptabilite, "Lieu de contestation des créances", "GRPAR_LIEU_CONTEST_CREANCE", Nature.Texte),
        new(Comptes, "Type de comptabilité", "GRPAR_COMPTA_TYPE_COMPTA", Nature.Lu),
        new(Comptes, "Mode de comptabilisation", "GRPAR_MODE_COMPTABILISATION", Nature.Lu),
        new(Comptes, "Compte collectif client", "GRPAR_COMPTE_COLLECTIF_CLT", Nature.Lu),
        new(Comptes, "Journal des écritures automatiques de TVA", "GRPAR_COMPTA_JOURNAL_ECRITURE_AUTO_TVA", Nature.Lu),
        new(Comptes, "Compte de TVA en attente", "GRPAR_COMPTA_TVA_ATTENTE", Nature.Lu),
        new(Comptes, "Compte des émoluments à 20 %", "GRPAR_COMPTA_EMOL_HT_20", Nature.Lu),
        new(Comptes, "Compte de TVA à 20 %", "GRPAR_COMPTA_TVA_20", Nature.Lu),
        new(Comptes, "Compte des débours BODACC", "GRPAR_COMPTA_DEB_BODACC", Nature.Lu),
        new(Comptes, "Compte des débours INPI", "GRPAR_COMPTA_DEB_INPI", Nature.Lu),
        new(Comptes, "Compte des autres débours", "GRPAR_COMPTA_DEB_AUTRE_EXO", Nature.Lu),
        new(Comptes, "Payeur par défaut", "GRPAR_ID_PAYEUR_DEFAUT", Nature.Lu),
    ];

    internal static readonly string[] Onglets = [Facturation, TauxBase, Releves, LettresCheques, Tresor, Rib, Comptabilite, Comptes];

    /// <summary>La valeur d'un parametre telle que la fiche la montre : une case « oui » / « », un montant en nombre invariant, un texte.</summary>
    internal static string Texte(Nature nature, object? valeur) => valeur switch
    {
        null or DBNull => "",
        bool b => b ? "oui" : "",
        _ when nature == Nature.Case => Convert.ToInt32(valeur, CultureInfo.InvariantCulture) != 0 ? "oui" : "",
        decimal or double or float when nature == Nature.Montant => Convert.ToDecimal(valeur, CultureInfo.InvariantCulture).ToString("0.00##", CultureInfo.InvariantCulture),
        _ => Convert.ToString(valeur, CultureInfo.InvariantCulture)?.Trim() ?? "",
    };

    /// <summary>Les valeurs des parametres presents dans la base du greffe, par colonne.</summary>
    internal static async Task<Dictionary<string, (object? Valeur, string Type)>> ValeursAsync(SqlConnection baseGreffe, SqlTransaction? tx, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, (object?, string)>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand("SELECT Colonne, Valeur, TypeV2 FROM soc.ParametreGreffe", baseGreffe, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) valeurs[r.GetString(0)] = (r.IsDBNull(1) ? null : r.GetValue(1), r.GetString(2));
        return valeurs;
    }

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var valeurs = await ValeursAsync(baseGreffe, null, ct);
        var lignes = new List<LigneLue>();
        foreach (var onglet in Onglets)
        {
            var presents = Parametres.Where(p => p.Section == onglet && valeurs.ContainsKey(p.Colonne)).ToArray();
            if (presents.Length == 0) continue;
            var manques = presents.Where(p => p.Exige is not null && Texte(p.Nature, valeurs[p.Colonne].Valeur).Length == 0).ToArray();
            var renseignes = presents.Count(p => Texte(p.Nature, valeurs[p.Colonne].Valeur).Length > 0);
            var precisions = FormeLigne.Joindre($"{presents.Length} paramètre{(presents.Length > 1 ? "s" : "")}", $"{renseignes} renseigné{(renseignes > 1 ? "s" : "")}",
                onglet == Comptes ? "lus seulement (comptabilité Expresso)" : "", manques.Length > 0 ? "à renseigner" : "");
            lignes.Add(new LigneLue(onglet, precisions, onglet, manques.Length > 0 ? "AFaire" : "Validee", [])
            {
                Id = onglet,
                Erreur = manques.Length > 0 ? manques[0].Exige : null,
            });
        }
        return new LignesLues(lignes.Take(plafond).ToArray(), lignes.Count);
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        // La fenetre de la V2 est UNE fiche : chaque ligne (un onglet) l'ouvre en entier, toutes ses sections lues, comme FrmGreffeParametre.
        if (!Onglets.Contains(id)) return null;
        var valeurs = await ValeursAsync(baseGreffe, null, ct);
        var sections = Onglets
            .Select(o => new SectionFiche(o, Parametres.Where(p => p.Section == o && valeurs.ContainsKey(p.Colonne))
                .Select(p => new ChampFiche(p.Libelle, Texte(p.Nature, valeurs[p.Colonne].Valeur)) { Modifiable = p.Nature != Nature.Lu })
                .Concat(o == TauxBase && valeurs.ContainsKey("GRPAR_TX_BASE")
                    ? [new ChampFiche(MajNombresTauxBase, "") { Modifiable = true }, new ChampFiche(MajTarifs, "") { Modifiable = true }] : Array.Empty<ChampFiche>())
                .ToArray()))
            .Where(s => s.Champs.Length > 0).ToArray();
        return sections.Any(s => s.Titre == id) ? new FicheEcran(Procedure, id, id, sections) : null;
    }
}
