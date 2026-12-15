using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// LE FICHIER DE DONNÉES de la liste préparatoire à l'enrôlement (mode 4 de RIG v2, LISTE_PREP_ENROLEMENT, OPE_SELECT_PC.cs:2099-2170) : pour
/// un liquidateur, la page (EntetePage, PiedPage) et une ligne par PC de sa liste, que la fusion Word CLOT_LIST_PREP lit. Lot 18 du plan
/// plan-0b5d53ce (05/12/2026) : la liste sortait sans contenu, la fusion lisant un fichier que le socle n'écrivait pas.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - la page : OPE_SELECT_PC.cs:2111-2114 : « Liste des N dossiers de procédures collectives dont la clôture doit être examinée par le
///     tribunal. », un saut de ligne, « Liquidateur judiciaire : » et le NomComplet du liquidateur ; PiedPage vide ;
///   - la ligne : la classe sMemoryTraitementsMASSEClotPC (RIG\DLL\Processus\PROC_CLOT\PROC_CLOT\PROC_CLOT.cs:566-792), ses 11 propriétés
///     publiques, dans l'ordre de leur déclaration. NumInstance, Defendeurs et DateAudience valent « » : la liste ne crée ni instance ni
///     audience (instanceEnrolee et audcabSelected restent nuls, :600-634 et :1777) ;
///   - le XML : AsposeHelper.ToXML (Outils\AmiDLL\AmiAspose\AsposeHelper.cs:69-135) : la balise d'une ligne est le nom de sa classe, un
///     attribut par propriété publique non nulle, la valeur HTML-encodée (ObjectToXml, :102-128) ; les lignes vont sous
///     &lt;items name="sMemoryTraitementsMASSEClotPC"&gt;.
///   - les formules : DirigeantPC.NomDestinataire (JUDICIAIRE\DirigeantPC.cs:29-44), ProcedureCollective.ListeDirigeantsPC (:1024-1040 :
///     sans suppression, civilité non nulle, par DRGPC_NUM_ORDRE), AdresseBase.AdresseComplete (ADRESSE\AdresseBase.cs:918-925 et :935-990 :
///     une ligne, séparateur espace), MandatairePC.NomComplet (JUDICIAIRE\MandatairePC.cs:28-31), Juge.NomComplet (JUDICIAIRE\Juge.cs:30),
///     Outils.FormerNomComplet (Outils.cs:663-669), les liquidateurs (ProcedureCollective.cs:2528-2531, sans filtre de mission, comme RIG v2),
///     les juges JC puis JCT en mission (ProcedureCollective.cs:2227-2238), les PC jointes (:1803-1860 : PRCLL_ID_PRCLL_PC_JOINTE),
///     la limite (le dernier 4CLO, LimiteCloture : PROC_CLOT.cs:646-664, colLimiteExamen : OPE_SELECT_PC.cs:675).
/// Le texte des noms est celui de RIG v2 : l'abrégé d'édition de la civilité (table CIVILITE), pas son code.
/// </summary>
internal static class ListePreparatoireXmlV2
{
    /// <summary>La balise d'une ligne : le nom de la classe C# de RIG v2 (PROC_CLOT.cs:566).</summary>
    internal const string NomLigne = "sMemoryTraitementsMASSEClotPC";

    /// <summary>Les fonctions de mandataire rendues dans Liquidateurs (ProcedureCollective.cs:2528-2531 : « LIQ/LQJ/RDC/MDJ/MJ »).</summary>
    private const string FonctionsLiquidateurs = "'LIQ', 'LQJ', 'RDC', 'MDJ', 'MJ'";

    /// <summary>
    /// Le XML de la liste d'un liquidateur : la page, puis une ligne par PC de <paramref name="idsPc"/>, dans cet ordre (celui de la liste
    /// de RIG v2 : numéro de PC puis date limite, OPE_SELECT_PC.cs:2111-2119). <see cref="EditionsV2.FluxAsync"/> le range dans la GED.
    /// </summary>
    internal static async Task<string> XmlAsync(GesteEnCours geste, string liquidateur, IReadOnlyList<int> idsPc, CancellationToken ct)
    {
        var page = new List<(string Cle, string Valeur)>
        {
            ("EntetePage", $"Liste des {idsPc.Count} dossiers de procédures collectives dont la clôture doit être examinée par le tribunal.\r\n" +
                           $"Liquidateur judiciaire : {liquidateur}"),
            ("PiedPage", ""),
        };
        var lignes = new List<IReadOnlyList<(string Nom, string Valeur)>>();
        foreach (var id in idsPc) lignes.Add(await LigneAsync(geste, id, ct));
        return EditionsV2.XmlListeAspose(page, lignes, NomLigne);
    }

    // fix-ok: ajout, pas un correctif -- lot 36 (plan-0b5d53ce, 08/12/2026) : le fichier de données du RÉCAPITULATIF des enrôlements (CLOT_RECAP),
    // que l'en-tête d'EcritureCloture.EnrolerAsync nommait « NON REPRIS » : la même ligne, avec l'instance enrôlée.
    /// <summary>
    /// Le XML du RÉCAPITULATIF des enrôlements (RecapitulatifSaisine, OPE_SELECT_PC.cs:2350-2377, modes 1 et 2) : la page -- « Résumé des N
    /// enrôlements sur Saisine d'Office réalisés. » (deux espaces, le texte de RIG v2 pour les deux modes) et le pied, CiviliteNom de l'agent
    /// (Utilisateur.cs:102 : UTLST_CIVILITE et UTLST_NOM, soc.Compte) -- puis une ligne par enrôlement, la même que la liste préparatoire avec
    /// l'instance : NumInstance (son n° de rôle), Defendeurs (« - » et le NomComplet de chaque défendeur, Partie.cs:329-336 : l'abrégé de la
    /// civilité devant, sauf PM et ND) et DateAudience (« jj/mm/aaaa à HH:mm » de l'audience de son premier appel, vide sans appel, PROC_CLOT.cs:710-717).
    /// </summary>
    internal static async Task<string> XmlRecapitulatifAsync(GesteEnCours geste, IReadOnlyList<(int Pc, int Instance)> enroles, CancellationToken ct)
    {
        var pied = "";
        await using (var r = await geste.LireAsync("SELECT Civilite, Nom FROM soc.Compte WHERE Id = @id", ct, new SqlParameter("@id", geste.Agent.Id)))
            if (await r.ReadAsync(ct)) pied = string.Concat(Lire(r, "Civilite") ?? "", " ", Lire(r, "Nom") ?? "");
        var page = new List<(string Cle, string Valeur)>
        {
            ("EntetePage", $"Résumé des {enroles.Count}  enrôlements sur Saisine d'Office réalisés."),
            ("PiedPage", pied),
        };
        var lignes = new List<IReadOnlyList<(string Nom, string Valeur)>>();
        foreach (var (pc, instance) in enroles) lignes.Add(await LigneAsync(geste, pc, ct, instance));
        return EditionsV2.XmlListeAspose(page, lignes, NomLigne);
    }

    /// <summary>Les 11 attributs d'une PC, dans l'ordre de la classe sMemoryTraitementsMASSEClotPC de RIG v2 ; avec <paramref name="idInstance"/>,
    /// ceux de son instance enrôlée (NumInstance, Defendeurs, DateAudience : le récapitulatif).</summary>
    private static async Task<IReadOnlyList<(string Nom, string Valeur)>> LigneAsync(GesteEnCours geste, int idPc, CancellationToken ct, int? idInstance = null)
    {
        // NumPC, NomAffaire et la PC principale : la PC à laquelle celle-ci est jointe (GetPCPrincipale, ProcedureCollective.cs:1809-1821).
        string numero = "", nomAffaire = "";
        string? principale = null;
        await using (var r = await geste.LireAsync("""
            SELECT p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, pp.PRCLL_NUM_PC AS NumPrincipale
            FROM v2.PROCEDURE_COLLECTIVE AS p LEFT JOIN v2.PROCEDURE_COLLECTIVE AS pp ON pp.PRCLL_ID_PRCLL = p.PRCLL_ID_PRCLL_PC_JOINTE
            WHERE p.PRCLL_ID_PRCLL = @id
            """, ct, new SqlParameter("@id", idPc)))
            if (await r.ReadAsync(ct))
            {
                numero = Lire(r, "PRCLL_NUM_PC")?.Trim() ?? "";
                nomAffaire = Lire(r, "PRCLL_NOM_AFFAIRE")?.Trim() ?? "";
                principale = Lire(r, "NumPrincipale")?.Trim();
            }

        // Les dirigeants en ordre de DRGPC_NUM_ORDRE (ListeDirigeantsPC) : leur nom et l'identifiant de leur adresse, lus d'abord.
        var dirigeants = new List<(string Nom, int? IdAdresse)>();
        await using (var r = await geste.LireAsync($"""
            SELECT d.DRGPC_CIVILITE, d.DRGPC_NOM_USAGE, d.DRGPC_PRENOMS, d.DRGPC_DENOMINATION, d.DRGPC_ID_ADRBS, {AbregeCivilite("d.DRGPC_CIVILITE")} AS Abrege
            FROM v2.DIRIGEANT_PC AS d
            WHERE d.DRGPC_ID_PRCLL = @id AND d.DRGPC_CIVILITE IS NOT NULL
            ORDER BY d.DRGPC_NUM_ORDRE
            """, ct, new SqlParameter("@id", idPc)))
            while (await r.ReadAsync(ct))
                dirigeants.Add((NomDestinataireDirigeant(Lire(r, "DRGPC_CIVILITE"), Lire(r, "Abrege"), Lire(r, "DRGPC_DENOMINATION"),
                                                         Lire(r, "DRGPC_NOM_USAGE"), Lire(r, "DRGPC_PRENOMS")),
                                r["DRGPC_ID_ADRBS"] is DBNull ? (int?)null : Convert.ToInt32(r["DRGPC_ID_ADRBS"], CultureInfo.InvariantCulture)));

        // Leur adresse sur une ligne (DirigeantPC.Adresse absente : « <ADRESSE NON CONNUE> », comme RIG v2).
        var adressesDir = new List<string>();
        foreach (var (_, idAdresse) in dirigeants)
        {
            var adresse = idAdresse is { } a ? await EditionsEvenement.AdresseSurUneLigneAsync(geste, a, ct) : null;
            adressesDir.Add("- " + (adresse ?? "<ADRESSE NON CONNUE>"));
        }

        // Les liquidateurs et les autres mandataires de la PC (ListeMandatairesPC_PC_LiquidateursOuMandataires : toutes les missions).
        var liquidateurs = new List<string>();
        await using (var r = await geste.LireAsync($"""
            SELECT mp.MNDPC_CIVILITE, mp.MNDPC_NOM, mp.MNDPC_COMPLEMENT_NOM, {AbregeCivilite("mp.MNDPC_CIVILITE")} AS Abrege
            FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS mp ON mp.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
            WHERE g.GRRPC_ID_PRCLL = @id AND g.GRRPC_FONCTION_PC IN ({FonctionsLiquidateurs})
            ORDER BY g.GRRPC_FONCTION_PC DESC, g.GRRPC_NUM_ORDRE, g.GRRPC_ID_GRRPC
            """, ct, new SqlParameter("@id", idPc)))
            while (await r.ReadAsync(ct))
                liquidateurs.Add("- " + NomComplet(Lire(r, "MNDPC_CIVILITE"), Lire(r, "Abrege"), Lire(r, "MNDPC_NOM"), Lire(r, "MNDPC_COMPLEMENT_NOM")));

        // Les juges en mission : les JC, puis les JCT, chacun dans son ordre NUM_ORDRE (ListeJuges_PCFiltre("JC", false), puis "JCT").
        var juges = new List<(string Fonction, string Nom)>();
        await using (var r = await geste.LireAsync($"""
            SELECT ej.ETJCM_FONCTION_PC, j.JUG_CIVILITE, j.JUG_NOM, j.JUG_PRENOM, {AbregeCivilite("j.JUG_CIVILITE")} AS Abrege
            FROM v2.ETRE_JUGE_COMM AS ej JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
            WHERE ej.ETJCM_ID_PRCLL = @id AND ej.ETJCM_FONCTION_PC IN ('JC', 'JCT') AND ISNULL(ej.ETJCM_FIN_MISSION, 0) = 0
            ORDER BY ej.ETJCM_NUM_ORDRE, ej.ETJCM_ID_ETJCM
            """, ct, new SqlParameter("@id", idPc)))
            while (await r.ReadAsync(ct))
                juges.Add((Lire(r, "ETJCM_FONCTION_PC") ?? "", NomComplet(Lire(r, "JUG_CIVILITE"), Lire(r, "Abrege"), Lire(r, "JUG_NOM"), Lire(r, "JUG_PRENOM"))));
        var jugesCommissaires = juges.Where(j => j.Fonction == "JC").Concat(juges.Where(j => j.Fonction == "JCT")).Select(j => "- " + j.Nom);

        // Les PC jointes : la principale (« * ») puis celles qui lui sont jointes (ProcedureCollective.cs:1803-1860 ; « - » si aucune).
        var jointes = new List<string>();
        if (principale is not null) jointes.Add("* " + principale);
        await using (var r = await geste.LireAsync("""
            SELECT j.PRCLL_NUM_PC FROM v2.PROCEDURE_COLLECTIVE AS j
            WHERE j.PRCLL_ID_PRCLL_PC_JOINTE = @id ORDER BY j.PRCLL_ID_PRCLL
            """, ct, new SqlParameter("@id", idPc)))
            while (await r.ReadAsync(ct))
                jointes.Add("* " + (Lire(r, "PRCLL_NUM_PC")?.Trim() ?? ""));

        // La limite : le dernier 4CLO de la PC, sa date maxi, mini ou fixe (LimiteCloture, PROC_CLOT.cs:646-664 ; « dd/MM/yyyy »).
        var limite = "";
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) {LectureCloture.Limite} AS Limite FROM v2.EVENEMENT_PROCEDURE AS e
            WHERE e.EVNPR_ID_PRCLL = @id AND e.EVNPR_CODE_EVE_PRO LIKE '4CLO%'
            ORDER BY e.EVNPR_DATE DESC, e.EVNPR_ID_EVNPR DESC
            """, ct, new SqlParameter("@id", idPc)))
            if (await r.ReadAsync(ct) && FormeLigne.DateDe(r, "Limite") is { } date)
                limite = date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        // L'instance enrôlée (le récapitulatif) : son n° de rôle, ses défendeurs par ordre, l'audience de son premier appel.
        string numInstance = "", dateAudience = "";
        var defendeurs = new List<string>();
        if (idInstance is { } i)
        {
            await using (var r = await geste.LireAsync("""
                SELECT i.INSTN_NUM_ROLE, a.AUDNC_DATE, a.AUDNC_HEURE FROM v2.INSTANCE AS i
                OUTER APPLY (SELECT TOP (1) au.AUDNC_DATE, au.AUDNC_HEURE FROM v2.APPEL_AFFAIRE AS ap JOIN v2.AUDIENCE_CABINET AS au ON au.AUDNC_ID_ADNC = ap.APPAF_ID_ADNC
                             WHERE ap.APPAF_ID_INSTN = i.INSTN_ID_INSTN ORDER BY ap.APPAF_NUM_ORDRE, ap.APPAF_ID_APPAF) AS a
                WHERE i.INSTN_ID_INSTN = @i
                """, ct, new SqlParameter("@i", i)))
                if (await r.ReadAsync(ct))
                {
                    numInstance = Lire(r, "INSTN_NUM_ROLE")?.Trim() ?? "";
                    if (FormeLigne.DateDe(r, "AUDNC_DATE") is { } jour)
                        dateAudience = $"{jour.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} à {Convert.ToString(r["AUDNC_HEURE"], CultureInfo.InvariantCulture)?.Trim()}";
                }
            await using (var r = await geste.LireAsync($"""
                SELECT p.PRT_CIVILITE, p.PRT_DESIGNATION, {AbregeCivilite("p.PRT_CIVILITE")} AS Abrege FROM v2.PARTIE AS p
                WHERE p.PRT_ID_INSTN = @i AND p.PRT_QUALIF_PARTIE = 'F' ORDER BY p.PRT_NUM_ORDRE, p.PRT_ID_PRT
                """, ct, new SqlParameter("@i", i)))
                while (await r.ReadAsync(ct))
                {
                    var civ = Lire(r, "PRT_CIVILITE")?.Trim() ?? "";
                    var designation = Lire(r, "PRT_DESIGNATION")?.Trim() ?? "";
                    defendeurs.Add("- " + (civ is "" or "PM" or "ND" || Lire(r, "Abrege") is not { } abrege ? designation : $"{abrege.Trim()} {designation}".Trim()));
                }
        }

        // Les 11 propriétés, dans leur ordre de déclaration. Une chaîne vide s'écrit comme attribut vide (seul le null est omis, ObjectToXml).
        return
        [
            ("NumPC", numero),
            ("NomAffaire", nomAffaire),
            ("Dirigeants", string.Join("\r\n", dirigeants.Select(d => "- " + d.Nom))),
            ("AdressesDir", string.Join("\r\n", adressesDir)),
            ("PCJointes", jointes.Count == 0 ? "-" : string.Join("\r\n", jointes)),
            ("LimiteCloture", limite),
            ("NumInstance", numInstance),
            ("Defendeurs", string.Join("\r\n", defendeurs)),
            ("Liquidateurs", string.Join("\r\n", liquidateurs)),
            ("DateAudience", dateAudience),
            ("JugesCommissaires", string.Join("\r\n", jugesCommissaires)),
        ];
    }

    /// <summary>
    /// La sous-requête de l'abrégé d'édition d'une civilité (CIVILITE.R_CIVILITE_ABREGE_EDIT) : NULL si la civilité n'a pas de fiche, auquel cas
    /// <see cref="NomComplet"/> et <see cref="NomDestinataireDirigeant"/> reprennent le code, comme DirigeantPC.NomDestinataire (:36-40).
    /// </summary>
    internal static string AbregeCivilite(string colonneCivilite)
        => $"(SELECT TOP (1) cv.R_CIVILITE_ABREGE_EDIT FROM v2.CIVILITE AS cv WHERE cv.R_CIVILITE_VALEUR = {colonneCivilite})";

    /// <summary>
    /// Outils.FormerNomComplet (Outils.cs:663-669) : l'abrégé de la civilité, le nom, le complément (ou prénom), sans l'abrégé pour PM et ND.
    /// Sert au liquidateur (MandatairePC.NomComplet), au juge (Juge.NomComplet) et aux autres mandataires.
    /// </summary>
    internal static string NomComplet(string? civilite, string? abrege, string? nom, string? complement)
    {
        var civ = civilite ?? "";
        return civ is "PM" or "ND"
            ? $"{nom} {complement}".Trim()
            : $"{abrege ?? civ} {nom} {complement}".Trim();
    }

    /// <summary>
    /// DirigeantPC.NomDestinataire (JUDICIAIRE\DirigeantPC.cs:29-44) : pour une PM ou ND, sa dénomination, suivie de son nom d'usage et de ses
    /// prénoms s'ils diffèrent d'elle ; pour une personne physique, l'abrégé de civilité, le nom d'usage et les prénoms.
    /// </summary>
    internal static string NomDestinataireDirigeant(string? civilite, string? abrege, string? denomination, string? nomUsage, string? prenoms)
    {
        var civ = civilite ?? "";
        if (civ is "PM" or "ND")
        {
            var retour = denomination ?? "";
            var nomEtPrenoms = $"{nomUsage} {prenoms}".Trim();
            if (nomEtPrenoms != retour) retour += " " + nomEtPrenoms;
            return retour.Trim();
        }
        return $"{abrege ?? civ} {nomUsage} {prenoms}".Trim();
    }

    /// <summary>Une colonne en texte, NULL si la base la porte à NULL (et non un texte vide).</summary>
    private static string? Lire(SqlDataReader r, string colonne)
        => r[colonne] is DBNull ? null : Convert.ToString(r[colonne], CultureInfo.InvariantCulture);
}
