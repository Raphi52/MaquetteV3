using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES MOTS DIRECTEURS D'UNE PC ET D'UNE PREVENTION, COMME RIG v2 : ProcedureCollective.GenererMotDirecteur et EnregistrerMotDirecteur
/// (D:\RigApplication\Source\Outils\DLL\RigMetier\JUDICIAIRE\ProcedureCollective.cs:5626-5768), Prevention.GenererMotDirecteur et
/// EnregistrerMotDirecteur (Prevention.cs:2536-2694), sur la collection Mots du moteur des instances (MotsDirecteursV2.cs). RIG v2 les regenere
/// a la validation de l'etape de saisie (OPE_PROCEDURE_COLLECTIVE.cs:1240-1246, OPE_PREVENTION.cs:523-529), qui sert la creation (PROC_NPC,
/// PROC_NPC.Designer.cs:34-40) et la fiche (PROC_MPC). Lot 8 du plan-0b5d53ce (04/12/2026).
///
/// CE QUI EST EXTRAIT, dans l'ordre. PC : le numero (NP ; enuMotsNumProcedure n'est plus analyse, Mots.cs:170-172) ; le SIREN de l'entreprise
/// (SE) ; la chaine unique « DE » -- appelee AVANT les mots de la designation (:5642), elle n'en trouve aucun ; la designation (DE) ; le SIREN de
/// chaque autre debiteur qui a une entreprise et un dossier ou un non-inscrit (SE, ListeDebiteursPCAutres :2285-2297) ; le nom d'affaire (NA) --
/// avec un dossier RCS, suivi des enseigne, nom commercial et sigle de chaque etablissement qui a un type d'adresse (:5664-5677) -- puis sa
/// chaine unique ; chaque dirigeant qui a une civilite : nom d'usage, prenoms, patronyme s'il differe du nom d'usage (DI) ; chaque juge (JU,
/// Juge.NomComplet : abrege de civilite, nom, prenom, sans civilite pour PM et ND, Outils.cs:663-669), dans l'ordre de ListeJuges_PC
/// (:2170-2201 : chargement par fonction decroissante, puis renumerotation JCT/JC, puis JCS). Prevention : le numero (NV), le nom d'affaire (NA)
/// et le numero de nouveau ; le SIREN (SE) et la designation (DE) ; le nom d'affaire, le sigle de l'inscrit PM du dossier et, avec un dossier,
/// les enseigne et nom commercial des etablissements (PA) ; les chaines uniques DE et PA ; les dirigeants (DI). Les dates (DO, DS, DS2, DC, DSA,
/// DRP ; PO, PS, PC) et l'audience (DA) sont rangees a part ou ignorees : elles n'entrent pas dans la chaine.
/// CE QUI S'ECRIT : un enregistrement RIG_MOTS_DIRECTEUR_PCINST de la PC (MDPCI_ID_PRCLL) ou de la prevention (MDPCI_ID_PREVE). Neuf : la
/// chaine et les dates de la PC (ouverture, solution, solution 2, cloture, sauvegarde, retablissement professionnel) ou de la prevention
/// (ouverture, solution, solution 2, cloture, premiere audience). Existant : ses mots gardes, les nouveaux ajoutes une fois, les dates
/// reecrites (PC : les six ; prevention : ouverture, solution, cloture), et ses dates d'audience (RIG_MOTS_DIRECTEUR_DATE_AUDIENCE) supprimees.
/// Une date vide s'ecrit NULL : RIG v2 y range le 01/01/1800 de ToShortDateString, que DBDateTime tient pour nul (DBObject.cs:577-580, ToSQL
/// :538-540) -- mesure sur RIG_DEV le 04/12/2026 : 0 date au 01/01/1800 sur les 30 761 enregistrements de PC et de prevention.
/// Verifie mot pour mot sur RIG_DEV (banc EcransGeneresBaseCheck, PROC_MPC.gestes) : les PC 2026EX0008 (enseigne et nom commercial) et
/// 2025RJ0700 (dirigeant, juges JCT et JCS), la prevention 2026PR0056 (dirigeant, chaines DE et PA).
/// </summary>
internal static partial class MotsDirecteursV2
{
    /// <summary>L'enregistrement ecrit : son id, la chaine d'avant (null s'il est neuf) et celle d'apres.</summary>
    internal sealed record MotsEcrits(int Id, string? Avant, string Apres);

    /// <summary>Un dirigeant de la PC ou de la prevention (DIRIGEANT_PC).</summary>
    internal sealed record DirigeantMd(string? NomUsage, string? Prenoms, string? Patronyme);

    /// <summary>Ce que ProcedureCollective.GenererMotDirecteur lit de la PC ; <paramref name="Enseignes"/> = enseigne, nom commercial et sigle
    /// non vides des etablissements, dans l'ordre ; <paramref name="Juges"/> = leurs noms complets, dans l'ordre de ListeJuges_PC.</summary>
    internal sealed record EntreePc(string? Numero, string? Siren, string? Designation, IReadOnlyList<string> SirensAutres, bool AvecDossierRcs,
                                    string? NomAffaire, IReadOnlyList<string> Enseignes, IReadOnlyList<DirigeantMd> Dirigeants, IReadOnlyList<string> Juges);

    /// <summary>Ce que Prevention.GenererMotDirecteur lit de la prevention ; <paramref name="Enseignes"/> = enseigne et nom commercial non vides
    /// des etablissements, dans l'ordre.</summary>
    internal sealed record EntreePrevention(string? Numero, string? NomAffaire, string? Siren, string? Designation, bool AvecDossierRcs, string? Sigle,
                                            IReadOnlyList<string> Enseignes, IReadOnlyList<DirigeantMd> Dirigeants);

    /// <summary>La chaine MDPCI_MOTS que RIG v2 calcule pour la PC (ProcedureCollective.cs:5630-5690).</summary>
    internal static string CalculerPc(EntreePc e)
    {
        var mots = new List<Mot>();
        Extraire(mots, e.Numero, "NP");
        Extraire(mots, e.Siren, "SE");
        UneSeuleChaine(mots, "DE", null);
        Extraire(mots, e.Designation, "DE");
        foreach (var siren in e.SirensAutres) Extraire(mots, siren, "SE");
        var nom = e.AvecDossierRcs ? (e.NomAffaire ?? "") + string.Concat(e.Enseignes.Select(x => " " + x)) : e.NomAffaire;
        Extraire(mots, string.IsNullOrEmpty(nom) ? null : nom.Replace(".", "-", StringComparison.Ordinal), "NA");
        UneSeuleChaine(mots, "NA", null);
        Dirigeants(mots, e.Dirigeants);
        foreach (var juge in e.Juges) Extraire(mots, juge, "JU");
        return Chaine(mots);
    }

    /// <summary>La chaine MDPCI_MOTS que RIG v2 calcule pour la prevention (Prevention.cs:2540-2597).</summary>
    internal static string CalculerPrevention(EntreePrevention e)
    {
        var mots = new List<Mot>();
        Extraire(mots, e.Numero, "NV");
        Extraire(mots, string.IsNullOrEmpty(e.NomAffaire) ? null : e.NomAffaire.Replace(".", "-", StringComparison.Ordinal), "NA");
        // UneSeuleChaine("NI") (:2543) : une prevention n'a aucun mot NI. Le numero, de nouveau (:2548), n'entre qu'une fois dans la chaine.
        Extraire(mots, e.Numero, "NV");
        Extraire(mots, e.Siren, "SE");
        Extraire(mots, e.Designation, "DE");
        var nom = ((e.NomAffaire ?? "") + " " + (e.AvecDossierRcs ? e.Sigle ?? "" : "")).Trim();
        if (e.AvecDossierRcs) nom += string.Concat(e.Enseignes.Select(x => " " + x));
        Extraire(mots, nom.Replace(".", "-", StringComparison.Ordinal), "PA");
        UneSeuleChaine(mots, "DE", null);
        UneSeuleChaine(mots, "PA", null);
        Dirigeants(mots, e.Dirigeants);
        return Chaine(mots);
    }

    // Les dirigeants (ProcedureCollective.cs:5680-5687, Prevention.cs:2583-2591) : nom d'usage, prenoms, patronyme s'il differe du nom d'usage.
    private static void Dirigeants(List<Mot> mots, IReadOnlyList<DirigeantMd> dirigeants)
    {
        foreach (var d in dirigeants)
        {
            Extraire(mots, d.NomUsage, "DI");
            Extraire(mots, d.Prenoms, "DI");
            if (!string.IsNullOrEmpty(d.Patronyme) && d.Patronyme.Trim() != (d.NomUsage ?? "").Trim()) Extraire(mots, d.Patronyme.Trim(), "DI");
        }
    }

    // ------------------------------------------------------------ LA LECTURE ET L'ECRITURE

    /// <summary>Calcule et enregistre les mots directeurs de la PC <paramref name="idPc"/> dans la transaction du geste.</summary>
    internal static async Task<MotsEcrits> GenererPcAsync(GesteEnCours geste, int idPc, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct);
        string C(string nom) => colonnes.Contains(nom) ? $"p.{nom}" : $"NULL AS {nom}";
        string numero = "", nomAffaire = "";
        int? entreprise = null;
        var avecDossier = false;
        var dates = new Dictionary<string, object?>(StringComparer.Ordinal);
        await using (var r = await geste.LireAsync($"""
            SELECT p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, {C("PRCLL_ID_RPRTR")}, {C("PRCLL_ID_DSRCS")}, {C("PRCLL_DATE_OUVERTURE")}, {C("PRCLL_DATE_SOLUTION")},
                   {C("PRCLL_DATE_SOLUTION_2")}, {C("PRCLL_DATE_CLOTURE")}, {C("PRCLL_DATE_SAUVEGARDE")}, {C("PRCLL_DATE_RETABL_PROF")}
            FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @id
            """, ct, new SqlParameter("@id", idPc)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"PC {idPc} introuvable pour ses mots directeurs.");
            numero = FormeLigne.Texte(r, "PRCLL_NUM_PC");
            nomAffaire = FormeLigne.Texte(r, "PRCLL_NOM_AFFAIRE");
            entreprise = r["PRCLL_ID_RPRTR"] is DBNull ? null : Convert.ToInt32(r["PRCLL_ID_RPRTR"], CultureInfo.InvariantCulture);
            avecDossier = r["PRCLL_ID_DSRCS"] is not DBNull;
            foreach (var (md, pc) in new[] { ("MDPCI_PCDATE_OUV", "PRCLL_DATE_OUVERTURE"), ("MDPCI_PCDATE_SOL", "PRCLL_DATE_SOLUTION"),
                                             ("MDPCI_PCDATE_SOL2", "PRCLL_DATE_SOLUTION_2"), ("MDPCI_PCDATE_CLOT", "PRCLL_DATE_CLOTURE"),
                                             ("MDPCI_PCDATE_SAUV", "PRCLL_DATE_SAUVEGARDE"), ("MDPCI_PCDATE_RETABL_PROF", "PRCLL_DATE_RETABL_PROF") })
                dates[md] = FormeLigne.DateDe(r, pc);
        }
        var (siren, designation) = await EntrepriseAsync(geste, entreprise, ct);

        var autres = new List<string>();
        var colAutres = await EditionsV2.ColonnesAsync(geste, "v2.DEBITEUR_AUTRE", ct);
        if (colAutres.Contains("DBTAT_ID_PRCLL") && colAutres.Contains("DBTAT_ID_RPRTR"))
        {
            var lien = string.Join(" OR ", new[] { "DBTAT_ID_DSRCS", "DBTAT_ID_NINSC" }.Where(colAutres.Contains).Select(c => $"a.{c} IS NOT NULL"));
            await using var r = await geste.LireAsync($"""
                SELECT e.Siren FROM v2.DEBITEUR_AUTRE AS a JOIN rec.Entreprise AS e ON e.Id = a.DBTAT_ID_RPRTR
                WHERE a.DBTAT_ID_PRCLL = @id{(lien.Length > 0 ? $" AND ({lien})" : "")}
                ORDER BY {string.Join(", ", new[] { "DBTAT_NUM_ORDRE", "DBTAT_ID_DBTAT" }.Where(colAutres.Contains).Select(c => "a." + c).DefaultIfEmpty("a.DBTAT_ID_RPRTR"))}
                """, ct, new SqlParameter("@id", idPc));
            while (await r.ReadAsync(ct)) autres.Add(FormeLigne.Texte(r, "Siren"));
        }
        var enseignes = await EnseignesAsync(geste, "ETBPC_ID_PRCLL", idPc, ["ETBPC_ENSEIGNE", "ETBPC_NOM_COMMERCIAL", "ETBPC_SIGLE"], ct);
        var dirigeants = await DirigeantsAsync(geste, "DRGPC_ID_PRCLL", idPc, ct);
        var juges = await JugesAsync(geste, idPc, ct);

        var mots = CalculerPc(new EntreePc(numero, siren, designation, autres, avecDossier, nomAffaire, enseignes, dirigeants, juges));
        return await EnregistrerAsync(geste, "MDPCI_ID_PRCLL", idPc, mots, dates, dates.Keys.ToArray(), ct);
    }

    /// <summary>Calcule et enregistre les mots directeurs de la prevention <paramref name="idPrevention"/> dans la transaction du geste.</summary>
    internal static async Task<MotsEcrits> GenererPreventionAsync(GesteEnCours geste, int idPrevention, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.PREVENTION", ct);
        string C(string nom) => colonnes.Contains(nom) ? $"p.{nom}" : $"NULL AS {nom}";
        string numero = "", nomAffaire = "";
        int? entreprise = null, dossier = null;
        var dates = new Dictionary<string, object?>(StringComparer.Ordinal);
        await using (var r = await geste.LireAsync($"""
            SELECT p.PREVE_NUM_PRV, {C("PREVE_NOM_AFFAIRE")}, {C("PREVE_ID_RPRTR")}, {C("PREVE_ID_DSRCS")}, {C("PREVE_DATE_OUVERTURE")},
                   {C("PREVE_DATE_SOLUTION")}, {C("PREVE_DATE_SOLUTION_2")}, {C("PREVE_DATE_CLOTURE")}, {C("PREVE_DATE_PAUD")}
            FROM v2.PREVENTION AS p WHERE p.PREVE_ID_PREVE = @id
            """, ct, new SqlParameter("@id", idPrevention)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Prévention {idPrevention} introuvable pour ses mots directeurs.");
            numero = FormeLigne.Texte(r, "PREVE_NUM_PRV");
            nomAffaire = FormeLigne.Texte(r, "PREVE_NOM_AFFAIRE");
            entreprise = r["PREVE_ID_RPRTR"] is DBNull ? null : Convert.ToInt32(r["PREVE_ID_RPRTR"], CultureInfo.InvariantCulture);
            dossier = r["PREVE_ID_DSRCS"] is DBNull ? null : Convert.ToInt32(r["PREVE_ID_DSRCS"], CultureInfo.InvariantCulture);
            foreach (var (md, pv) in new[] { ("MDPCI_PCDATE_OUV", "PREVE_DATE_OUVERTURE"), ("MDPCI_PCDATE_SOL", "PREVE_DATE_SOLUTION"),
                                             ("MDPCI_PCDATE_SOL2", "PREVE_DATE_SOLUTION_2"), ("MDPCI_PCDATE_CLOT", "PREVE_DATE_CLOTURE"),
                                             ("MDPCI_DATE_AUD", "PREVE_DATE_PAUD") })
                dates[md] = FormeLigne.DateDe(r, pv);
        }
        var (siren, designation) = await EntrepriseAsync(geste, entreprise, ct);
        // Le sigle de l'inscrit PM du dossier (dossierRCS.InscritPM.INSPM_SIGLE, :2569-2570).
        string? sigle = null;
        if (dossier is { } d && (await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PM", ct)) is var pm && pm.Contains("INSPM_ID_DSRCS") && pm.Contains("INSPM_SIGLE"))
            await using (var r = await geste.LireAsync("SELECT TOP (1) INSPM_SIGLE FROM v2.INSCRIT_PM WHERE INSPM_ID_DSRCS = @d ORDER BY INSPM_ID_INSPM", ct,
                             new SqlParameter("@d", d)))
                if (await r.ReadAsync(ct)) sigle = FormeLigne.Texte(r, "INSPM_SIGLE");
        var enseignes = await EnseignesAsync(geste, "ETBPC_ID_PREVE", idPrevention, ["ETBPC_ENSEIGNE", "ETBPC_NOM_COMMERCIAL"], ct);
        var dirigeants = await DirigeantsAsync(geste, "DRGPC_ID_PREVE", idPrevention, ct);

        var mots = CalculerPrevention(new EntreePrevention(numero, nomAffaire, siren, designation, dossier is not null, sigle, enseignes, dirigeants));
        // Un enregistrement existant ne recoit que les dates des mots « PO », « PS » et « PC » (Prevention.cs:2661-2666).
        return await EnregistrerAsync(geste, "MDPCI_ID_PREVE", idPrevention, mots, dates, ["MDPCI_PCDATE_OUV", "MDPCI_PCDATE_SOL", "MDPCI_PCDATE_CLOT"], ct);
    }

    private static async Task<(string? Siren, string? Designation)> EntrepriseAsync(GesteEnCours geste, int? entreprise, CancellationToken ct)
    {
        if (entreprise is not { } e) return (null, null);
        await using var r = await geste.LireAsync("SELECT Siren, Denomination FROM rec.Entreprise WHERE Id = @e", ct, new SqlParameter("@e", e));
        return await r.ReadAsync(ct) ? (FormeLigne.Texte(r, "Siren"), FormeLigne.Texte(r, "Denomination")) : (null, null);
    }

    // Les etablissements qui ont un type d'adresse (ListeEtablissementsPC, ProcedureCollective.cs:945-951, Prevention.cs:839-846 ; une chaine vide
    // est nulle pour RIG v2, DBObject.cs:158-166), par numero d'ordre : leurs colonnes non vides, dans l'ordre.
    private static async Task<List<string>> EnseignesAsync(GesteEnCours geste, string lien, int id, string[] colonnes, CancellationToken ct)
    {
        var col = await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT_PC", ct);
        var lues = colonnes.Where(col.Contains).ToArray();
        var liste = new List<string>();
        if (!col.Contains(lien) || !col.Contains("ETBPC_TYPE_ADRESSE") || lues.Length == 0) return liste;
        await using var r = await geste.LireAsync($"""
            SELECT {string.Join(", ", lues)} FROM v2.ETABLISSEMENT_PC
            WHERE {lien} = @id AND ISNULL(ETBPC_TYPE_ADRESSE, '') <> '' ORDER BY ETBPC_NUM_ORDRE, ETBPC_ID_ETBPC
            """, ct, new SqlParameter("@id", id));
        while (await r.ReadAsync(ct))
            foreach (var c in lues)
                if (FormeLigne.Texte(r, c) is { Length: > 0 } t) liste.Add(t);
        return liste;
    }

    // Les dirigeants qui ont une civilite, par numero d'ordre (ListeDirigeantsPC, ProcedureCollective.cs:1024-1039, Prevention.cs:913-920).
    private static async Task<List<DirigeantMd>> DirigeantsAsync(GesteEnCours geste, string lien, int id, CancellationToken ct)
    {
        var col = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PC", ct);
        var liste = new List<DirigeantMd>();
        if (!col.Contains(lien)) return liste;
        string C(string nom) => col.Contains(nom) ? nom : $"NULL AS {nom}";
        await using var r = await geste.LireAsync($"""
            SELECT {C("DRGPC_NOM_USAGE")}, {C("DRGPC_PRENOMS")}, {C("DRGPC_PATRONYME")} FROM v2.DIRIGEANT_PC
            WHERE {lien} = @id{(col.Contains("DRGPC_CIVILITE") ? " AND ISNULL(DRGPC_CIVILITE, '') <> ''" : "")}
            ORDER BY {(col.Contains("DRGPC_NUM_ORDRE") ? "DRGPC_NUM_ORDRE, " : "")}DRGPC_ID_DRGPC
            """, ct, new SqlParameter("@id", id));
        while (await r.ReadAsync(ct))
            liste.Add(new DirigeantMd(FormeLigne.Texte(r, "DRGPC_NOM_USAGE"), FormeLigne.Texte(r, "DRGPC_PRENOMS"), FormeLigne.Texte(r, "DRGPC_PATRONYME")));
        return liste;
    }

    // Les juges de la PC dans l'ordre de ListeJuges_PC (ProcedureCollective.cs:2170-2219) : charges par fonction decroissante, numero d'ordre et
    // id ; renumerotes ceux dont la fonction est dans « JCT/JC » (en mission puis non), puis ceux dont elle est dans « JCS » (a partir de 1) ;
    // ranges par numero d'ordre (tri stable). Leur nom complet : Juge.NomComplet (Outils.FormerNomComplet, Outils.cs:663-669).
    private static async Task<List<string>> JugesAsync(GesteEnCours geste, int idPc, CancellationToken ct)
    {
        var col = await EditionsV2.ColonnesAsync(geste, "v2.ETRE_JUGE_COMM", ct);
        var juges = new List<(string Fonction, bool Fin, int Ordre, string Nom)>();
        if (!col.Contains("ETJCM_ID_PRCLL") || !col.Contains("ETJCM_FONCTION_PC")) return [];
        var jug = await EditionsV2.ColonnesAsync(geste, "v2.JUGE", ct);
        var civilites = (await EditionsV2.ColonnesAsync(geste, "v2.CIVILITE", ct)).Contains("R_CIVILITE_ABREGE_EDIT") && jug.Contains("JUG_CIVILITE");
        await using (var r = await geste.LireAsync($"""
            SELECT j.ETJCM_FONCTION_PC, {(col.Contains("ETJCM_FIN_MISSION") ? "ISNULL(CONVERT(int, j.ETJCM_FIN_MISSION), 0)" : "0")} AS Fin,
                   {(col.Contains("ETJCM_NUM_ORDRE") ? "ISNULL(j.ETJCM_NUM_ORDRE, 0)" : "0")} AS Ordre,
                   {(jug.Contains("JUG_CIVILITE") ? "g.JUG_CIVILITE" : "CAST(NULL AS varchar(10)) AS JUG_CIVILITE")}, g.JUG_NOM,
                   {(jug.Contains("JUG_PRENOM") ? "g.JUG_PRENOM" : "CAST(NULL AS varchar(10)) AS JUG_PRENOM")},
                   {(civilites ? "(SELECT TOP (1) cv.R_CIVILITE_ABREGE_EDIT FROM v2.CIVILITE AS cv WHERE cv.R_CIVILITE_VALEUR = g.JUG_CIVILITE)" : "CAST(NULL AS varchar(10))")} AS Abrege
            FROM v2.ETRE_JUGE_COMM AS j JOIN v2.JUGE AS g ON g.JUG_ID_JUG = j.ETJCM_ID_JUG
            WHERE j.ETJCM_ID_PRCLL = @pc AND ISNULL(j.ETJCM_FONCTION_PC, '') <> ''
            ORDER BY j.ETJCM_FONCTION_PC DESC, {(col.Contains("ETJCM_NUM_ORDRE") ? "j.ETJCM_NUM_ORDRE, " : "")}j.ETJCM_ID_ETJCM
            """, ct, new SqlParameter("@pc", idPc)))
            while (await r.ReadAsync(ct))
            {
                var civilite = FormeLigne.Texte(r, "JUG_CIVILITE");
                var nom = civilite is "PM" or "ND"
                    ? $"{FormeLigne.Texte(r, "JUG_NOM")} {FormeLigne.Texte(r, "JUG_PRENOM")}".Trim()
                    : $"{FormeLigne.Texte(r, "Abrege")} {FormeLigne.Texte(r, "JUG_NOM")} {FormeLigne.Texte(r, "JUG_PRENOM")}".Trim();
                juges.Add((FormeLigne.Texte(r, "ETJCM_FONCTION_PC"), r.GetInt32(r.GetOrdinal("Fin")) != 0,
                           Convert.ToInt32(r["Ordre"], CultureInfo.InvariantCulture), nom));
            }
        var ordres = juges.Select(j => j.Ordre).ToArray();
        foreach (var filtre in new[] { "JCT/JC", "JCS" })
        {
            var n = 1;
            foreach (var fin in new[] { false, true })
                for (var i = 0; i < juges.Count; i++)
                    if (juges[i].Fin == fin && filtre.Contains(juges[i].Fonction, StringComparison.Ordinal)) ordres[i] = n++;
        }
        return juges.Select((j, i) => (j.Nom, Ordre: ordres[i])).OrderBy(x => x.Ordre).Select(x => x.Nom).ToList();
    }

    /// <summary>EnregistrerMotDirecteur (ProcedureCollective.cs:5701-5768, Prevention.cs:2608-2694) : l'enregistrement de la PC ou de la
    /// prevention complete ou cree.</summary>
    private static async Task<MotsEcrits> EnregistrerAsync(GesteEnCours geste, string lien, int id, string mots, Dictionary<string, object?> dates,
                                                       string[] datesReecrites, CancellationToken ct)
    {
        var col = await EditionsV2.ColonnesAsync(geste, "v2.RIG_MOTS_DIRECTEUR_PCINST", ct);
        int? existant = null;
        string? anciens = null;
        await using (var r = await geste.LireAsync($"SELECT TOP (1) MDPCI_ID_MDPCI, MDPCI_MOTS FROM v2.RIG_MOTS_DIRECTEUR_PCINST WHERE {lien} = @id ORDER BY MDPCI_ID_MDPCI",
                         ct, new SqlParameter("@id", id)))
            if (await r.ReadAsync(ct)) { existant = r.GetInt32(0); anciens = FormeLigne.Texte(r, "MDPCI_MOTS"); }
        if (existant is { } e)
        {
            // Ses mots gardes, les nouveaux ajoutes une fois (:5716-5744) ; les dates reecrites ; ses dates d'audience supprimees.
            var complete = (anciens ?? "") + " ";
            foreach (var mot in mots.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (!complete.Contains(mot + " ", StringComparison.Ordinal)) complete += (complete.EndsWith(' ') ? "" : " ") + mot + " ";
            var avant = anciens;
            mots = complete.Trim();
            var reecrites = datesReecrites.Where(col.Contains).ToArray();
            await geste.EcrireAsync($"UPDATE v2.RIG_MOTS_DIRECTEUR_PCINST SET MDPCI_MOTS = @m{string.Concat(reecrites.Select(c => $", {c} = @{c}"))} WHERE MDPCI_ID_MDPCI = @e",
                ct, [new SqlParameter("@m", mots), new SqlParameter("@e", e),
                     .. reecrites.Select(c => new SqlParameter("@" + c, System.Data.SqlDbType.DateTime) { Value = dates[c] ?? DBNull.Value })]);
            if ((await EditionsV2.ColonnesAsync(geste, "v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE", ct)).Contains("MDAUD_ID_MDPCI"))
                await geste.EcrireAsync("DELETE FROM v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE WHERE MDAUD_ID_MDPCI = @e", ct, new SqlParameter("@e", e));
            return new MotsEcrits(e, avant ?? "", mots);
        }
        var valeurs = new Dictionary<string, object?>(StringComparer.Ordinal) { [lien] = id, ["MDPCI_MOTS"] = mots };
        foreach (var (c, v) in dates)
            if (col.Contains(c)) valeurs[c] = v;
        return new MotsEcrits(await geste.InsererAsync("v2.RIG_MOTS_DIRECTEUR_PCINST", "MDPCI_ID_MDPCI", valeurs, ct), null, mots);
    }
}
