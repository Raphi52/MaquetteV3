using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES GESTES DES LETTRES-CHÈQUES DE L'EXPRESSO (lot 22 du plan-0b5d53ce, « Expresso 3/6 », 09/12/2026). Descripteurs :
// Pont/EcransGeneres/ExpressoEncaissements.cs ; lignes : LecteurLettresCheques.cs. Mode d'emploi : EcrivainEcran.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso, frmLCGroupees.frm, et les
// écritures des objets ENCAISSEMENT et VENTILATION (Source\VB6\Bin Client Serveur Local\RIG_CliSerL_FactMet\ENCAISSEMENT.cls, Insertion
// :518-578 ; VENTILATION.cls, Insertion :115-190).
// « Lettres-chèques groupées » (PROC_LCGROUPEES) -- UNE lettre-chèque (ou UN virement) pour toutes les affaires cochées :
//   - LES CONTRÔLES (cmdImprimer_Click :1475-1541) : au moins une affaire cochée (« Aucune affaire n'est sélectionnée dans la liste. »), un
//     total à rembourser positif (« Le total à rembourser des affaires sélectionnées est négatif. »), le greffe qui utilise les
//     lettres-chèques de trop-perçu (GRPAR_USE_LC_TROP_PERCU, Form_Activate :1797-1806) et une banque de remboursement : une banque
//     BANQU_POUR_LC = 1 d'un mode de type RBT (la liste « CODE - NOM (MODE) », :1824-1834 ; aucune : « Aucune banque de remboursement n'a
//     été spécifiée. Vous ne pouvez pas éditer de lettres chèques. », :1837-1840). Le numéro de la lettre-chèque : le compteur de la banque
//     (BANQU_LC_COMPTEUR, :1503), que l'agent peut changer (frmLettresChequesInit.frm, des chiffres seuls : txtNumCheque_KeyPress
//     :180-183). La V3 relit chaque ligne cochée dans la transaction (CalculerAffairesRemb et TraiterAffaire, LecteurLettresCheques.cs) : une
//     affaire qui n'est plus terminée, ou plus en trop-perçu, est refusée en rouge et ne part pas.
//   - L'ÉCRITURE (Solde_Factures :1665-1752, appelé par VerifImpression :1611-1649 quand l'impression s'est bien passée, et directement pour
//     le virement :1514-1525) : UN ENCAISSEMENT -- date du jour (sans heure, Format(Now, "DD-MM-YYYY")), banque = nom de la banque, payeur
//     = l'intitulé du greffe (g_Greffe_Intitule : R_CODEGREFFE_NOM, sinon R_CODEGREFFE_NOM_GREFFE, ModGeneral.bas:606-624), l'utilisateur,
//     l'arrivée d'une demande de la première affaire cochée (sinon la première arrivée), montant = MOINS le total, numéro de titre = le
//     numéro de la lettre-chèque (rien pour un virement), le mode de la banque choisie (recup_mode_paiement :1754-1768, « RBT » par défaut)
//     -- puis UNE VENTILATION par affaire (moins son trop-perçu, l'affaire, le client divers, date du jour). Le compteur de la banque passe
//     au numéro suivant (UPDATE BANQUE SET BANQU_LC_COMPTEUR, :1745-1747), pour la lettre-chèque seulement.
//   - LES ÉDITIONS (EditLettreChq :1170-1461) : la lettre-chèque, état « <modèle de la banque>_TropPercu.rpt » (BANQU_LC_MODELE), et son
//     duplicata « Expresso_CHEQUE_TROPPERCUD.rpt » si le greffe le veut (GRPAR_DUPLICATA_LETTRE_CHEQUE, :1630-1645), posés dans la file des
//     éditions (EditionsEtatsV2.PoserAsync) ; « Liste des remboursements » (EditListeRemb :1007-1168) pose « Expresso_TropPercu.rpt » («
//     Liste des trop perçus »), sans écriture.
//   Écarts nommés : l'état de RIG v2 n'a pas de titre (LancerEditionCrystal « ») ; dans la file des éditions de la V3, la lettre porte
//   « Lettre-chèque n° N » (et « (duplicata) »), pour que l'agent la reconnaisse. RIG v2 imprime la lettre-chèque PUIS demande si l'impression s'est bien passée avant d'écrire (VerifImpression) ; la
//   V3 écrit et pose l'édition dans la file : une lettre-chèque mal imprimée s'enregistre dans « Chèques émis perdus » (frmEncRemisRates,
//   frmNewEncRates). Le titre de la liste des trop-perçus ne cite pas la période (une File n'envoie que ses lignes cochées).
// NF525 : l'encaissement de remboursement entre dans la file FILE_TRAITEMENT, comme le pose le déclencheur trg_AfterInsertEncaissement de
// RIG v2 (SignatureNf525V2.cs).
// ============================================================

/// <summary>« Lettres-chèques groupées » (PROC_LCGROUPEES) : la lettre-chèque, le virement, la liste des remboursements (voir l'en-tête).</summary>
internal sealed class EcrivainLettresChequesGroupees : IEcrivainEcran
{
    public string Procedure => "PROC_LCGROUPEES";
    public string Ecran => "Lettres-chèques groupées";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string LettreCheque = "Lettre-chèque", Virement = "Virement", Liste = "Liste des remboursements";
    internal const string ParamBanque = "Banque de remboursement", ParamNumero = "N° de la lettre-chèque";
    internal const string Processus = "LCGROUPEES";

    /// <summary>Une banque de remboursement de la liste de RIG v2 : la banque et un mode de type RBT.</summary>
    internal sealed record BanqueRemboursement(int Id, string Code, string Nom, string Mode, int? Compteur, string? Modele)
    {
        public string Libelle => $"{Code} - {Nom} ({Mode})";
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (LettreCheque or Virement or Liste))
            return IssueGeste.Refuser($"Geste « {nom} » inconnu des lettres-chèques groupées : {LettreCheque}, {Virement} ou {Liste}.");
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Aucune affaire n'est sélectionnée dans la liste.");
        var cochees = new List<(int Affaire, int Client, string Id)>();
        foreach (var id in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
        {
            var parts = id.Split(':');
            if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var a)
                || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var c))
                return IssueGeste.Refuser(IssueGeste.Ligne(id, "Cette ligne ne se lit pas : relisez la liste."));
            cochees.Add((a, c, id));
        }
        // Le greffe qui n'utilise pas les lettres-chèques de trop-perçu (Form_Activate :1797-1806).
        if (await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_USE_LC_TROP_PERCU", ct) is { } usage && !Convert.ToBoolean(usage, CultureInfo.InvariantCulture))
            return IssueGeste.Refuser("Votre greffe est configuré pour ne pas utiliser les lettres chèques de trop perçu (cf les paramètres globaux)");

        // Un seul client divers par liste (CmdCharger_Click) : celui de la première ligne cochée.
        var client = cochees[0].Client;
        string? abrege;
        await using (var r = await geste.LireAsync("SELECT Abrege FROM rec.Client WHERE Id = @c AND Type = 'D'", ct, new SqlParameter("@c", client)))
            abrege = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
        var erreurs = new List<ChampEnErreur>();
        if (abrege is null) return IssueGeste.Refuser(IssueGeste.Ligne(cochees[0].Id, "Le type de client selectionné est incorrect."));
        foreach (var autre in cochees.Where(x => x.Client != client))
            erreurs.Add(IssueGeste.Ligne(autre.Id, "Une lettre-chèque groupée rembourse un seul client divers : cette affaire est à un autre client."));
        var lues = await LecteurLettresChequesGroupees.AffairesAsync(geste.Base, geste.Transaction, abrege, null, null, 0.01m,
            LecteurLettresChequesGroupees.Services, [.. cochees.Where(x => x.Client == client).Select(x => x.Affaire)], ct);
        var retenues = new List<LecteurLettresChequesGroupees.AffaireARembourser>();
        foreach (var (affaire, c, id) in cochees.Where(x => x.Client == client))
        {
            if (lues.FirstOrDefault(l => l.Affaire == affaire && l.Client == c) is { } l) retenues.Add(l);
            else erreurs.Add(IssueGeste.Ligne(id, $"L'affaire n° {affaire} n'a plus de trop-perçu à rembourser à ce client (affaire en cours, ou soldée) : relisez la liste."));
        }
        if (retenues.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucune affaire cochée n'est à rembourser.", erreurs);
        var total = retenues.Sum(l => l.ARembourser);
        if (total < 0m) return IssueGeste.Refuser("Le total à rembourser des affaires sélectionnées est négatif.");

        if (nom == Liste) return await ListeAsync(geste, retenues, erreurs, ct);

        // La banque de remboursement et le numéro de la lettre-chèque : tous les contrôles de champ avant la première écriture.
        var banques = await BanquesAsync(geste, ct);
        if (banques.Count == 0)
            return IssueGeste.Refuser("Aucune banque de remboursement n'a été spécifiée. Vous ne pouvez pas éditer de lettres chèques.");
        var champErreurs = new List<ChampEnErreur>();
        var banque = Choisir(banques, Valeur(geste, ParamBanque));
        if (banque is null)
            champErreurs.Add(new ChampEnErreur(ParamBanque,
                $"« {Valeur(geste, ParamBanque)} » n'est pas une banque de remboursement : {string.Join(", ", banques.Select(b => b.Libelle))}."));
        long? numero = null;
        if (nom == LettreCheque && banque is not null)
        {
            var saisi = Valeur(geste, ParamNumero);
            if (saisi.Length == 0) numero = banque.Compteur ?? 1;
            else if (saisi.All(char.IsAsciiDigit) && saisi.Length <= 9) numero = long.Parse(saisi, CultureInfo.InvariantCulture);
            else champErreurs.Add(new ChampEnErreur(ParamNumero, "Le numéro de la lettre-chèque ne se saisit qu'en chiffres."));
        }
        if (champErreurs.Count > 0) return IssueGeste.Refuser(champErreurs[0].Message, champErreurs);

        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var arrivee = await ArriveeAsync(geste, retenues[0].Affaire, ct);
        var payeur = await IntituleGreffeAsync(geste, ct);
        var jour = geste.Maintenant.Date;
        var idEncaissement = await geste.InsererAsync("v2.ENCAISSEMENT", "ENCMT_ID_ENCMT", new Dictionary<string, object?>
        {
            ["ENCMT_ID_ARRV"] = arrivee is 0 ? null : arrivee, ["ENCMT_MONTANT"] = -total, ["ENCMT_DATE_ENCAISSEMENT"] = jour,
            ["ENCMT_COMPTE_BANCAIRE_REMIS"] = null, ["ENCMT_NUMERO_TITRE"] = numero?.ToString(CultureInfo.InvariantCulture),
            ["ENCMT_DESIGNATION_BANQUE"] = EncaissementsExpresso.Couper(banque!.Nom.Trim(), 99), ["ENCMT_DESIGNATION_PAYEUR"] = EncaissementsExpresso.Couper(payeur, 99),
            ["ENCMT_ID_UTLST"] = utilisateur, ["ENCMT_MODE_PAIEMENT"] = banque.Mode, ["ENCMT_ORIGINE"] = null, ["ENCMT_DATE_TVA"] = null, ["ENCMT_REMIS"] = null,
            ["ENCMT_ID_BANQU"] = null, ["ENCMT_COMMENTAIRE"] = null, ["ENCMT_RECU_ID_ADRBS"] = null, ["ENCMT_GUID"] = null,
        }, ct);
        await SignatureNf525V2.NouvelEncaissementAsync(geste, idEncaissement, ct);
        foreach (var l in retenues)
            await geste.InsererAsync("v2.VENTILATION", "VENTI_ID_VENTI", new Dictionary<string, object?>
            {
                ["VENTI_ID_PYEUR"] = null, ["VENTI_ID_ENCMT"] = idEncaissement, ["VENTI_ID_AFFRE"] = l.Affaire, ["VENTI_ID_CLIEN"] = l.Client,
                ["VENTI_MONTANT"] = -l.ARembourser, ["VENTI_DATE_DEMANDE_TPG"] = null, ["VENTI_DATE_VENTILATION"] = jour,
            }, ct);
        var cle = idEncaissement.ToString(CultureInfo.InvariantCulture);
        var traces = new List<TraceGeste>
        {
            new("encaissement", $"l'encaissement n° {cle}", cle, "a cree", null,
                new { Montant = -total, Mode = banque.Mode, Banque = banque.Code, Titre = numero, Affaires = retenues.Select(l => l.Affaire).ToArray(), Geste = nom }),
        };
        var editions = new List<EditionGeste>();
        var duplicata = false;
        if (nom == LettreCheque)
        {
            await geste.EcrireAsync("UPDATE v2.BANQUE SET BANQU_LC_COMPTEUR = @n WHERE BANQU_ID_BANQU = @b", ct,
                new SqlParameter("@n", numero!.Value + 1), new SqlParameter("@b", banque.Id));
            traces.Add(new TraceGeste("reglage", $"le compteur des lettres-chèques de la banque {banque.Code}", banque.Id.ToString(CultureInfo.InvariantCulture),
                "a modifie", new { Compteur = banque.Compteur }, new { Compteur = numero.Value + 1 }));
            var requete = RequeteLettre(idEncaissement, retenues, numero.Value, total);
            editions.Add((await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, $"Lettre-chèque n° {numero}", $"{banque.Modele}_TropPercu.rpt",
                requete, retenues.Count, total), retenues[0].Beneficiaire, ct)).Edition);
            duplicata = await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_DUPLICATA_LETTRE_CHEQUE", ct) is { } d && Convert.ToBoolean(d, CultureInfo.InvariantCulture);
            if (duplicata)
                editions.Add((await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, $"Lettre-chèque n° {numero} (duplicata)", "Expresso_CHEQUE_TROPPERCUD.rpt",
                    requete, retenues.Count, total), retenues[0].Beneficiaire, ct)).Edition);
        }
        var message = (nom == LettreCheque
                          ? $"Lettre-chèque n° {numero} de {CriteresConsultation.Euros(total)} ({banque.Libelle}) : encaissement n° {cle}"
                          : $"Virement de {CriteresConsultation.Euros(total)} ({banque.Libelle}) : encaissement n° {cle}")
                      + $", {retenues.Count} affaire{(retenues.Count > 1 ? "s" : "")} remboursée{(retenues.Count > 1 ? "s" : "")}."
                      + (nom == LettreCheque ? $" Prochaine lettre-chèque : n° {numero + 1}." : "")
                      + (editions.Count > 0 ? $" La lettre-chèque{(duplicata ? " et son duplicata sont" : " est")} dans la file des éditions." : "")
                      + (erreurs.Count > 0 ? $" {erreurs.Count} affaire{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. retenues.Select(l => l.Id)]) { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    private static string Valeur(GesteEnCours geste, string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";

    /// <summary>« Liste des remboursements » (EditListeRemb :1007-1168) : Expresso_TropPercu.rpt des affaires cochées, sans écriture en base.</summary>
    private static async Task<IssueGeste> ListeAsync(GesteEnCours geste, List<LecteurLettresChequesGroupees.AffaireARembourser> retenues,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var total = retenues.Sum(l => l.ARembourser);
        var lignes = string.Join(" UNION ALL ", retenues.Select(l =>
            $"SELECT {l.Affaire} AS ID_AFFAIRE, {l.Client} AS ID_CLIENT, {Sql(l.Beneficiaire)} AS NOM_CLIEN, {Sql(Adresse(l))} AS ADRESSE_CLIEN, " +
            $"{l.Encaisse.ToString("0.00", CultureInfo.InvariantCulture)} AS ENCAISSE, {l.Facture.ToString("0.00", CultureInfo.InvariantCulture)} AS FACTURE, " +
            $"{l.ARembourser.ToString("0.00", CultureInfo.InvariantCulture)} AS TROPPERCU, {Sql(l.Factures)} AS FACTURES"));
        var etat = new EditionsEtatsV2.Etat(Processus, "Liste des trop perçus", "Expresso_TropPercu.rpt", lignes + " ORDER BY ID_AFFAIRE", retenues.Count, total);
        var (id, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, etat, "", ct);
        return new IssueGeste.Fait($"Liste des trop perçus ({retenues.Count} affaire{(retenues.Count > 1 ? "s" : "")}, {CriteresConsultation.Euros(total)}) dans la file des éditions.",
            [new TraceGeste("demande", "la liste des trop perçus", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = "Expresso_TropPercu.rpt", Affaires = retenues.Select(l => l.Affaire).ToArray(), Total = total })],
            [.. retenues.Select(l => l.Id)]) { Editions = [edition], Erreurs = [.. erreurs] };
    }

    /// <summary>La lettre-chèque (EditLettreChq :1256-1407) : les factures puis les encaissements des affaires remboursées, au nom et à l'adresse du
    /// bénéficiaire, le numéro du chèque, le montant en chiffres et en lettres ; sans l'encaissement de remboursement qui vient d'être écrit.</summary>
    private static string RequeteLettre(int idEncaissement, List<LecteurLettresChequesGroupees.AffaireARembourser> retenues, long numero, decimal total)
    {
        var b = retenues[0];
        var affaires = string.Join(", ", retenues.Select(l => l.Affaire.ToString(CultureInfo.InvariantCulture)));
        var entete = $"NULL AS ID_AFFAIRE, {Sql(b.Beneficiaire)} AS NOM_CLIEN, {Sql(Adresse(b))} AS ADRESSE_CLIEN, c.CLIEN_ABREGE AS REFERENCE, " +
                     $"'{numero.ToString(CultureInfo.InvariantCulture)}' AS NUM_CHEQUE, '{total.ToString("0.00", CultureInfo.InvariantCulture)}' AS TROPPERCU, " +
                     $"{Sql(NombreEnLettres.Euros(total))} AS TROPPERCULETTRES";
        return $"SELECT {entete}, 'Facture' AS FACT_OU_ENC, ISNULL(f.FACTU_REFERENCES_CLIENT, '') + ' ' AS REF_FACTURE, f.FACTU_DATE_CREATION AS DATE, " +
               "f.FACTU_MONTANT_TTC AS MONTANT, f.FACTU_NUMERO_FACTURE AS NUMERO FROM FACTURE AS f INNER JOIN DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE " +
               $"INNER JOIN CLIENT AS c ON c.CLIEN_ID_CLIEN = f.FACTU_ID_CLIEN WHERE d.DMND_ID_AFFRE IN ({affaires}) AND f.FACTU_ID_CLIEN = {b.Client} " +
               $"UNION ALL SELECT {entete}, 'Encaissement', ' ', v.VENTI_DATE_VENTILATION, v.VENTI_MONTANT, e.ENCMT_NUMERO_TITRE FROM VENTILATION AS v " +
               "INNER JOIN ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT INNER JOIN CLIENT AS c ON c.CLIEN_ID_CLIEN = v.VENTI_ID_CLIEN " +
               $"WHERE v.VENTI_ID_AFFRE IN ({affaires}) AND v.VENTI_ID_CLIEN = {b.Client} AND v.VENTI_ID_ENCMT <> {idEncaissement}";
    }

    private static string Adresse(LecteurLettresChequesGroupees.AffaireARembourser l)
        => l.LigneAdresse + (string.IsNullOrWhiteSpace(l.SuiteAdresse) ? "" : "\n\r" + l.SuiteAdresse.Trim()) + "\n\r" + l.CodePostal + " " + l.Ville;

    private static string Sql(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>Les banques de remboursement (Form_Activate :1824-1834), dans l'ordre du code et du mode.</summary>
    internal static async Task<List<BanqueRemboursement>> BanquesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var banques = new List<BanqueRemboursement>();
        await using var r = await geste.LireAsync("""
            SELECT b.BANQU_ID_BANQU, b.BANQU_CODE, b.BANQU_NOM, mp.R_MODEPAIEME_VALEUR, b.BANQU_LC_COMPTEUR, b.BANQU_LC_MODELE
            FROM v2.BANQUE AS b
            INNER JOIN v2.MODE_PAIEMENT_BANQUE AS mpb ON mpb.MODBQ_ID_BANQU = b.BANQU_ID_BANQU
            INNER JOIN v2.MODE_PAIEMENT AS mp ON mp.R_MODEPAIEME_VALEUR = mpb.MODBQ_MODE_PAIEMENT
            WHERE b.BANQU_POUR_LC = 1 AND mp.R_MODEPAIEME_TYPE = 'RBT'
            ORDER BY b.BANQU_CODE, mp.R_MODEPAIEME_VALEUR
            """, ct);
        while (await r.ReadAsync(ct))
            banques.Add(new BanqueRemboursement(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture), FormeLigne.Texte(r, "BANQU_CODE"),
                FormeLigne.Texte(r, "BANQU_NOM"), FormeLigne.Texte(r, "R_MODEPAIEME_VALEUR"), CriteresConsultation.EntierDe(r, "BANQU_LC_COMPTEUR"),
                FormeLigne.Texte(r, "BANQU_LC_MODELE") is { Length: > 0 } m ? m : null));
        return banques;
    }

    /// <summary>La banque saisie : vide = la première de la liste (cboBanque.ListIndex = 0) ; sinon son libellé, « CODE (MODE) » ou son code.</summary>
    internal static BanqueRemboursement? Choisir(List<BanqueRemboursement> banques, string saisie)
    {
        if (saisie.Length == 0) return banques[0];
        return banques.FirstOrDefault(b => string.Equals(b.Libelle, saisie, StringComparison.OrdinalIgnoreCase))
            ?? banques.FirstOrDefault(b => string.Equals($"{b.Code} ({b.Mode})", saisie, StringComparison.OrdinalIgnoreCase))
            ?? banques.FirstOrDefault(b => string.Equals(b.Code, saisie, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>L'arrivée de l'encaissement (Solde_Factures :1690-1702) : une demande de l'affaire qui en a une, sinon la première arrivée.</summary>
    internal static async Task<int?> ArriveeAsync(GesteEnCours geste, int affaire, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) DMND_ID_ARRV FROM v2.DEMANDE WHERE DMND_ID_AFFRE = @a AND DMND_ID_ARRV IS NOT NULL ORDER BY DMND_NUM_DEMANDE",
                         ct, new SqlParameter("@a", affaire)))
            if (await r.ReadAsync(ct)) return Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.ARRIVEE", ct)) return null;
        await using var premiere = await geste.LireAsync("SELECT TOP (1) ARRV_ID_ARRV FROM v2.ARRIVEE ORDER BY ARRV_ID_ARRV", ct);
        return await premiere.ReadAsync(ct) ? Convert.ToInt32(premiere.GetValue(0), CultureInfo.InvariantCulture) : null;
    }

    /// <summary>L'intitulé du greffe (g_Greffe_Intitule, ModGeneral.bas:606-624) : R_CODEGREFFE_NOM, sinon R_CODEGREFFE_NOM_GREFFE, du code du greffe
    /// (INFO_GREFFE) ; vide si la base n'a pas ces tables (RIG v2 écrit alors NULL : DQ("")).</summary>
    internal static async Task<string?> IntituleGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.INFO_GREFFE", ct)) return null;
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CODE_GREFFE", ct);
        var noms = new[] { "R_CODEGREFFE_NOM", "R_CODEGREFFE_NOM_GREFFE" }.Where(colonnes.Contains)
            .Select(c => $"NULLIF(LTRIM(RTRIM(cg.{c})), '')").ToList();
        if (noms.Count == 0) return null;
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) COALESCE({string.Join(", ", noms)}, '')
            FROM v2.INFO_GREFFE AS ig INNER JOIN v2.CODE_GREFFE AS cg ON cg.R_CODEGREFFE_VALEUR = ig.CODE_GREFFE
            """, ct);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0).Trim() is { Length: > 0 } t ? t : null;
    }
}


// ============================================================
// « Lettres-chèques des clients en compte » (PROC_LCCLTCPTE, lot 22 du plan-0b5d53ce, 09/12/2026) -- frmLCCltComptes.frm (menu LCCLTCPTE,
// frmLeft.frm:775-778). Lignes : LecteurLettresChequesComptes (LecteurLettresCheques.cs). UNE lettre-chèque (ou UN virement) PAR COMPTE coché :
//   - LES CONTRÔLES (cmdImprimer_Click :1024-1083) : au moins un compte coché (« Aucune compte n'est sélectionnée dans la liste. », au mot près) ;
//     une banque de remboursement (BANQU_POUR_LC = 1, mode de type RBT, Form_Activate :1324-1355 ; aucune : la fenêtre se ferme sur « Aucune
//     banque de remboursement n'a été spécifiée. Vous ne pouvez pas éditer de lettres chèques. ») ; le numéro de la première lettre-chèque
//     (frmLettresChequesInit, chiffres seuls), le compteur de la banque par défaut ; le montant à rembourser modifiable (colonne « A rembourser »,
//     SSDBLCCltCpte_BeforeColUpdate :1548-1562 : un nombre, jamais négatif) et l'ordre de la lettre (cboOrdre et son adresse, cmdMAJ_Click
//     :1103-1112). Dans la V3, l'ordre, son adresse et le montant se saisissent pour UN compte coché (une File n'a pas de cellule
//     modifiable) ; saisis avec plusieurs comptes cochés, le champ est rouge. Chaque compte est relu dans la transaction : un compte déjà
//     remboursé (son solde n'est plus au-dessus du montant minimum) est refusé en rouge et ne part pas -- RIG v2 le retire de sa liste
//     (SupprimeLignesValidees :1194-1210).
//   - L'ÉCRITURE (Solde_Factures_Comptes :1230-1305), POUR CHAQUE COMPTE, dans l'ordre de la liste : la demande (m_Creation_Demande
//     :1671-1778 -- une AFFAIRE « LC Comptes » à l'agent, une ARRIVEE AUT, une DEMANDE FACT à l'état V nommée « LC Comptes », focus 1, état
//     de processus 1, éditée, non facturée, validée maintenant : OutilsAffaire.Creer, OutilsArrivee.Creer et OutilsDemande.Creer,
//     Source\VB6\Bin Client Serveur Local\RIG_CliSerL_Outils\OutilsDemande.cls:341-431), par le socle (CreationV2.CreerDemandeAvecArriveeAsync :
//     numéro DMD, arrivée ARRD, catégorie FACT, ligne du rapport général close à V -- décision du plan, lot 5) ; puis UN ENCAISSEMENT (date du
//     jour sans heure, banque = nom de la banque, payeur = l'intitulé du greffe, l'agent, l'arrivée de cette demande, MOINS le montant à
//     rembourser, numéro de titre = le numéro de la lettre-chèque -- rien pour un virement --, le mode de la banque, recup_mode_paiement
//     :1212-1228) et UNE VENTILATION (le même montant, l'affaire « LC Comptes », le client, le payeur de la PC ou de la prévention s'il y en a
//     un, date du jour). Les lettres-chèques prennent des numéros consécutifs ; le compteur de la banque passe au dernier + 1 (:1297-1300).
//   - LES ÉDITIONS (EditLettreChq :830-1022) : les lettres-chèques, état « <modèle de la banque>_Comptes.rpt » (ABREGE, NOM_CLIEN, ADRESSE_CLIEN,
//     NUM_CHEQUE « n » suivi d'une espace, TROPPERCU, TROPPERCULETTRES), et leur duplicata « Expresso_CHEQUE_COMPTESD.rpt » si le greffe le veut
//     (GRPAR_DUPLICATA_LETTRE_CHEQUE, VerifImpression :1170-1190) ; « Récapitulatif de la sélection » (EditListeRemb :713-828) pose
//     « Expresso_LCCpteRecap.rpt » (« Liste des remboursements de clients en compte »), sans écriture.
//   Écarts nommés : RIG v2 imprime puis demande si l'impression s'est bien passée (VerifImpression, frmEncmtRates pour choisir les bonnes) ;
//   la V3 écrit et pose l'édition dans la file : une lettre-chèque mal imprimée s'enregistre dans « Chèques émis perdus ». L'état de RIG v2
//   n'a pas de titre ; dans la file, les lettres portent « Lettres-chèques n° A à B » pour que l'agent les reconnaisse. RIG v2 crée la
//   demande sur une autre connexion, hors de sa transaction ; la V3 écrit tout dans la transaction du geste (rien ne reste si un compte échoue).
//   RIG_DEV n'a aucune lettre-chèque de client en compte (0 affaire « LC Comptes », 0 remboursement RBT sur un client 'C', copie du 04/12/2026) :
//   l'écriture se compare au code VB6 ci-dessus, au banc PROC_LCCLTCPTE.
// NF525 : chaque encaissement de remboursement entre dans la file FILE_TRAITEMENT, comme le pose le déclencheur trg_AfterInsertEncaissement
// de RIG v2 (SignatureNf525V2.cs).
// ============================================================

/// <summary>« Lettres-chèques des clients en compte » (PROC_LCCLTCPTE) : lettres-chèques, virements et récapitulatif (voir l'en-tête).</summary>
internal sealed class EcrivainLettresChequesComptes : IEcrivainEcran
{
    public string Procedure => "PROC_LCCLTCPTE";
    public string Ecran => "LC des clients en compte";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string LettresCheques = "Lettres-chèques", Virement = "Virement", Recapitulatif = "Récapitulatif";
    internal const string ParamBanque = "Banque de remboursement", ParamNumero = "N° de la première lettre-chèque", ParamOrdre = "À l'ordre de",
                          ParamAdresse = "Adresse de l'ordre", ParamMontant = "Montant à rembourser";
    internal const string Processus = "LCCLTCPTE", Libelle = "LC Comptes";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (LettresCheques or Virement or Recapitulatif))
            return IssueGeste.Refuser($"Geste « {nom} » inconnu des lettres-chèques des clients en compte : {LettresCheques}, {Virement} ou {Recapitulatif}.");
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Aucune compte n'est sélectionnée dans la liste.");
        var cochees = new List<int>();
        foreach (var id in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
        {
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var c))
                return IssueGeste.Refuser(IssueGeste.Ligne(id, "Cette ligne ne se lit pas : relisez la liste."));
            cochees.Add(c);
        }
        // Sans banque de remboursement, la fenêtre de RIG v2 se ferme (Form_Activate :1347-1352) : aucun geste.
        var banques = await EcrivainLettresChequesGroupees.BanquesAsync(geste, ct);
        if (banques.Count == 0)
            return IssueGeste.Refuser("Aucune banque de remboursement n'a été spécifiée. Vous ne pouvez pas éditer de lettres chèques.");

        // Les comptes relus dans la transaction, au montant minimum de la liste.
        var criteres = new RechercheEcran(null, geste.Demande.Valeurs);
        var minimum = criteres.Critere(LecteurLettresChequesComptes.CritereMinimum) is { } m ? CriteresConsultation.Montant(m)
            : await LecteurLettresChequesGroupees.RompuAsync(geste.Base, geste.Transaction, ct);
        var lus = await LecteurLettresChequesComptes.ComptesAsync(geste.Base, geste.Transaction, new LecteurLettresChequesComptes.Plage(null, null, false, null),
            minimum ?? 0m, cochees, ct);
        var erreurs = new List<ChampEnErreur>();
        foreach (var c in cochees.Where(c => lus.All(l => l.Client != c)))
            erreurs.Add(IssueGeste.Ligne(c.ToString(CultureInfo.InvariantCulture),
                "Ce compte n'a plus de crédit à rembourser au-dessus du montant minimum (déjà remboursé, soldé, ou client inactif) : relisez la liste."));
        if (lus.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucun compte coché n'est à rembourser.", erreurs);

        // L'ordre, son adresse et le montant d'UN compte (la ligne de la grille de RIG v2) : tous les contrôles de champ avant la première écriture.
        var champErreurs = new List<ChampEnErreur>();
        var ordre = Valeur(geste, ParamOrdre);
        var adresse = Valeur(geste, ParamAdresse);
        var montantSaisi = Valeur(geste, ParamMontant);
        foreach (var (libelle, valeur) in new[] { (ParamOrdre, ordre), (ParamAdresse, adresse), (ParamMontant, montantSaisi) })
            if (valeur.Length > 0 && cochees.Count > 1)
                champErreurs.Add(new ChampEnErreur(libelle, $"« {libelle} » se saisit pour un seul compte coché : cochez ce compte seul, ou videz ce champ."));
        decimal? montant = null;
        if (montantSaisi.Length > 0 && cochees.Count == 1)
        {
            montant = CriteresConsultation.Montant(montantSaisi);
            if (montant is null || montant < 0m)
                champErreurs.Add(new ChampEnErreur(ParamMontant, "Le montant à rembourser est un nombre positif (deux décimales)."));
        }
        if (adresse.Length > 0 && ordre.Length == 0 && cochees.Count == 1)
            champErreurs.Add(new ChampEnErreur(ParamOrdre, "Une adresse se saisit avec l'ordre de la lettre-chèque."));
        var banque = EcrivainLettresChequesGroupees.Choisir(banques, Valeur(geste, ParamBanque));
        if (banque is null && nom != Recapitulatif)
            champErreurs.Add(new ChampEnErreur(ParamBanque,
                $"« {Valeur(geste, ParamBanque)} » n'est pas une banque de remboursement : {string.Join(", ", banques.Select(b => b.Libelle))}."));
        long? premier = null;
        if (nom == LettresCheques && banque is not null)
        {
            var saisi = Valeur(geste, ParamNumero);
            if (saisi.Length == 0) premier = banque.Compteur ?? 1;
            else if (saisi.All(char.IsAsciiDigit) && saisi.Length <= 9) premier = long.Parse(saisi, CultureInfo.InvariantCulture);
            else champErreurs.Add(new ChampEnErreur(ParamNumero, "Le numéro de la lettre-chèque ne se saisit qu'en chiffres."));
        }
        if (champErreurs.Count > 0) return IssueGeste.Refuser(champErreurs[0].Message, champErreurs);

        // La ligne telle que l'agent l'a corrigée (une seule cochée) : l'ordre, son adresse, le montant.
        var comptes = lus.Select(l => l with
        {
            Ordre = ordre.Length > 0 ? ordre : l.Ordre,
            LigneAdresse = adresse.Length > 0 ? Lignes(adresse)[0] : l.LigneAdresse,
            SuiteAdresse = adresse.Length > 0 ? (Lignes(adresse).Length > 2 ? string.Join(" ", Lignes(adresse)[1..^1]) : "") : l.SuiteAdresse,
            CodePostalVille = adresse.Length > 0 ? (Lignes(adresse).Length > 1 ? Lignes(adresse)[^1] : "") : l.CodePostalVille,
        }).Select(l => (Compte: l, Montant: montant ?? l.Solde)).ToList();

        if (nom == Recapitulatif) return await RecapitulatifAsync(geste, comptes, erreurs, ct);

        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var payeur = await EcrivainLettresChequesGroupees.IntituleGreffeAsync(geste, ct);
        var colDemande = await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE", ct);
        var jour = geste.Maintenant.Date;
        var traces = new List<TraceGeste>();
        var lettres = new List<(LecteurLettresChequesComptes.CompteARembourser Compte, decimal Montant, long Numero)>();
        var numero = premier;
        foreach (var (compte, aRembourser) in comptes)
        {
            // m_Creation_Demande : l'affaire, l'arrivée et la demande FACT « LC Comptes », à l'état V.
            var (demande, refus) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, "FACT", "V", ct);
            if (demande is null) return IssueGeste.Refuser(refus ?? "La demande « LC Comptes » n'a pas pu être créée : rien n'est enregistré.");
            await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = @libelle, AFFRE_ID_UTLST_CREATION = @agent WHERE AFFRE_ID_AFFRE = @id", ct,
                new SqlParameter("@libelle", Libelle), new SqlParameter("@agent", (object?)utilisateur ?? DBNull.Value), new SqlParameter("@id", demande.IdAffaire));
            var valeurs = new List<(string Colonne, object Valeur)> { ("DMND_NOM", Libelle) };
            foreach (var (colonne, valeur) in new (string, object)[] { ("DMND_FOCUS", 1), ("DMND_ETAT_PROSS", "1"), ("DMND_ARRIVEE_SAISIE", false),
                         ("DMND_EDITION", true), ("DMND_FACTURE", false), ("DMND_DATE_VALIDATION", geste.Maintenant) })
                if (colDemande.Contains(colonne)) valeurs.Add((colonne, valeur));
            await geste.EcrireAsync($"UPDATE v2.DEMANDE SET {string.Join(", ", valeurs.Select(v => $"{v.Colonne} = @{v.Colonne}"))} WHERE DMND_ID_DMND = @id", ct,
                [.. valeurs.Select(v => new SqlParameter("@" + v.Colonne, v.Valeur)), new SqlParameter("@id", demande.Id)]);
            int? arrivee = null;
            if (colDemande.Contains("DMND_ID_ARRV"))
                await using (var r = await geste.LireAsync("SELECT DMND_ID_ARRV FROM v2.DEMANDE WHERE DMND_ID_DMND = @id", ct, new SqlParameter("@id", demande.Id)))
                    arrivee = await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : null;

            var idEncaissement = await geste.InsererAsync("v2.ENCAISSEMENT", "ENCMT_ID_ENCMT", new Dictionary<string, object?>
            {
                ["ENCMT_ID_ARRV"] = arrivee, ["ENCMT_MONTANT"] = -aRembourser, ["ENCMT_DATE_ENCAISSEMENT"] = jour, ["ENCMT_COMPTE_BANCAIRE_REMIS"] = null,
                ["ENCMT_NUMERO_TITRE"] = numero?.ToString(CultureInfo.InvariantCulture),
                ["ENCMT_DESIGNATION_BANQUE"] = EncaissementsExpresso.Couper(banque!.Nom.Trim(), 99), ["ENCMT_DESIGNATION_PAYEUR"] = EncaissementsExpresso.Couper(payeur, 99),
                ["ENCMT_ID_UTLST"] = utilisateur, ["ENCMT_MODE_PAIEMENT"] = banque.Mode, ["ENCMT_ORIGINE"] = null, ["ENCMT_DATE_TVA"] = null, ["ENCMT_REMIS"] = null,
                ["ENCMT_ID_BANQU"] = null, ["ENCMT_COMMENTAIRE"] = null, ["ENCMT_RECU_ID_ADRBS"] = null, ["ENCMT_GUID"] = null,
            }, ct);
            await SignatureNf525V2.NouvelEncaissementAsync(geste, idEncaissement, ct);
            await geste.InsererAsync("v2.VENTILATION", "VENTI_ID_VENTI", new Dictionary<string, object?>
            {
                ["VENTI_ID_PYEUR"] = compte.Payeur == 0 ? null : compte.Payeur, ["VENTI_ID_ENCMT"] = idEncaissement, ["VENTI_ID_AFFRE"] = demande.IdAffaire,
                ["VENTI_ID_CLIEN"] = compte.Client, ["VENTI_MONTANT"] = -aRembourser, ["VENTI_DATE_DEMANDE_TPG"] = null, ["VENTI_DATE_VENTILATION"] = jour,
            }, ct);
            var cle = idEncaissement.ToString(CultureInfo.InvariantCulture);
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {cle}", cle, "a cree", null,
                new { Montant = -aRembourser, Mode = banque.Mode, Banque = banque.Code, Titre = numero, Client = compte.Abrege, Ordre = compte.Ordre,
                      Demande = demande.Numero, Affaire = demande.IdAffaire, Geste = nom }));
            if (numero is { } n) { lettres.Add((compte, aRembourser, n)); numero = n + 1; }
        }

        var editions = new List<EditionGeste>();
        var duplicata = false;
        var total = comptes.Sum(c => c.Montant);
        if (nom == LettresCheques && lettres.Count > 0)
        {
            var dernier = lettres[^1].Numero;
            await geste.EcrireAsync("UPDATE v2.BANQUE SET BANQU_LC_COMPTEUR = @n WHERE BANQU_ID_BANQU = @b", ct,
                new SqlParameter("@n", dernier + 1), new SqlParameter("@b", banque!.Id));
            traces.Add(new TraceGeste("reglage", $"le compteur des lettres-chèques de la banque {banque.Code}", banque.Id.ToString(CultureInfo.InvariantCulture),
                "a modifie", new { Compteur = banque.Compteur }, new { Compteur = dernier + 1 }));
            var requete = string.Join(" UNION ALL ", lettres.Select(l =>
                $"SELECT {Sql(l.Compte.Abrege)} AS ABREGE, {Sql(l.Compte.Ordre)} AS NOM_CLIEN, {Sql(AdresseLettre(l.Compte))} AS ADRESSE_CLIEN, " +
                $"'{l.Numero.ToString(CultureInfo.InvariantCulture)} ' AS NUM_CHEQUE, '{l.Montant.ToString("0.00", CultureInfo.InvariantCulture)}' AS TROPPERCU, " +
                $"{Sql(NombreEnLettres.Euros(l.Montant))} AS TROPPERCULETTRES"));
            var titre = lettres.Count == 1 ? $"Lettre-chèque n° {lettres[0].Numero}" : $"Lettres-chèques n° {lettres[0].Numero} à {dernier}";
            editions.Add((await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, titre, $"{banque.Modele}_Comptes.rpt",
                requete, lettres.Count, total), lettres.Count == 1 ? lettres[0].Compte.Ordre : "", ct)).Edition);
            duplicata = await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_DUPLICATA_LETTRE_CHEQUE", ct) is { } d && Convert.ToBoolean(d, CultureInfo.InvariantCulture);
            if (duplicata)
                editions.Add((await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, $"{titre} (duplicata)", "Expresso_CHEQUE_COMPTESD.rpt",
                    requete, lettres.Count, total), lettres.Count == 1 ? lettres[0].Compte.Ordre : "", ct)).Edition);
        }
        var pluriel = comptes.Count > 1 ? "s" : "";
        var message = (nom == LettresCheques
                          ? (lettres.Count == 1 ? $"Lettre-chèque n° {lettres[0].Numero}" : $"Lettres-chèques n° {lettres[0].Numero} à {lettres[^1].Numero}")
                          : $"Virement{pluriel}")
                      + $" ({banque!.Libelle}) : {comptes.Count} compte{pluriel} remboursé{pluriel}, {CriteresConsultation.Euros(total)}."
                      + (nom == LettresCheques ? $" Prochaine lettre-chèque : n° {lettres[^1].Numero + 1}." : "")
                      + (editions.Count > 0 ? $" Les lettres-chèques{(duplicata ? " et leur duplicata" : "")} sont dans la file des éditions." : "")
                      + (erreurs.Count > 0 ? $" {erreurs.Count} compte{(erreurs.Count > 1 ? "s" : "")} refusé{(erreurs.Count > 1 ? "s" : "")}, en rouge." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. comptes.Select(c => c.Compte.Id)]) { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    private static string Valeur(GesteEnCours geste, string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";

    private static string[] Lignes(string zone) =>
        zone.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is { Length: > 0 } l ? l : [""];

    /// <summary>L'adresse de la lettre (EditLettreChq :951-952) : la ligne, la suite si elle n'est pas vide, le code postal et la ville, séparés
    /// par Chr(10) &amp; Chr(13).</summary>
    private static string AdresseLettre(LecteurLettresChequesComptes.CompteARembourser c)
        => c.LigneAdresse + (string.IsNullOrWhiteSpace(c.SuiteAdresse) ? "" : "\n\r" + c.SuiteAdresse.Trim()) + "\n\r" + c.CodePostalVille;

    private static string Sql(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>« Récapitulatif de la sélection » (EditListeRemb :713-828) : Expresso_LCCpteRecap.rpt des comptes cochés, sans écriture.</summary>
    private static async Task<IssueGeste> RecapitulatifAsync(GesteEnCours geste,
        List<(LecteurLettresChequesComptes.CompteARembourser Compte, decimal Montant)> comptes, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var total = comptes.Sum(c => c.Montant);
        var requete = string.Join(" UNION ALL ", comptes.Select(c =>
            $"SELECT {Sql(c.Compte.Abrege)} AS ABREGE_CLIEN, {Sql(c.Compte.Ordre)} AS NOM_CLIEN, {Sql(c.Compte.LigneAdresse)} AS LIGNE_ADRESSE_CLIEN, " +
            $"{Sql(c.Compte.SuiteAdresse)} AS SUITE_ADRESSE_CLIEN, {Sql(c.Compte.CodePostalVille)} AS LOCALITE_POSTALE_CLIEN, " +
            $"{c.Montant.ToString("0.00", CultureInfo.InvariantCulture)} AS TROP_PERCU"));
        const string titre = "Liste des remboursements de clients en compte";
        var (id, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat(Processus, titre, "Expresso_LCCpteRecap.rpt", requete, comptes.Count, total), "", ct);
        var pluriel = comptes.Count > 1 ? "s" : "";
        return new IssueGeste.Fait($"{titre} ({comptes.Count} compte{pluriel}, {CriteresConsultation.Euros(total)}) dans la file des éditions.",
            [new TraceGeste("demande", "la liste des remboursements de clients en compte", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = "Expresso_LCCpteRecap.rpt", Comptes = comptes.Select(c => c.Compte.Abrege).ToArray(), Total = total })],
            [.. comptes.Select(c => c.Compte.Id)]) { Editions = [edition], Erreurs = [.. erreurs] };
    }
}

/// <summary>
/// Le montant en lettres d'une lettre-chèque, tel que RIG v2 l'écrit : EcrireNombre (D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso\
/// ModGeneral.bas:1058-1257), recopié pas à pas, ses tournures comprises (« dix huit », « *** EUROS … CTS*** »).
/// </summary>
internal static class NombreEnLettres
{
    private static readonly string[] Centaines = ["", "cent", "deux cent", "trois cent", "quatre cent", "cinq cent", "six cent", "sept cent", "huit cent", "neuf cent"];
    private static readonly string[] Dizaines = ["", "", "vingt ", "trente ", "quarante ", "cinquante ", "soixante ", "soixante ", "quatre-vingt ", "quatre-vingt "];
    private static readonly Dictionary<string, string> Unites = new(StringComparer.Ordinal)
    {
        ["2"] = "deux", ["02"] = "deux", ["3"] = "trois", ["03"] = "trois", ["4"] = "quatre", ["04"] = "quatre", ["5"] = "cinq", ["05"] = "cinq",
        ["6"] = "six", ["06"] = "six", ["7"] = "sept", ["07"] = "sept", ["8"] = "huit", ["08"] = "huit", ["9"] = "neuf", ["09"] = "neuf",
        ["10"] = "dix", ["12"] = "douze", ["13"] = "treize", ["14"] = "quatorze", ["15"] = "quinze", ["16"] = "seize", ["17"] = "dix-sept",
        ["18"] = "dix huit", ["19"] = "dix neuf",
    };

    internal static string Euros(decimal montant)
    {
        var s = Math.Abs(montant).ToString("0.00", CultureInfo.InvariantCulture);
        var groupe = new string[5];
        var garde = new string[5];
        for (var k = 0; k < 5; k++) groupe[k] = garde[k] = "";
        groupe[0] = garde[0] = s[^2..];
        s = s[..^3];
        for (var k = 1; s.Length > 0 && k < 5; k++)
        {
            if (s.Length > 3) { groupe[k] = s[^3..]; s = s[..^3]; }
            else { groupe[k] = s; s = ""; }
            garde[k] = groupe[k];
        }
        var res = "***";
        for (var i = 4; i >= 0; i--)
        {
            var et = false;
            var pluriel = false;
            if (groupe[i].StartsWith('0')) groupe[i] = Droite(groupe[i], 2);
            if (groupe[i].StartsWith('0')) groupe[i] = Droite(groupe[i], 1);
            if (groupe[i].Length == 0) continue;
            if (int.Parse(groupe[i], CultureInfo.InvariantCulture) >= 100)
            {
                pluriel = true;
                res += Centaines[groupe[i][0] - '0'];
                groupe[i] = Droite(groupe[i], 2);
                res += int.Parse(groupe[i], CultureInfo.InvariantCulture) > 0 || i != 1 || garde[i].StartsWith('1') ? " " : "s ";
            }
            if (int.Parse(groupe[i], CultureInfo.InvariantCulture) > 19)
            {
                et = true;
                pluriel = true;
                var premier = groupe[i][0];
                res += Dizaines[premier - '0'];
                if (premier == '8') et = false;
                groupe[i] = premier is '7' or '9' ? "1" + groupe[i][^1..] : groupe[i][^1..];
            }
            switch (groupe[i])
            {
                case "1" or "01": res += et ? "et un" : "un"; break;
                case "11":
                    pluriel = true;
                    if (res.EndsWith("soixante ", StringComparison.Ordinal)) res += "et ";
                    res += "onze";
                    break;
                default:
                    if (Unites.TryGetValue(groupe[i], out var u)) { pluriel = true; res += u; }
                    break;
            }
            switch (i)
            {
                case 4: res += " milliard" + (pluriel ? "s" : ""); break;
                case 3: if (garde[3] != "000") res += " million" + (pluriel ? "s" : ""); break;
                case 2:
                    if (garde[2] != "000")
                    {
                        if (garde[2] is "001" or "1") res = res[..^2];
                        res += " mille";
                    }
                    break;
                case 1:
                    res += garde[2] == "000" && garde[1] == "000" ? "d'Euro" : " Euro";
                    if (res.Length > 7) res += "s";
                    break;
                case 0:
                    res = garde[0] != "00" ? res + " cts***" : res.Trim() + "***";
                    break;
            }
            res += " ";
        }
        res = res.Replace("  ", " ", StringComparison.Ordinal).Trim().ToUpperInvariant();
        return res == "*** EUROS***" ? "***ZERO EURO***" : res;
    }

    private static string Droite(string s, int n) => s.Length <= n ? s : s[^n..];
}

/// <summary>
/// « Chèques émis perdus » (PROC_ENCPERDUS) : déclarer, corriger, supprimer un chèque émis raté ou perdu, imprimer leur liste. Lignes :
/// LecteurChequesPerdus (LecteurLettresCheques.cs). Lot 22 du plan-0b5d53ce, 09/12/2026.
///
/// SOURCE (VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso) : frmEncRemisRates.frm (la liste) et frmNewEncRates.frm (la
/// saisie), et frmEncmtRates.frm, la question que RIG v2 pose après l'impression des lettres-chèques (cmdOK_Click :20-110 : une ligne par
/// chèque coché, motif « Problème lors de l'impression (Lettres chèques des …) »).
///   - AJOUTER (mnuNouveau_Click :509-566, frmNewEncRates cmdValider_Click :91-210) : les contrôles de RIG v2, dans son ordre et au mot près,
///     chacun en rouge sur son champ -- le numéro de titre (des chiffres : txtNumCheque_KeyPress :519-524), la date (pas après aujourd'hui ;
///     aujourd'hui par défaut, :513), le montant (sans signe moins : txtMontant_KeyPress :368-389), l'affaire (qui doit exister :
///     txtNumAffaire_LostFocus :481-517), le client (l'abrégé, sinon le nom : txtAbrege_LostFocus :322-366, txtNomClient_LostFocus :415-458),
///     le motif ; la banque : celle des paramètres du greffe par défaut (GRPAR_ID_BANQU, :516-520), sinon le code saisi. Écriture :
///     INSERT ENCAISSEMENT_EMIS_RATES (ENCER_NUM_TITRE, ENCER_DATE_CREATION -- la date sans heure --, ENCER_MONTANT, ENCER_RAISON_ECHEC,
///     ENCER_ID_CLIENT, ENCER_ID_AFFAIRE, ENCER_ID_BANQUE), :175-186. Les longueurs de RIG_DEV : titre 32, motif 150.
///   - MODIFIER (lvwChequesPerdus_DblClick :398-462, cmdValider_Click :165-172) : seul le motif change (UPDATE ENCER_RAISON_ECHEC) ; les
///     autres zones sont grisées (Form_Activate :256-293) ; une lettre-chèque de fournisseur (sans affaire) ne se modifie pas (:402-405).
///   - SUPPRIMER (cmdSupprimer_Click :167-221) : DELETE ENCAISSEMENT_EMIS_RATES de la ligne, après confirmation.
///   - IMPRIMER LA LISTE (cmdImprimer_Click :35-144) : un document Word, « LISTE DES CHEQUES EMIS RATES DU &lt;du&gt; AU &lt;au&gt; » puis un
///     tableau (N° titre, Date, Montant, Motif de la perte, Client, Nom client, Compte -- la banque) ; liste vide : « La liste des chèques est
///     vide ». La V3 écrit le document (DocumentWord.Paysage), le range en GED et le pose dans la file des éditions (comme la liste des
///     délibérés, EcrivainListeDeliberes.cs) ; la période : les critères « Du » et « Au », sinon celle de RIG v2 (1er janvier - aujourd'hui).
/// Écarts nommés : le titre est dans l'en-tête de page du document (RIG v2 l'écrit dans le corps, centré, gras souligné) et le pied
/// « page x sur y » n'est pas repris. RIG v2 pose la question de frmEncmtRates à l'impression ; la V3 n'imprime pas à l'écran : l'agent
/// déclare ici le chèque raté, avec le motif qu'il choisit.
/// TRACE : famille « encaissement », le chèque perdu, « a cree » / « a modifie » / « a supprime » ; la liste : famille « demande ».
/// </summary>
internal sealed class EcrivainChequesPerdus : IEcrivainEcran
{
    public string Procedure => "PROC_ENCPERDUS";
    public string Ecran => "Chèques émis perdus";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer, TypeGeste.Agir];

    internal const string ImprimerListe = "Imprimer la liste";
    internal const string Fournisseur = "Ce traitement n'est pas disponible dans le cas des lettres chèques fournisseurs.";
    internal const string ListeVide = "La liste des chèques est vide";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string? V(string colonne) => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v.Trim() : null;
        switch (geste.Demande.Type)
        {
            case TypeGeste.Ajouter:
                return await AjouterAsync(geste, V, ct);
            case TypeGeste.Modifier:
            {
                if (await LireAsync(geste, ct) is not { } avant) return IssueGeste.Refuser("Ce chèque perdu n'existe plus dans la base du greffe : relisez la liste.");
                if (avant.Affaire is null) return IssueGeste.Refuser(Fournisseur);
                var erreurs = new List<ChampEnErreur>();
                // Les zones grisées de frmNewEncRates en modification (Form_Activate :256-293).
                foreach (var (colonne, valeur) in new[] { (LecteurChequesPerdus.ColTitre, avant.Titre), (LecteurChequesPerdus.ColAbrege, avant.Abrege),
                             (LecteurChequesPerdus.ColAffaire, avant.Affaire?.ToString(CultureInfo.InvariantCulture)), (LecteurChequesPerdus.ColBanque, avant.Banque) })
                    if (V(colonne) is { Length: > 0 } saisi && !saisi.Equals(valeur ?? "", StringComparison.OrdinalIgnoreCase))
                        erreurs.Add(new ChampEnErreur(colonne, $"« {colonne} » ne se modifie pas : seul le motif de la perte se corrige."));
                if (V(LecteurChequesPerdus.ColDate) is { Length: > 0 } d && CriteresConsultation.Date(d) != avant.Date.Date)
                    erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColDate, $"« {LecteurChequesPerdus.ColDate} » ne se modifie pas : seul le motif de la perte se corrige."));
                if (V(LecteurChequesPerdus.ColMontant) is { Length: > 0 } m && CriteresConsultation.Montant(m) != avant.Montant)
                    erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColMontant, $"« {LecteurChequesPerdus.ColMontant} » ne se modifie pas : seul le motif de la perte se corrige."));
                var motif = V(LecteurChequesPerdus.ColMotif) ?? avant.Motif ?? "";
                ControlerMotif(motif, erreurs);
                if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
                if (motif == (avant.Motif ?? "")) return IssueGeste.Refuser(new ChampEnErreur(LecteurChequesPerdus.ColMotif, "Rien n'a changé : le motif de la perte est déjà celui-là."));
                await geste.EcrireAsync("UPDATE v2.ENCAISSEMENT_EMIS_RATES SET ENCER_RAISON_ECHEC = @motif WHERE ENCER_ID_ENCER = @id", ct,
                    new SqlParameter("@motif", motif), new SqlParameter("@id", avant.Id));
                var cle = avant.Id.ToString(CultureInfo.InvariantCulture);
                return IssueGeste.Ecrit($"Chèque perdu n° {avant.Titre} : motif modifié.", [cle],
                    new TraceGeste("encaissement", $"le chèque perdu n° {avant.Titre}", cle, "a modifie", new { Motif = avant.Motif }, new { Motif = motif }));
            }
            case TypeGeste.Supprimer:
            {
                if (await LireAsync(geste, ct) is not { } avant) return IssueGeste.Refuser("Ce chèque perdu n'existe plus dans la base du greffe : relisez la liste.");
                await geste.EcrireAsync("DELETE FROM v2.ENCAISSEMENT_EMIS_RATES WHERE ENCER_ID_ENCER = @id", ct, new SqlParameter("@id", avant.Id));
                var cle = avant.Id.ToString(CultureInfo.InvariantCulture);
                return IssueGeste.Ecrit($"Chèque perdu n° {avant.Titre} supprimé.", [cle],
                    new TraceGeste("encaissement", $"le chèque perdu n° {avant.Titre}", cle, "a supprime",
                        new { avant.Titre, avant.Date, avant.Montant, avant.Motif, avant.Affaire }, null));
            }
            case TypeGeste.Agir when geste.Demande.Nom == ImprimerListe:
                return await ImprimerAsync(geste, ct);
            default:
                return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des chèques émis perdus.");
        }
    }

    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, Func<string, string?> V, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var titre = V(LecteurChequesPerdus.ColTitre) ?? "";
        if (titre.Length == 0) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColTitre, "Aucun numéro de titre n'a été saisie."));
        else if (!titre.All(char.IsAsciiDigit)) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColTitre, "Le numéro de titre ne se saisit qu'en chiffres."));
        else if (titre.Length > 32) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColTitre, "Le numéro de titre : 32 chiffres au plus."));
        var dateSaisie = V(LecteurChequesPerdus.ColDate);
        var date = string.IsNullOrEmpty(dateSaisie) ? geste.Maintenant.Date : CriteresConsultation.Date(dateSaisie)?.Date;
        if (date is null) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColDate, "La date se saisit jj/mm/aaaa."));
        else if (date.Value > geste.Maintenant) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColDate, "La date saisie est supérieure à la date du jour."));
        var montantSaisi = V(LecteurChequesPerdus.ColMontant) ?? "";
        var montant = CriteresConsultation.Montant(montantSaisi);
        if (montantSaisi.Length == 0) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColMontant, "Aucun montant n'a été saisie."));
        else if (montant is null || montant < 0m) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColMontant, "Le montant est un nombre positif (« 38,87 »)."));
        var affaireSaisie = V(LecteurChequesPerdus.ColAffaire) ?? "";
        int? affaire = null;
        if (affaireSaisie.Length == 0) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColAffaire, "Aucun numéro d'affaire n'a été saisie."));
        else if (!int.TryParse(affaireSaisie, NumberStyles.None, CultureInfo.InvariantCulture, out var a))
            erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColAffaire, "Le numéro d'affaire ne se saisit qu'en chiffres."));
        else
        {
            await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = @id", ct, new SqlParameter("@id", a));
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0) affaire = a;
            else erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColAffaire, "L'affaire saisie n'existe pas."));
        }
        // Le client : l'abrégé (txtAbrege_LostFocus), sinon le nom (txtNomClient_LostFocus) ; le premier client trouvé, comme COlCLient(1).
        var abrege = V(LecteurChequesPerdus.ColAbrege) ?? "";
        var nom = V(LecteurChequesPerdus.ColNom) ?? "";
        (int Id, string Abrege, string Nom)? client = null;
        if (abrege.Length == 0 && nom.Length == 0) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColAbrege, "Aucun abrégé client n'a été saisie."));
        else
        {
            var (colonne, valeur, refus) = abrege.Length > 0
                ? ("Abrege", abrege, (LecteurChequesPerdus.ColAbrege, "Aucun client ne correspond à cet abrégé !"))
                : ("Nom", nom, (LecteurChequesPerdus.ColNom, "Aucun client ne correspond à ce nom !"));
            await using var r = await geste.LireAsync($"SELECT TOP (1) Id, Abrege, Nom FROM rec.Client WHERE {colonne} = @valeur ORDER BY Id", ct, new SqlParameter("@valeur", valeur));
            if (await r.ReadAsync(ct)) client = (r.GetInt32(0), FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Nom"));
            else erreurs.Add(new ChampEnErreur(refus.Item1, refus.Item2));
        }
        var motif = V(LecteurChequesPerdus.ColMotif) ?? "";
        ControlerMotif(motif, erreurs);
        // La banque : le code saisi, sinon celle des paramètres du greffe (mnuNouveau_Click :516-520).
        (int Id, string Code)? banque = null;
        var codeBanque = V(LecteurChequesPerdus.ColBanque) ?? "";
        if (codeBanque.Length > 0)
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) BANQU_ID_BANQU, BANQU_CODE FROM v2.BANQUE WHERE BANQU_CODE = @code", ct, new SqlParameter("@code", codeBanque));
            if (await r.ReadAsync(ct)) banque = (r.GetInt32(0), FormeLigne.Texte(r, "BANQU_CODE"));
            else erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColBanque, $"La banque « {codeBanque} » n'existe pas (Banques)."));
        }
        else if (await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_ID_BANQU", ct) is { } parDefaut
                 && int.TryParse(parDefaut.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var idBanque))
        {
            await using var r = await geste.LireAsync("SELECT BANQU_ID_BANQU, BANQU_CODE FROM v2.BANQUE WHERE BANQU_ID_BANQU = @id", ct, new SqlParameter("@id", idBanque));
            if (await r.ReadAsync(ct)) banque = (r.GetInt32(0), FormeLigne.Texte(r, "BANQU_CODE"));
        }
        if (banque is null && codeBanque.Length == 0)
            erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColBanque, "Aucune banque : saisissez son code (les paramètres du greffe n'en donnent pas)."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var id = await geste.InsererAsync("v2.ENCAISSEMENT_EMIS_RATES", "ENCER_ID_ENCER", new Dictionary<string, object?>
        {
            ["ENCER_NUM_TITRE"] = titre, ["ENCER_DATE_CREATION"] = date!.Value, ["ENCER_MONTANT"] = decimal.Round(montant!.Value, 2),
            ["ENCER_RAISON_ECHEC"] = motif, ["ENCER_ID_CLIENT"] = client!.Value.Id, ["ENCER_ID_AFFAIRE"] = affaire!.Value, ["ENCER_ID_BANQUE"] = banque!.Value.Id,
        }, ct);
        var cle = id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Chèque perdu n° {titre} de {CriteresConsultation.Euros(montant)} enregistré (affaire {affaire}, {client.Value.Abrege}, banque {banque.Value.Code}).",
            [cle], new TraceGeste("encaissement", $"le chèque perdu n° {titre}", cle, "a cree", null,
                new { Titre = titre, Date = date, Montant = montant, Motif = motif, Client = client.Value.Abrege, Affaire = affaire, Banque = banque.Value.Code }));
    }

    /// <summary>Le motif obligatoire (cmdValider_Click :153-158, au mot près) et la longueur de RIG_DEV (150).</summary>
    private static void ControlerMotif(string motif, List<ChampEnErreur> erreurs)
    {
        if (string.IsNullOrWhiteSpace(motif)) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColMotif, "Le motif de la perte n'a pas été renseigné."));
        else if (motif.Length > 150) erreurs.Add(new ChampEnErreur(LecteurChequesPerdus.ColMotif, "Le motif de la perte : 150 caractères au plus."));
    }

    private sealed record ChequePerdu(int Id, string Titre, DateTime Date, decimal Montant, string? Motif, string Abrege, int? Affaire, string Banque);

    private static async Task<ChequePerdu?> LireAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids.Length != 1 || !int.TryParse(geste.Demande.Ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;
        await using var r = await geste.LireAsync("""
            SELECT e.ENCER_ID_ENCER, e.ENCER_NUM_TITRE, e.ENCER_DATE_CREATION, e.ENCER_MONTANT, e.ENCER_RAISON_ECHEC, e.ENCER_ID_AFFAIRE, c.Abrege, b.BANQU_CODE
            FROM v2.ENCAISSEMENT_EMIS_RATES AS e WITH (UPDLOCK, HOLDLOCK)
            LEFT JOIN rec.Client AS c ON c.Id = e.ENCER_ID_CLIENT LEFT JOIN v2.BANQUE AS b ON b.BANQU_ID_BANQU = e.ENCER_ID_BANQUE
            WHERE e.ENCER_ID_ENCER = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new ChequePerdu(id, FormeLigne.Texte(r, "ENCER_NUM_TITRE"), r.GetDateTime(2), CriteresConsultation.Decimal(r, "ENCER_MONTANT") ?? 0m,
            r.IsDBNull(4) ? null : r.GetString(4), FormeLigne.Texte(r, "Abrege"), r.IsDBNull(5) ? null : r.GetInt32(5), FormeLigne.Texte(r, "BANQU_CODE"));
    }

    /// <summary>« Imprimer la liste » (cmdImprimer_Click :35-144) : le document Word des lignes cochées, rangé en GED et posé dans la file.</summary>
    private static async Task<IssueGeste> ImprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser(ListeVide);
        if (EditionsEtatsV2.Entiers(geste.Demande.Ids) is not { } ids) return IssueGeste.Refuser("Un chèque perdu de la liste ne se lit pas : relisez la liste.");
        var francais = CultureInfo.GetCultureInfo("fr-FR");
        var lignes = new List<string[]>();
        // Des entiers relus ci-dessus : la liste IN ne porte aucun texte saisi.
        await using (var r = await geste.LireAsync($"""
            SELECT e.ENCER_NUM_TITRE, e.ENCER_DATE_CREATION, e.ENCER_MONTANT, e.ENCER_RAISON_ECHEC, c.Abrege, ISNULL(c.Nom, f.CFOUR_DESIGNATION) AS Nom, b.BANQU_CODE
            FROM v2.ENCAISSEMENT_EMIS_RATES AS e
            LEFT JOIN rec.Client AS c ON c.Id = e.ENCER_ID_CLIENT AND e.ENCER_ID_CLIENT <> 0
            LEFT JOIN v2.BANQUE AS b ON b.BANQU_ID_BANQU = e.ENCER_ID_BANQUE
            OUTER APPLY (SELECT TOP (1) cf.CFOUR_DESIGNATION FROM v2.COMPTA_LIGNE_ECRITURE AS l INNER JOIN v2.COMPTA_FOURNISSEUR AS cf ON cf.CFOUR_ID_CFOUR = l.CLECR_ID_CFOUR_LC
                         WHERE e.ENCER_ID_AFFAIRE IS NULL AND l.CLECR_ID_LIGNE_ECRITURE = e.ENCER_ID_CLECR) AS f
            WHERE e.ENCER_ID_ENCER IN ({string.Join(", ", ids)}) ORDER BY e.ENCER_ID_ENCER
            """, ct))
            while (await r.ReadAsync(ct))
                lignes.Add([FormeLigne.Texte(r, "ENCER_NUM_TITRE"), FormeLigne.Date(FormeLigne.DateDe(r, "ENCER_DATE_CREATION")),
                            (CriteresConsultation.Decimal(r, "ENCER_MONTANT") ?? 0m).ToString("N2", francais), FormeLigne.Texte(r, "ENCER_RAISON_ECHEC"),
                            FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "BANQU_CODE")]);
        if (lignes.Count != ids.Length) return IssueGeste.Refuser("Un chèque perdu de la liste n'est plus dans la base du greffe : relisez la liste.");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        var (duDefaut, auDefaut) = LecteurChequesPerdus.PeriodeParDefaut(geste.Maintenant);
        var du = CriteresConsultation.Date(valeurs.Critere(LecteurChequesPerdus.CritereDu)) ?? duDefaut;
        var au = CriteresConsultation.Date(valeurs.Critere(LecteurChequesPerdus.CritereAu)) ?? auDefaut;
        var titre = $"LISTE DES CHEQUES EMIS RATES DU {FormeLigne.Date(du)} AU {FormeLigne.Date(au)}";
        var document = DocumentWord.Paysage([titre], "", ["N° titre", "Date", "Montant", "Motif de la perte", "Client", "Nom client", "Compte"], lignes);
        var numero = await EcrivainListeDeliberes.RangerAsync(geste, document, $"Cheques-emis-rates-{geste.Maintenant:yyyyMMdd}.docx", ct);
        var idEdition = await EditionsV2.DemandeEditionAsync(geste, null, EditionsV2.SansParametre(titre, "FUSION_ASPOSE"), titre, null, null, null, null, ct,
            new Dictionary<string, object?>
            {
                ["DMNED_LIBELLE_SOURCE"] = "Chèques émis perdus", ["DMNED_PHASE_TRAITEMENT"] = "E", ["DMNED_NUM_DOCUMENT_EDITION"] = numero,
                ["DMNED_IMPRESSION"] = false,
            });
        var cle = EditionsV2.Texte(idEdition);
        var n = lignes.Count;
        return new IssueGeste.Fait($"« {titre} » ({n} chèque{(n > 1 ? "s" : "")}) : placée dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre} »", cle, "a cree", null, new { Document = titre, Cheques = n, File = "file des éditions" })], [cle])
            { Editions = [new EditionGeste(titre, "", "", "générée") { IdEdition = idEdition }] };
    }
}
