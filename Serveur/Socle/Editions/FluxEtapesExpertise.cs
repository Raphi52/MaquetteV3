using System.Globalization;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES ETAPES DE L'EXPERTISE ET DES ACTES RARES (lot 13 du plan-9ec7f16d, 23/12/2026) : la mesure d'instruction, ses experts et ses comptes (EDIT_MESUR), la decision d'un
/// avis d'appel (EDIT_LDEC), le casier judiciaire (EDIT_CJ), le certificat de paiement en ligne (EDIT_RECU) et le motif d'une reclamation du juge des RCS (EDIT_INS). Suite de
/// <see cref="ExtractionJudiciaire"/>, memes regles : chaque ULT portee de sa definition M_ULT, et L'ORDRE des lignes d'un sequenceur de celle de DICO_CHEMIN (DCCHM_TRIER), relues
/// dans RIG_DEV le 23/12/2026 : 2F3 (comptes) par type d'operation puis date, 2F5 (dernier compte) par date decroissante, 2F4 (experts) par numero d'ordre, 2F7 (dernier expert) a
/// rebours, 2F1 (evenements) par leur date, 2P1 / 2RA / 2RB (organes) par date de debut puis numero d'ordre.
/// </summary>
internal sealed partial class ExtractionJudiciaire
{
    // ------------------------------------------------------------------------------------------------------------- LA MESURE

    /// <summary>L'expertise d'une edition : celle dont elle est la source, sinon celle de son evenement (le script « TB_EDITION » d'EDIT0 : 2F = EVNPR_ID_MSINS de 2V), sinon 2F.</summary>
    public async Task<int?> MesureAsync(int? idEvenement)
        => await EntierAsync("SELECT EVNPR_ID_MSINS FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @id", idEvenement)
           ?? await SourceAsync("SELECT TOP (1) MSINS_ID_MSINS FROM v2.MESURE WHERE MSINS_NUMERO_SOURCE = @s", "2F", "MESURE");

    /// <summary>Etape « Mesure » (MES2) : la mesure (2F), son juge (2F2), son expert actif (2F4), le dernier designe (2F7), l'expert remplace, tous, et la decision qui l'ordonne (2F6).</summary>
    public async Task MesureDInstructionAsync(int? idMesure)
    {
        var etape = Flux.Etape("Mesure");
        if (idMesure is not int id || await Ligne("""
                SELECT m.MSINS_ID_MSINS, m.MSINS_NUM_MESURE, m.MSINS_INFORMATIONS, m.MSINS_TYPE_MESURE, m.MSINS_DATE_LIM_DEPOT_RAPPORT, j.JUG_ID_JUG, j.JUG_CIVILITE, j.JUG_NOM, j.JUG_PRENOM,
                       d.DCJDC_ID_DCJDC, d.DCJDC_DATE, d.DCJDC_DATE_PREVUE
                FROM v2.MESURE AS m LEFT JOIN v2.JUGE AS j ON j.JUG_ID_JUG = m.MSINS_ID_JUG LEFT JOIN v2.DECISION_JUDICIAIRE AS d ON d.DCJDC_ID_DCJDC = m.MSINS_ID_DCJDC WHERE m.MSINS_ID_MSINS = @m
                """, ("@m", id)) is not { } m) return;
        etape.Operation("Mesure").Ult("2F - mesure", T(m, "MSINS_ID_MSINS")).Ult("Num mesure", T(m, "MSINS_NUM_MESURE")).Ult("Informations", T(m, "MSINS_INFORMATIONS"))
            .Ult("Type mesure", T(m, "MSINS_TYPE_MESURE")).Ult("Date limite dépôt rapport", T(m, "MSINS_DATE_LIM_DEPOT_RAPPORT"));
        if (m["JUG_ID_JUG"] is int)
            etape.Operation("Juge").Ult("ID_JUG : id juge", T(m, "JUG_ID_JUG")).Ult("Civilite", await Reference("CIVILITE", "CIVILITE", T(m, "JUG_CIVILITE"))).Ult("Nom", T(m, "JUG_NOM"))
                .Ult("Prenom", T(m, "JUG_PRENOM"));
        var experts = await Lignes("""
            SELECT PRTCP_ID_PRTCP, PRTCP_CIVILITE, PRTCP_NOM, PRTCP_COMPLEMENT_NOM, PRTCP_ID_ADRBS, PRTCP_DATE_REPONSE, PRTCP_TYPE_PARTICIPANT, PRTCP_ACTIF
            FROM v2.PARTICIPANT WHERE PRTCP_ID_MSINS = @m ORDER BY PRTCP_NUM_ORDRE, PRTCP_ID_PRTCP
            """, ("@m", id));
        var actifs = experts.Where(p => T(p, "PRTCP_ACTIF") == "1").ToList();
        foreach (var (operation, expert) in new[] { ("Participant", actifs.FirstOrDefault()), ("Dernier participant", actifs.LastOrDefault()), ("Participant inactif", experts.Find(p => T(p, "PRTCP_ACTIF") == "0")) }
                     .Concat(experts.Select(p => ("Tous les participants", (Dictionary<string, object?>?)p))))
        {
            if (expert is null) continue;
            var type = await Reference("TYPE_PARTICIPANT", "TYPEPARTIC", T(expert, "PRTCP_TYPE_PARTICIPANT"));
            etape.Operation(operation).Ult("mesure - participant", T(expert, "PRTCP_ID_PRTCP")).Ult("Civilite", await Reference("CIVILITE", "CIVILITE", T(expert, "PRTCP_CIVILITE")))
                .Ult("Nom", T(expert, "PRTCP_NOM")).Ult("Complement Nom", T(expert, "PRTCP_COMPLEMENT_NOM")).Ult("Adresse", await AdresseLignes(expert["PRTCP_ID_ADRBS"]))
                .Ult("Date réponse", T(expert, "PRTCP_DATE_REPONSE")).Ult("Type participant", type)
                .Ult("de Type participant", T(expert, "PRTCP_TYPE_PARTICIPANT") is { Length: > 0 } code ? ("AEIOU".Contains(code[0], StringComparison.Ordinal) ? "d'" : "de ") + type : "");
        }
        if (m["DCJDC_ID_DCJDC"] is int)
            etape.Operation("Décision judiciaire").Ult("2F6 - mesure --> decision_judiciaire", T(m, "DCJDC_ID_DCJDC")).Ult("Date decision", T(m, "DCJDC_DATE")).Ult("Date prévue", T(m, "DCJDC_DATE_PREVUE"))
                .Ult("date ou date prévue", T(m, "DCJDC_DATE") is { Length: > 0 } le ? le : T(m, "DCJDC_DATE_PREVUE"));
    }

    /// <summary>Etape « Compte mesure » (CPT2) : le compte de l'evenement (2V2), le postulant de sa partie, les sommes, puis les operations du compte de la mesure (2F3) et la derniere
    /// de chaque sorte (2F5). Une sorte sans operation n'est pas ecrite ; « Postulant » et « Sommes » le sont toujours.</summary>
    public async Task CompteMesureAsync(int? idMesure, int? idEvenement)
    {
        var etape = Flux.Etape("Compte mesure");
        const string colonnes = """
            SELECT c.CPTME_ID_CPTME, c.CPTME_TYPE_OPERATION, c.CPTME_DATE, c.CPTME_DATE_LIMITE, c.CPTME_MONTANT_TTC, c.CPTME_MONTANT_TVA, c.CPTME_DATE_RELANCE, c.CPTME_NIVEAU_RELANCE,
                   p.PRT_ID_PRT, p.PRT_CIVILITE, p.PRT_DESIGNATION, p.PRT_ID_ADRBS, e.PRTCP_ID_PRTCP, e.PRTCP_CIVILITE, e.PRTCP_NOM, e.PRTCP_COMPLEMENT_NOM,
                   m.MNDTR_ID_MNDTR, m.MNDTR_CIVILITE, m.MNDTR_NOM, m.MNDTR_ID_ADRBS
            FROM v2.COMPTE_MESURE AS c LEFT JOIN v2.PARTIE AS p ON p.PRT_ID_PRT = c.CPTME_ID_PRT LEFT JOIN v2.PARTICIPANT AS e ON e.PRTCP_ID_PRTCP = c.CPTME_ID_PRTCP
            LEFT JOIN v2.MANDATAIRE AS m ON m.MNDTR_ID_MNDTR = p.PRT_ID_MNDTR_POS
            """;
        async Task Operation(string libelle, Dictionary<string, object?> c)
            => etape.Operation(libelle).Ult("compte_mesure", T(c, "CPTME_ID_CPTME")).Ult("Type operation", await Reference("TYPE_OPERATION", "TYPEOPERAT", T(c, "CPTME_TYPE_OPERATION")))
                .Ult("Date", T(c, "CPTME_DATE")).Ult("Date limite", T(c, "CPTME_DATE_LIMITE")).Ult("Montant TTC", Somme(c, "CPTME_MONTANT_TTC")).Ult("Montant", Somme(c, "CPTME_MONTANT_TTC"))
                .Ult("Montant TVA", Somme(c, "CPTME_MONTANT_TVA")).Ult("Civilité partie", await Reference("CIVILITE", "CIVILITE", T(c, "PRT_CIVILITE"))).Ult("Désignation partie", T(c, "PRT_DESIGNATION"))
                .Ult("Civilité expert", await Reference("CIVILITE", "CIVILITE", T(c, "PRTCP_CIVILITE"))).Ult("Nom expert", T(c, "PRTCP_NOM")).Ult("Complément nom expert", T(c, "PRTCP_COMPLEMENT_NOM"));
        var compte = idEvenement is int evt ? await Ligne(colonnes + " JOIN v2.EVENEMENT_PROCEDURE AS v ON v.EVNPR_ID_CPTME = c.CPTME_ID_CPTME WHERE v.EVNPR_ID_EVNPR = @e", ("@e", evt)) : null;
        if (compte is not null) await Operation("Compte mesure", compte);

        // « Nom et adresse destinataire » : le postulant de la partie du compte, sinon la partie elle-meme ; ecrit meme sans compte.
        var (civilite, nom, adresse) = compte?["MNDTR_ID_MNDTR"] is int ? ("MNDTR_CIVILITE", "MNDTR_NOM", "MNDTR_ID_ADRBS") : ("PRT_CIVILITE", "PRT_DESIGNATION", "PRT_ID_ADRBS");
        etape.Operation("Postulant").Ult("2V21 - partie - postulant", T(compte, "MNDTR_ID_MNDTR")).Ult("Nom et adresse destinataire",
            await Reference("CIVILITE", "CIVILITE", T(compte, civilite)) + " " + T(compte, nom) + ";cr;;lf;" + await AdresseLignes(compte?[adresse], espaceApresVoie: true));

        var comptes = idMesure is int id ? await Lignes(colonnes + " WHERE c.CPTME_ID_MSINS = @m ORDER BY c.CPTME_TYPE_OPERATION, c.CPTME_DATE, c.CPTME_ID_CPTME", ("@m", id)) : [];
        decimal? Total(params string[] types) => comptes.Where(c => types.Contains(T(c, "CPTME_TYPE_OPERATION")) && c["CPTME_MONTANT_TTC"] is decimal).Select(c => (decimal?)c["CPTME_MONTANT_TTC"]).Aggregate((decimal?)null, (a, b) => (a ?? 0) + b);
        // « replace(str(sum(…), 10, 2), '.', ',') » : dix caracteres, cale a droite ; rien sans operation.
        static string Cale(decimal? s) => s is { } v ? v.ToString("0.00", FluxModelesHtml.Fr).PadLeft(10) : "";
        var (recu, verse) = (Total("RCI", "RCC"), Total("VA", "PFE", "DECONS"));
        etape.Operation("Sommes").Ult("Somme DCI", Cale(Total("DCI"))).Ult("Somme DCC", Cale(Total("DCC"))).Ult("Somme DC", Cale(Total("DCI", "DCC"))).Ult("Somme RC", Cale(recu))
            .Ult("Somme VA, PFE, DECONS", Cale(verse)).Ult("Solde", Cale(recu - verse));
        foreach (var (toutes, derniere, types) in OperationsDeCompte)
        {
            var siennes = comptes.Where(c => types.Contains(T(c, "CPTME_TYPE_OPERATION"))).ToList();
            foreach (var c in siennes) await Operation(toutes, c);
            if (derniere is not null && siennes.OrderByDescending(c => c["CPTME_DATE"] as DateTime?).FirstOrDefault() is { } d) await Operation(derniere, d);
        }
        // La formule executoire suit une expertise qui a un ordre de paiement (CPT2_EXEC, filtre « OP ») : sans elle, l'ordonnance de taxe 4448042 perd un article et la formule entiere.
        if (comptes.Any(c => T(c, "CPTME_TYPE_OPERATION") == "OP")) etape.Operation("Formule exécutoire").Ult("mention exécutoire", "");
    }

    private static readonly (string Toutes, string? Derniere, string[] Types)[] OperationsDeCompte =
    [
        ("Demande de consignation", "Dernière demande de consignation", ["DCI", "DCC"]), ("Demande de cons. initiale", "Dernière demande de cons. initiale", ["DCI"]),
        ("Demande de cons. comp.", "Dernière demande de cons. comp.", ["DCC"]), ("Réception de cons. initiale", "Dernière réception de cons. init.", ["RCI"]),
        ("Réception de cons. comp.", "Dernière réception de cons. comp.", ["RCC"]), ("Acompte", "Dernier acompte", ["VA"]), ("Paiement", "Dernier paiement", ["PFE"]),
        ("Ordre de paiement", "Dernier ordre de paiement", ["OP"]), ("Déconsignation", "Dernière déconsignation", ["DECONS"]), ("Taxation des frais", null, ["TAXEINF", "TAXEEGA", "TAXESUP"]),
    ];

    /// <summary>Un montant d'expertise comme le moteur C++ l'ecrit pour ce processus : « 4000 », « 16601,23 » (edition 4448042).</summary>
    private static string Somme(Dictionary<string, object?> l, string colonne) => l.GetValueOrDefault(colonne) is decimal m ? m.ToString("0.####", FluxModelesHtml.Fr) : "";

    // ------------------------------------------------------------------------------------------------------------- LES ACTES RARES

    /// <summary>Etape « Décision judiciaire LDEC » (2W, EDIT_LDEC) : la decision frappee d'appel.</summary>
    public async Task DecisionLdecAsync(int? idDecision)
    {
        var etape = Flux.Etape("Décision judiciaire LDEC");
        if (idDecision is not int id || await Ligne("SELECT DCJDC_ID_DCJDC, DCJDC_TYPE_DECISION, DCJDC_DATE, DCJDC_DATE_PREVUE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @d", ("@d", id)) is not { } d) return;
        var type = T(d, "DCJDC_TYPE_DECISION");
        etape.Operation("Décision judiciaire LDEC").Ult("2W - DECISION_JUDICIAIRE", T(d, "DCJDC_ID_DCJDC")).Ult("type décision", await Reference("TYPE_DECISION", "TYPEDECISI", type))
            .Ult("date", T(d, "DCJDC_DATE")).Ult("date prévue", T(d, "DCJDC_DATE_PREVUE")).Ult("date ou date prévue", T(d, "DCJDC_DATE") is { Length: > 0 } le ? le : T(d, "DCJDC_DATE_PREVUE"))
            .Ult("type decision exhaustif edition", await Reference("TYPE_DECISION", "TYPEDECISI", type, "EXHAUSTIF_EDIT"));
    }

    /// <summary>Etapes « Affichage Casier Judiciaire » (J, EDIT_CJ) : la personne et l'evenement qui l'y inscrit (J2), et « Signification LJ » : la derniere signification du jugement.</summary>
    public async Task CasierAsync(int? idCasier, int? idInstance)
    {
        var etape = Flux.Etape("Affichage Casier Judiciaire");
        if (idCasier is int id && await Ligne("""
                SELECT c.*, e.EVNPR_CODE_EVE_PRO, e.EVNPR_DATE FROM v2.CASIER_JUDICIAIRE AS c LEFT JOIN v2.EVENEMENT_PROCEDURE AS e ON e.EVNPR_ID_EVNPR = c.CSRJD_ID_EVNPR WHERE c.CSRJD_ID_CSRJD = @c
                """, ("@c", id)) is { } c)
        {
            var evenement = await Reference("CODE_EVE_PRO", "CODEEVEPRO", T(c, "EVNPR_CODE_EVE_PRO"));
            var (pays, departement) = (await Reference("PAYS", "PAYS", T(c, "CSRJD_PAYS"), "SIMPLIFIE_EDIT"), T(c, "CSRJD_DEPARTEMENT_NAISS"));
            etape.Operation("Infos Casier Judiciaire").Ult("ID_CSRJD : ID casier judiciaire", T(c, "CSRJD_ID_CSRJD")).Ult("Arrondissement naissance", T(c, "CSRJD_ARROND_NAISSANCE"))
                .Ult("date naissance", T(c, "CSRJD_DATE_NAISSANCE_NC") is { Length: > 0 } nc ? nc : T(c, "CSRJD_DATE_NAISSANCE")).Ult("lieu de naissance", T(c, "CSRJD_LIEU_NAISSANCE"))
                .Ult("nom du père", T(c, "CSRJD_NOM_PERE")).Ult("prénoms du père", T(c, "CSRJD_PRENOMS_PERE")).Ult("nom de la mère", T(c, "CSRJD_NOM_MERE")).Ult("prénoms de la mère", T(c, "CSRJD_PRENOMS_MERE"))
                .Ult("nom d usage", T(c, "CSRJD_NOM_USAGE")).Ult("patronyme", T(c, "CSRJD_PATRONYME")).Ult("prénoms de l état civil", T(c, "CSRJD_PRENOMS_ETAT_CIVIL")).Ult("sexe", T(c, "CSRJD_SEXE"))
                .Ult("nationalité", await Reference("NATIONALITE", "NATIONALIT", T(c, "CSRJD_NATIONALITE"), "SIMPLIFIE_EDIT")).Ult("CodeDep Ou Pays", departement.Length > 0 ? departement : pays)
                .Ult("Dev code évènement", evenement).Ult("MAJ Dev code évènement", evenement.ToUpper(FluxModelesHtml.Fr)).Ult("Date EP", T(c, "EVNPR_DATE"));
        }
        // La valeur de depart de la zone, « * », reste quand aucune signification n'est lue.
        var signifie = idInstance is int i ? FluxModelesHtml.Texte(await Scalaire("""
            SELECT MAX(EVNPR_DATE) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_CODE_EVE_PRO LIKE '4SIGJGT%' AND EVNPR_SURVENU = 1 AND EVNPR_ID_INSTN = @i
            """, ("@i", i))) : "*";
        Flux.Etape("Signification LJ").Operation("Signification LJ").Ult("DateSignificationLJ", signifie);
    }

    /// <summary>Etape « éditer évènement attendu et motif » (EDIT_INS) : la demande (T), son numero de paiement en ligne et ce qui lui est reclame (TA, TA1 : les motifs non survenus).</summary>
    public async Task EvenementAttenduAsync()
    {
        var etape = Flux.Etape("éditer évènement attendu et motif");
        if ((Tete("T") ?? Edition.IdDemande) is not int id || await Ligne("SELECT DMND_ID_DMND, DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", id)) is not { } d) return;
        var attendu = await Ligne("SELECT TOP (1) EVNAT_ID_EVNAT FROM v2.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = @d ORDER BY EVNAT_ID_EVNAT", ("@d", id));
        // ULT_7EPAIEMENT : les six derniers chiffres hexadecimaux de l'empreinte SHA-1 de l'identifiant de la demande.
#pragma warning disable CA5350 // le numero que le client saisit sur le site de RIG v2, pas une protection
        var empreinte = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(id.ToString(CultureInfo.InvariantCulture))));
#pragma warning restore CA5350
        etape.Operation("évènement attendu").Ult("N° de demande", T(d, "DMND_NUM_DEMANDE")).Ult("Num ePaiement", empreinte[^6..]);
        if (attendu is null) return;
        foreach (var m in await Lignes("SELECT MTFEV_ID_MTFEV, MTFEV_CODE_MOTIF, MTFEV_TEXTE_MOTIF FROM v2.MOTIF_EVENEMENT WHERE MTFEV_ID_EVNAT = @e AND MTFEV_ETAT_SURVENU = 0 ORDER BY MTFEV_ID_MTFEV", ("@e", attendu["EVNAT_ID_EVNAT"]!)))
            etape.Operation("motif évènement").Ult("code motif", T(m, "MTFEV_CODE_MOTIF")).Ult("éditer texte motif", T(m, "MTFEV_TEXTE_MOTIF"));
    }

    /// <summary>Operation « Paiement site local » de l'etape « Encaissement » (5E1) : la carte bancaire du site, son courriel et l'heure de la banque.</summary>
    private async Task PaiementEnLigneAsync(FluxXml.Noeud etape, int idEncaissement)
    {
        if (await Ligne("SELECT TOP (1) TRSCT_ID_PAYBOX, TRSCT_ADRESSE_EMAIL, TRSCT_HEURE_RETOUR_BANQUE FROM v2.TRANSACTION_BANQUE WHERE TRSCT_ID_ENCMT = @e ORDER BY TRSCT_ID_TRSCT", ("@e", idEncaissement)) is not { } t) return;
        etape.Operation("Paiement site local").Ult("Id Paybox", T(t, "TRSCT_ID_PAYBOX")).Ult("Courriel", T(t, "TRSCT_ADRESSE_EMAIL")).Ult("Paiement en ligne", "Paiement en ligne")
            .Ult("afficher heure retour banque", T(t, "TRSCT_HEURE_RETOUR_BANQUE"));
    }

    // ------------------------------------------------------------------------------------------------------------- L'INSTANCE : SAISINE, AUDIENCE DU CALENDRIER

    /// <summary>« Vu l'acte de saisine » (ULT_EV_ACTSAIS) : la requete du procureur (code acte ISO 02, auteur 3), avec chaque defendeur ; celle d'un autre, avec chaque demandeur ; rien pour
    /// une assignation. Le nom d'une partie porte sa civilite abregee, sauf PM et ND ; son adresse est sur une ligne, sans « | ».</summary>
    private async Task<string> VuActeDeSaisineAsync(int idInstance, string codeActe)
    {
        if (codeActe.Length == 0 || await Ligne("SELECT R_CODEACTEPR_ISO, R_CODEACTEPR_AUTEUR_SAISINE FROM v2.CODE_ACTE_PROCE WHERE R_CODEACTEPR_VALEUR = @c", ("@c", codeActe)) is not { } acte || T(acte, "R_CODEACTEPR_ISO") != "02") return "";
        var procureur = T(acte, "R_CODEACTEPR_AUTEUR_SAISINE") == "3";
        var texte = procureur ? "Vu la requête de Monsieur le Procureur de la République et les motifs y exposés, concernant" : "Vu la requête qui précède et les moyens exposés par :";
        foreach (var p in await Lignes("""
                SELECT PRT_CIVILITE, PRT_DESIGNATION, PRT_SIREN, PRT_ID_DSRCS, PRT_CODE_GREFFE, PRT_ID_ADRBS FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE LIKE @q ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT
                """, ("@i", idInstance), ("@q", procureur ? "F%" : "D%")))
        {
            var civilite = T(p, "PRT_CIVILITE");
            var nom = ((civilite is "" or "PM" or "ND" ? "" : await Reference("CIVILITE", "CIVILITE", civilite, "ABREGE_EDIT") + " ") + T(p, "PRT_DESIGNATION")).Trim();
            var adresse = p["PRT_ID_ADRBS"] is int a ? await FluxEditionsRcs.AdresseMultiLignesAsync(_cn, a, _ct, " ") : "";
            var rcs = await RcsOuIdentifieeAsync(p, T(p, "PRT_SIREN"));
            texte += procureur ? $" {nom} {rcs} {adresse}" : $"|{nom} {rcs}|{adresse}";
        }
        return texte;
    }

    /// <summary>Les zones de l'instance que des courriers rares lisent : l'audience future sans sa chambre (en majuscules dans une prevention), l'audience de son calendrier, le
    /// code carre du proces-verbal d'audience, la note d'audience, le texte de loi du code affaire, le caractere contradictoire de sa derniere decision.</summary>
    private async Task InstanceRareAsync(FluxXml.Noeud op, int id, Dictionary<string, object?> i)
    {
        var appel = await Ligne("""
            SELECT TOP 1 p.Id, a.EstAudience, a.DateAudience, CASE WHEN p.HeureAppel IS NULL OR p.HeureAppel = '' THEN REPLACE(a.Heure, ':', 'h') ELSE REPLACE(p.HeureAppel, ':', 'h') END AS Heure, j.JUG_CIVILITE, j.JUG_NOM
            FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id LEFT JOIN v2.JUGE AS j ON j.JUG_ID_JUG = a.IdJuge WHERE p.IdInstance = @i ORDER BY a.DateAudience DESC, a.Heure DESC
            """, ("@i", id));
        var futur = "";
        if (appel?["DateAudience"] is DateTime le)
        {
            var jour = le.ToString("dddd", FluxModelesHtml.Fr);
            jour = Edition.Processus.Trim().Equals("EDIT_EPRI", StringComparison.OrdinalIgnoreCase) ? jour.ToUpper(FluxModelesHtml.Fr) : char.ToUpper(jour[0], FluxModelesHtml.Fr) + jour[1..];
            string Ou(string c) => appel[c] is null ? " " : T(appel, c);
            futur = (T(appel, "EstAudience") == "1" ? "" : "au cabinet de " + Ou("JUG_CIVILITE") + " " + Ou("JUG_NOM") + ", le ") + jour + " " + le.ToString("dd/MM/yyyy", FluxModelesHtml.Fr) + " à " + T(appel, "Heure");
        }
        op.Ult("audience future 3", futur).Ult("code DataMatrix PV audience", "JUDI" + T(appel, "Id")).Ult("note audience", T(i, "INSTN_NOTE_AUDIENCE")).Ult("date départ calendrier", T(i, "INSTN_DATE_DEBUT_CAL"))
          .Ult("Vu l'acte de saisine", await VuActeDeSaisineAsync(id, T(i, "INSTN_CODE_ACTE_PROCE")))
          .Ult("Code Affaire texte de loi", FluxModelesHtml.Texte(await Scalaire("SELECT R_CODEAFFAIR_TEXTES_LEGAUX FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c", ("@c", T(i, "INSTN_CODE_AFFAIRE")))))
          .Ult("Dev Edition Contradictoire", FluxModelesHtml.Texte(await Scalaire("""
              SELECT TOP 1 R_CONTRADICT_DEVELOPPE_EDIT FROM v2.DECISION_JUDICIAIRE INNER JOIN v2.CONTRADICTOIRE ON DCJDC_CONTRADICTOIRE = R_CONTRADICT_VALEUR WHERE DCJDC_ID_INSTN = @i ORDER BY DCJDC_DATE_PREVUE DESC
              """, ("@i", id))));
        var calendrier = await Ligne("""
            SELECT TOP 1 a.DateAudience, REPLACE(a.Heure, ':', 'h') AS Heure FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id INNER JOIN v2.TYPE_CLASSEMENT AS t ON t.R_TYPECLASSE_VALEUR = p.TypeClassement
            WHERE a.EstAudience = 1 AND p.IdInstance = @i AND t.R_TYPECLASSE_AUD_CALENDRIER = 1 ORDER BY a.DateAudience DESC, a.Heure
            """, ("@i", id));
        op.Ult("audience pour calendrier", T(calendrier, "DateAudience")).Ult("heure pour calendrier", T(calendrier, "Heure"));
    }

    /// <summary>« Président audience » et « Greffier audience » (EDIT_INS) de l'appel <paramref name="idAppel"/> : le premier siegeant de sa composition et son greffier.</summary>
    private async Task<(string President, string Greffier)> CompositionAsync(object? idAppel)
    {
        if (idAppel is not int id) return ("", "");
        async Task<string> Lire(string sql) => FluxModelesHtml.Texte(await Scalaire(sql, ("@a", id)));
        return (await Lire("""
                SELECT ISNULL(c.LibelleDeveloppe + ' ', '') + ISNULL(j.JUG_PRENOM + ' ', '') + j.JUG_NOM FROM pcol.AppelAffaire AS p INNER JOIN v2.SIEGER AS s ON s.SGR_ID_CMAUD = p.IdComposition
                INNER JOIN v2.JUGE AS j ON j.JUG_ID_JUG = s.SGR_ID_JUG LEFT JOIN ref.Civilite AS c ON c.Code = j.JUG_CIVILITE WHERE s.SGR_NUM_ORDRE = 1 AND p.Id = @a
                """),
            await Lire("""
                SELECT ISNULL(c.LibelleDeveloppe + ' ', '') + ISNULL(g.Prenom + ' ', '') + g.Nom FROM pcol.AppelAffaire AS p INNER JOIN v2.COMPOSITION AS m ON m.CMPST_ID_CMAUD = p.IdComposition
                INNER JOIN ref.GreffierAssermente AS g ON g.Id = m.CMPST_ID_GRASS LEFT JOIN ref.Civilite AS c ON c.Code = g.Civilite WHERE p.Id = @a
                """));
    }

    // ------------------------------------------------------------------------------------------------------------- LE DOSSIER RCS D'UNE PC OU D'UNE PREVENTION

    /// <summary>Operation « Inscrit PM » (2PD1, 2R91) : la societe inscrite du dossier RCS, sa forme et son capital (« Récupérer type et montant » : fixe, ou le minimum puis le maximum
    /// statutaire d'un capital variable) ; rien sans societe inscrite.</summary>
    private async Task InscritPmAsync(FluxXml.Noeud etape, object? idDossier)
    {
        if (idDossier is not int id || await Ligne("""
                SELECT TOP (1) p.INSPM_ID_INSPM, p.INSPM_FORME_JURIDIQUE_UTI, p.INSPM_NOM_COMMERCIAL, p.INSPM_SIGLE, c.CPTL_MONTANT, c.CPTL_VARIABLE, c.CPTL_MINIMUM_STATUTAIRE, c.CPTL_MAXIMUM_STATUTAIRE, c.CPTL_MONNAIE
                FROM v2.INSCRIT_PM AS p LEFT JOIN v2.CAPITAL AS c ON c.CPTL_ID_INSPM = p.INSPM_ID_INSPM WHERE p.INSPM_ID_DSRCS = @d
                """, ("@d", id)) is not { } p) return;
        var (type, montant) = ("au capital fixe de", Montant(p, "CPTL_MONTANT"));
        if (T(p, "CPTL_VARIABLE") == "1")
        {
            (type, montant) = ("", "");
            if (p["CPTL_MINIMUM_STATUTAIRE"] is not null) (type, montant) = ("au capital variable minimum de", Montant(p, "CPTL_MINIMUM_STATUTAIRE"));
            if (p["CPTL_MAXIMUM_STATUTAIRE"] is not null) (type, montant) = ("au capital variable maximum de", Montant(p, "CPTL_MAXIMUM_STATUTAIRE"));
        }
        var forme = T(p, "INSPM_FORME_JURIDIQUE_UTI");
        etape.Operation("Inscrit PM").Ult("ID_INSPM : ID inscrit personne morale", T(p, "INSPM_ID_INSPM")).Ult("Forme juridique", await Reference("FORME_JURIDIQUE_UTI", "FORMEJURID", forme))
            .Ult("Forme juridique Abrégée", await Reference("FORME_JURIDIQUE_UTI", "FORMEJURID", forme, "ABREGE_EDIT")).Ult("Nom commercial", T(p, "INSPM_NOM_COMMERCIAL")).Ult("Sigle", T(p, "INSPM_SIGLE"))
            .Ult("Type", type).Ult("Montant", montant).Ult("monnaie", await Reference("MONNAIE", "MONNAIE", T(p, "CPTL_MONNAIE")));
    }

    /// <summary>Les operations rares d'« Evenements de procedure » : l'examen futur de la cloture (4CLO attendu), et ce que l'evenement supprime par l'agent a laisse dans les parametres de
    /// l'edition (3801_PRCS_SUPM : le registre doit effacer la mention). <paramref name="tous"/> : l'historique entier de la PC (« Infos EP », 2PB).</summary>
    private async Task EvenementsRaresAsync(FluxXml.Noeud etape, int? idPc, bool tous)
    {
        etape.Operation("Examen futur cloture PC").Ult("Date Eve", idPc is int id ? FluxModelesHtml.Texte(await Scalaire("""
            SELECT MAX(COALESCE(EVNPR_DATE_FIXE, EVNPR_DATE_MINI, EVNPR_DATE_MAXI)) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_CODE_EVE_PRO = '4CLO' AND EVNPR_SURVENU = 0 AND EVNPR_DELAI_EXPIRE = 0 AND EVNPR_ID_PRCLL = @p
            """, ("@p", id))) : "");
        var liste = MoteurModelesHtml.ListeParametres(Edition.Liste);
        string P(string nom) => liste.GetValueOrDefault(nom, "");
        etape.Operation("Recup de param edition si suppr EP").Ult("TexteBDF EP supprime", P("TEXTEBDF")).Ult("Code EP supprime", P("CODEEP")).Ult("Date EP supprime", P("DATEEP"))
            .Ult("Num MOF supprime", P("NUMMOF").Length > 0 ? "Numéro de formalité de la mention d'office :" + P("NUMMOF") : "")
            .Ult("Num ROF supprime", P("NUMROF").Length > 0 ? "Numéro de formalité de la radiation d'office : " + P("NUMROF") : "")
            .Ult("Type Mention Supprime", P("TYPEMENTION") switch
            {
                "S" => "Il faut supprimer la mention suivante et/ou réactiver les anciennes mentions :",
                "C" => "Il faut supprimer la mention suivante :",
                "R" => "Il faut supprimer la mention de radiation suivante (il faut aussi enlever la date de radiation et changer l'état du dossier) :",
                "CR" => "Il faut supprimer la mention et la mention de radiation suivante (il faut aussi enlever la date de radiation et changer l'état du dossier) :",
                _ => "",
            });
        if (!tous || idPc is not int pc) return;
        foreach (var e in await Lignes("""
                SELECT EVNPR_ID_EVNPR, EVNPR_DATE, EVNPR_DATE_FIXE, EVNPR_DATE_MINI, EVNPR_DATE_MAXI, EVNPR_TEXTE, EVNPR_CODE_EVE_PRO FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_PRCLL = @p
                ORDER BY COALESCE(EVNPR_DATE, EVNPR_DATE_FIXE, EVNPR_DATE_MINI, EVNPR_DATE_MAXI), EVNPR_ID_EVNPR
                """, ("@p", pc)))
            etape.Operation("Infos EP").Ult("ID_EVNPR : ID évènement procédure", T(e, "EVNPR_ID_EVNPR")).Ult("Date", T(e, "EVNPR_DATE")).Ult("Date Fixe", T(e, "EVNPR_DATE_FIXE")).Ult("Texte", T(e, "EVNPR_TEXTE"))
                .Ult("Date Mini", T(e, "EVNPR_DATE_MINI")).Ult("Date Maxi", T(e, "EVNPR_DATE_MAXI")).Ult("Code Eve", T(e, "EVNPR_CODE_EVE_PRO"));
    }

    /// <summary>Etape « Elements actif » (2P3, EDIT_EP) : le repreneur de chaque actif cede ; « * », la valeur de depart de la zone, sans actif saisi.</summary>
    public async Task ElementsActifAsync(int? idPc)
    {
        var etape = Flux.Etape("Elements actif");
        var actifs = idPc is int id ? await Lignes("SELECT ELMAC_CESSIONNAIRE FROM v2.ELEMENT_ACTIF WHERE ELMAC_ID_PRCLL = @p ORDER BY ELMAC_NUM_ORDRE, ELMAC_ID_ELMAC", ("@p", id)) : [];
        if (actifs.Count == 0) etape.Operation("Elements actif").Ult("Cessionnaire", "*");
        foreach (var a in actifs) etape.Operation("Elements actif").Ult("Cessionnaire", T(a, "ELMAC_CESSIONNAIRE"));
    }

    /// <summary>L'instance d'une fiche de prevention (EDIT_PRV) : sa « Date Audience » est la derniere audience de l'instance la plus recente de la prevention ; « * » sans audience.</summary>
    public async Task InstanceDePreventionAsync(int? idInstance, int? idPrevention)
        => await InstanceAsync(idInstance, ecriteSansInstance: true, dateAudience: idPrevention is int id && await Scalaire("""
            SELECT MAX(a.DateAudience) FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON a.Id = p.IdAudience
            WHERE p.IdInstance = (SELECT TOP (1) INSTN_ID_INSTN FROM v2.INSTANCE WHERE INSTN_ID_PREVE = @p ORDER BY INSTN_DATE_ENROLEMENT DESC)
            """, ("@p", id)) is DateTime le ? FluxModelesHtml.Texte(le) : "*");

    /// <summary>« lib nature doc » et « lib type deposant » : le libelle du code dans VIDIGED_PARAMETRAGE.</summary>
    private async Task<string> LibelleGedAsync(string type, string code)
        => code.Length == 0 ? "" : FluxModelesHtml.Texte(await Scalaire("SELECT TOP (1) VGPRM_LIBELLE FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = @t AND VGPRM_CODE = @c", ("@t", type), ("@c", code)));

    /// <summary>Etape « Info sur le Dossier RCS » (ED_MD_RCS, EDIT_CDIV) : le dossier du registre, son inscrit et son activite. RIG v2 y ecrit aussi les dirigeants, qu'aucun des trois
    /// certificats demandes ne lit.</summary>
    public async Task DossierDuRegistreAsync(int? idDossier)
    {
        var etape = Flux.Etape("Info sur le Dossier RCS");
        if (idDossier is not int id || await Ligne("""
                SELECT d.NumeroGestion, d.Siren, d.TypeRcs, i.IdAdresse, m.INSPM_ID_INSPM, m.INSPM_DENOMINATION_USAGE, m.INSPM_FORME_JURIDIQUE_UTI, m.INSPM_DATE_DISSOLUTION,
                       p.INSPP_ID_INSPP, p.INSPP_CIVILITE, p.INSPP_PRENOM_USAGE, p.INSPP_NOM_USAGE, p.INSPP_PATRONYME, p.INSPP_DATE_NAISSANCE, p.INSPP_LIEU_NAISSANCE
                FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS i ON i.Id = d.IdIdentite
                OUTER APPLY (SELECT TOP (1) * FROM v2.INSCRIT_PM AS x WHERE x.INSPM_ID_DSRCS = d.Id) AS m OUTER APPLY (SELECT TOP (1) * FROM v2.INSCRIT_PP AS y WHERE y.INSPP_ID_DSRCS = d.Id) AS p
                WHERE d.Id = @d
                """, ("@d", id)) is not { } d) return;
        // GetAdresseComplete ecrit l'adresse en majuscules.
        var adresse = (await AdresseLignes(d["IdAdresse"])).Replace(";cr;;lf;", "\n", StringComparison.Ordinal).ToUpperInvariant();
        // Une somme SQL : vide des qu'un des trois manque.
        var personne = d["INSPP_CIVILITE"] is null || d["INSPP_PRENOM_USAGE"] is null || d["INSPP_NOM_USAGE"] is null ? "" : $"{T(d, "INSPP_CIVILITE")} {T(d, "INSPP_PRENOM_USAGE")} {T(d, "INSPP_NOM_USAGE")}";
        var ville = FluxModelesHtml.Texte(await Scalaire("SELECT Ville FROM ref.Greffe WHERE Code = @c", ("@c", await CodeGreffeAsync())));
        etape.Operation("Info sur le Dossier RCS").Ult("ID_DSRCS : ID dossier RCS", id.ToString(System.Globalization.CultureInfo.InvariantCulture)).Ult("Num gestion", T(d, "NumeroGestion")).Ult("SIREN - N° SIREN", T(d, "Siren"))
            .Ult("type de dossier RCS", T(d, "TypeRcs")).Ult("RCS Ville", (T(d, "TypeRcs") == "AC" ? "RCSAC " : "RCS ") + ville)
            .Ult("Adresse", adresse).Ult("Adresse avec sauts de ligne", adresse.Replace("\n", ";cr;;lf;", StringComparison.Ordinal))
            .Ult("Denomination", d["INSPM_DENOMINATION_USAGE"] is null ? personne : T(d, "INSPM_DENOMINATION_USAGE")).Ult("civ Nom prénom PP", personne)
            .Ult("Date de Naissance", T(d, "INSPP_DATE_NAISSANCE")).Ult("Lieu de Naissance", T(d, "INSPP_LIEU_NAISSANCE"));
        if (d["INSPP_ID_INSPP"] is not null)
            etape.Operation("info Inscrit PP").Ult("ID_INSPP", T(d, "INSPP_ID_INSPP")).Ult("civilité", T(d, "INSPP_CIVILITE")).Ult("patronyme", T(d, "INSPP_PATRONYME")).Ult("nom d'usage", T(d, "INSPP_NOM_USAGE"))
                .Ult("prénom d'usage", T(d, "INSPP_PRENOM_USAGE")).Ult("date naissance", T(d, "INSPP_DATE_NAISSANCE")).Ult("lieu de naissance", T(d, "INSPP_LIEU_NAISSANCE"));
        if (d["INSPM_ID_INSPM"] is not null)
            etape.Operation("info Inscrit PM").Ult("ID_INSPM", T(d, "INSPM_ID_INSPM")).Ult("dénomination d'usage", T(d, "INSPM_DENOMINATION_USAGE")).Ult("forme juridique", T(d, "INSPM_FORME_JURIDIQUE_UTI"))
                .Ult("Date de dissolution", T(d, "INSPM_DATE_DISSOLUTION"));
        etape.Operation("Info Activité").Ult("activité déclarée", FluxModelesHtml.Texte(await Scalaire("SELECT TOP (1) ACTVT_ACTIVITE_DECLAREE FROM v2.ACTIVITE WHERE ACTVT_ID_DSRCS = @d ORDER BY ACTVT_ID_ACTVT", ("@d", id))));
    }
}
