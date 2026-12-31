using RigV3.Serveur.Socle.EcransGeneres;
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
        => await EntierAsync("SELECT IdMesure AS EVNPR_ID_MSINS FROM pcol.Evenement WHERE Id = @id", idEvenement)
           ?? await SourceAsync("SELECT TOP (1) Id AS MSINS_ID_MSINS FROM pcol.Mesure WHERE NumeroSource = @s", DemandesRcs.Mesure, "MESURE");

    /// <summary>Etape « Mesure » (MES2) : la mesure (2F), son juge (2F2), son expert actif (2F4), le dernier designe (2F7), l'expert remplace, tous, et la decision qui l'ordonne (2F6).</summary>
    public async Task MesureDInstructionAsync(int? idMesure)
    {
        var etape = Flux.Etape("Mesure");
        if (idMesure is not int id || await Ligne("""
                SELECT m.Id AS MSINS_ID_MSINS, m.NumeroMesure AS MSINS_NUM_MESURE, m.Informations AS MSINS_INFORMATIONS, m.TypeMesure AS MSINS_TYPE_MESURE, m.DateLimiteRapport AS MSINS_DATE_LIM_DEPOT_RAPPORT, j.Id AS JUG_ID_JUG, j.Civilite AS JUG_CIVILITE, j.Patronyme AS JUG_NOM, j.Prenom AS JUG_PRENOM,
                       d.Id AS DCJDC_ID_DCJDC, d.DateDecision AS DCJDC_DATE, d.DatePrevue AS DCJDC_DATE_PREVUE
                FROM pcol.Mesure AS m LEFT JOIN pcol.Juge AS j ON j.Id = m.IdJuge LEFT JOIN pcol.Decision AS d ON d.Id = m.IdDecision WHERE m.Id = @m
                """, ("@m", id)) is not { } m) return;
        etape.Operation("Mesure").Ult("2F - mesure", T(m, "MSINS_ID_MSINS")).Ult("Num mesure", T(m, "MSINS_NUM_MESURE")).Ult("Informations", T(m, "MSINS_INFORMATIONS"))
            .Ult("Type mesure", T(m, "MSINS_TYPE_MESURE")).Ult("Date limite dépôt rapport", T(m, "MSINS_DATE_LIM_DEPOT_RAPPORT"));
        if (m["JUG_ID_JUG"] is int)
            etape.Operation("Juge").Ult("ID_JUG : id juge", T(m, "JUG_ID_JUG")).Ult("Civilite", await Reference("CIVILITE", "CIVILITE", T(m, "JUG_CIVILITE"))).Ult("Nom", T(m, "JUG_NOM"))
                .Ult("Prenom", T(m, "JUG_PRENOM"));
        var experts = await Lignes("""
            SELECT Id AS PRTCP_ID_PRTCP, Civilite AS PRTCP_CIVILITE, Denomination AS PRTCP_NOM, ComplementDenomination AS PRTCP_COMPLEMENT_NOM, IdAdresse AS PRTCP_ID_ADRBS, DateReponse AS PRTCP_DATE_REPONSE, TypeParticipant AS PRTCP_TYPE_PARTICIPANT, EstActif AS PRTCP_ACTIF
            FROM pcol.ParticipantNomme WHERE IdMesure = @m ORDER BY Ordre, Id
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
            SELECT c.Id AS CPTME_ID_CPTME, c.TypeOperationMesure AS CPTME_TYPE_OPERATION, c.OpereeLe AS CPTME_DATE, c.LimiteLe AS CPTME_DATE_LIMITE, c.MontantTtc AS CPTME_MONTANT_TTC, c.MontantTva AS CPTME_MONTANT_TVA, c.RelanceeLe AS CPTME_DATE_RELANCE, c.NiveauRelance AS CPTME_NIVEAU_RELANCE,
                   p.Id AS PRT_ID_PRT, p.Civilite AS PRT_CIVILITE, p.Denomination AS PRT_DESIGNATION, p.IdAdresse AS PRT_ID_ADRBS, e.Id AS PRTCP_ID_PRTCP, e.Civilite AS PRTCP_CIVILITE, e.Denomination AS PRTCP_NOM, e.ComplementDenomination AS PRTCP_COMPLEMENT_NOM,
                   m.Id AS MNDTR_ID_MNDTR, m.Civilite AS MNDTR_CIVILITE, m.Denomination AS MNDTR_NOM, m.IdAdresse AS MNDTR_ID_ADRBS
            FROM pcol.OperationMesure AS c LEFT JOIN pcol.PartieNommee AS p ON p.Id = c.IdPartie LEFT JOIN pcol.ParticipantNomme AS e ON e.Id = c.IdParticipant
            LEFT JOIN pcol.AvocatNomme AS m ON m.Id = p.IdPostulant
            """;
        async Task Operation(string libelle, Dictionary<string, object?> c)
            => etape.Operation(libelle).Ult("compte_mesure", T(c, "CPTME_ID_CPTME")).Ult("Type operation", await Reference("TYPE_OPERATION", "TYPEOPERAT", T(c, "CPTME_TYPE_OPERATION")))
                .Ult("Date", T(c, "CPTME_DATE")).Ult("Date limite", T(c, "CPTME_DATE_LIMITE")).Ult("Montant TTC", Somme(c, "CPTME_MONTANT_TTC")).Ult("Montant", Somme(c, "CPTME_MONTANT_TTC"))
                .Ult("Montant TVA", Somme(c, "CPTME_MONTANT_TVA")).Ult("Civilité partie", await Reference("CIVILITE", "CIVILITE", T(c, "PRT_CIVILITE"))).Ult("Désignation partie", T(c, "PRT_DESIGNATION"))
                .Ult("Civilité expert", await Reference("CIVILITE", "CIVILITE", T(c, "PRTCP_CIVILITE"))).Ult("Nom expert", T(c, "PRTCP_NOM")).Ult("Complément nom expert", T(c, "PRTCP_COMPLEMENT_NOM"));
        var compte = idEvenement is int evt ? await Ligne(colonnes + " JOIN pcol.Evenement AS v ON v.IdOperationMesure = c.Id WHERE v.Id = @e", ("@e", evt)) : null;
        if (compte is not null) await Operation("Compte mesure", compte);

        // « Nom et adresse destinataire » : le postulant de la partie du compte, sinon la partie elle-meme ; ecrit meme sans compte.
        var (civilite, nom, adresse) = compte?["MNDTR_ID_MNDTR"] is int ? ("MNDTR_CIVILITE", "MNDTR_NOM", "MNDTR_ID_ADRBS") : ("PRT_CIVILITE", "PRT_DESIGNATION", "PRT_ID_ADRBS");
        etape.Operation("Postulant").Ult("2V21 - partie - postulant", T(compte, "MNDTR_ID_MNDTR")).Ult("Nom et adresse destinataire",
            await Reference("CIVILITE", "CIVILITE", T(compte, civilite)) + " " + T(compte, nom) + ";cr;;lf;" + await AdresseLignes(compte?[adresse], espaceApresVoie: true));

        var comptes = idMesure is int id ? await Lignes(colonnes + " WHERE c.IdMesure = @m ORDER BY c.TypeOperationMesure, c.OpereeLe, c.Id", ("@m", id)) : [];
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
        if (idDecision is not int id || await Ligne("SELECT Id AS DCJDC_ID_DCJDC, TypeDecision AS DCJDC_TYPE_DECISION, DateDecision AS DCJDC_DATE, DatePrevue AS DCJDC_DATE_PREVUE FROM pcol.Decision WHERE Id = @d", ("@d", id)) is not { } d) return;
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
                SELECT c.*, e.TypeEvenement AS EVNPR_CODE_EVE_PRO, e.DateEvenement AS EVNPR_DATE FROM rcs.DemandeCasierNommee AS c LEFT JOIN pcol.Evenement AS e ON e.Id = c.IdEvenement WHERE c.Id = @c
                """, ("@c", id)) is { } c)
        {
            var evenement = await Reference("CODE_EVE_PRO", "CODEEVEPRO", T(c, "EVNPR_CODE_EVE_PRO"));
            var (pays, departement) = (await Reference("PAYS", "PAYS", T(c, "PaysNaissance"), "SIMPLIFIE_EDIT"), T(c, "DepartementNaissance"));
            etape.Operation("Infos Casier Judiciaire").Ult("ID_CSRJD : ID casier judiciaire", T(c, "Id")).Ult("Arrondissement naissance", T(c, "ArrondissementNaissance"))
                .Ult("date naissance", T(c, "NaissanceNonControlee") is { Length: > 0 } nc ? nc : T(c, "DateNaissance")).Ult("lieu de naissance", T(c, "LieuNaissance"))
                .Ult("nom du père", T(c, "NomPere")).Ult("prénoms du père", T(c, "PrenomsPere")).Ult("nom de la mère", T(c, "NomMere")).Ult("prénoms de la mère", T(c, "PrenomsMere"))
                .Ult("nom d usage", T(c, "NomUsage")).Ult("patronyme", T(c, "Patronyme")).Ult("prénoms de l état civil", T(c, "Prenoms")).Ult("sexe", T(c, "Sexe"))
                .Ult("nationalité", await Reference("NATIONALITE", "NATIONALIT", T(c, "Nationalite"), "SIMPLIFIE_EDIT")).Ult("CodeDep Ou Pays", departement.Length > 0 ? departement : pays)
                .Ult("Dev code évènement", evenement).Ult("MAJ Dev code évènement", evenement.ToUpper(FluxModelesHtml.Fr)).Ult("Date EP", T(c, "EVNPR_DATE"));
        }
        // La valeur de depart de la zone, « * », reste quand aucune signification n'est lue.
        var signifie = idInstance is int i ? FluxModelesHtml.Texte(await Scalaire("""
            SELECT MAX(DateEvenement) FROM pcol.Evenement WHERE TypeEvenement LIKE '4SIGJGT%' AND EstSurvenu = 1 AND IdInstance = @i
            """, ("@i", i))) : "*";
        Flux.Etape("Signification LJ").Operation("Signification LJ").Ult("DateSignificationLJ", signifie);
    }

    /// <summary>Etape « Infos GED PC et instance » (EDIT_INS) : les pieces numerisees de la PC (2PK) puis de l'instance (2JW), par date de reception (DICO_CHEMIN) ; la liste de
    /// chaque entite sort DEUX fois dans RIG v2 (editions 4436422 et 4428676 de RIG_DEV), le document imprime donc les memes lignes que lui.</summary>
    public async Task PiecesNumeriseesAsync(int? idPc, int? idInstance)
    {
        var etape = Flux.Etape("Infos GED PC et instance");
        foreach (var (type, id, operation) in new[] { ("PROCEDURE_COLLECTIVE", idPc, "Infos GED PC"), ("INSTANCE", idInstance, "Infos GED instance") })
        {
            if (id is not int entite) continue;
            var pieces = await Lignes("""
                SELECT VGIDX_ID_VGIDX, VGIDX_DATE_RECEPTION, VGIDX_NATURE_DOC, VGIDX_TYPE_DEPOSANT, VGIDX_ID_DEPOSANT, VGIDX_NOM_DEPOSANT, VGIDX_ETAT FROM v2.VIDIGED_INDEX
                WHERE VGIDX_TYPE_ENTITE = @t AND VGIDX_ID_ENTITE = @e AND VGIDX_DATE_RECEPTION <= @m ORDER BY VGIDX_DATE_RECEPTION, VGIDX_ID_VGIDX
                """, ("@t", type), ("@e", entite), ("@m", Maintenant));
            foreach (var p in pieces.Concat(pieces))
                etape.Operation(operation).Ult("ID_VGIDX - Id de l'index VIDIGED", T(p, "VGIDX_ID_VGIDX"))
                    .Ult("Date de réception", p["VGIDX_DATE_RECEPTION"] is DateTime le ? le.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) : "")
                    .Ult("Nature du document", T(p, "VGIDX_NATURE_DOC")).Ult("Lib Nature du document", await LibelleGedAsync("NATURE_DOC", T(p, "VGIDX_NATURE_DOC")))
                    .Ult("Type déposant", T(p, "VGIDX_TYPE_DEPOSANT")).Ult("Id Deposant", T(p, "VGIDX_ID_DEPOSANT"))
                    .Ult("Nom déposant", await NomDeposantAsync(T(p, "VGIDX_TYPE_DEPOSANT"), T(p, "VGIDX_ID_DEPOSANT"), T(p, "VGIDX_NOM_DEPOSANT")))
                    .Ult("Etat du document", T(p, "VGIDX_ETAT")).Ult("Lib Etat du document", await LibelleGedAsync("ETAT", T(p, "VGIDX_ETAT")));
        }
    }

    /// <summary>Etape « éditer évènement attendu et motif » (EDIT_INS) : la demande (T), son numero de paiement en ligne et ce qui lui est reclame (TA, TA1 : les motifs non survenus).</summary>
    public async Task EvenementAttenduAsync()
    {
        var etape = Flux.Etape("éditer évènement attendu et motif");
        if (Edition.IdDemande is not int id || await Ligne("SELECT Id AS DMND_ID_DMND, NumeroDemande AS DMND_NUM_DEMANDE FROM rcs.Demande WHERE Id = @d", ("@d", id)) is not { } d) return;
        var attendu = await Ligne("SELECT TOP (1) Id FROM rcs.Reclamation WHERE IdDemande = @d ORDER BY Id", ("@d", id));
        // ULT_7EPAIEMENT : les six derniers chiffres hexadecimaux de l'empreinte SHA-1 de l'identifiant de la demande.
#pragma warning disable CA5350 // le numero que le client saisit sur le site de RIG v2, pas une protection
        var empreinte = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(id.ToString(CultureInfo.InvariantCulture))));
#pragma warning restore CA5350
        etape.Operation("évènement attendu").Ult("N° de demande", T(d, "DMND_NUM_DEMANDE")).Ult("Num ePaiement", empreinte[^6..]);
        if (attendu is null) return;
        foreach (var m in await Lignes("SELECT Id, Motif, Texte FROM rcs.ReclamationMotif WHERE IdReclamation = @e AND EstLeve = 0 ORDER BY Id", ("@e", attendu["Id"]!)))
            etape.Operation("motif évènement").Ult("code motif", T(m, "Motif")).Ult("éditer texte motif", T(m, "Texte"));
    }

    /// <summary>Operation « Paiement site local » de l'etape « Encaissement » (5E1) : la carte bancaire du site, son courriel et l'heure de la banque.</summary>
    private async Task PaiementEnLigneAsync(FluxXml.Noeud etape, int idEncaissement)
    {
        if (await Ligne("SELECT TOP (1) IdPaybox AS TRSCT_ID_PAYBOX, Courriel AS TRSCT_ADRESSE_EMAIL, HeureRetour AS TRSCT_HEURE_RETOUR_BANQUE FROM fac.PaiementEnLigne WHERE IdEncaissement = @e ORDER BY Id", ("@e", idEncaissement)) is not { } t) return;
        etape.Operation("Paiement site local").Ult("Id Paybox", T(t, "TRSCT_ID_PAYBOX")).Ult("Courriel", T(t, "TRSCT_ADRESSE_EMAIL")).Ult("Paiement en ligne", "Paiement en ligne")
            .Ult("afficher heure retour banque", T(t, "TRSCT_HEURE_RETOUR_BANQUE"));
    }

    // ------------------------------------------------------------------------------------------------------------- L'INSTANCE : SAISINE, AUDIENCE DU CALENDRIER

    /// <summary>« Vu l'acte de saisine » (ULT_EV_ACTSAIS) : la requete du procureur (code acte ISO 02, auteur 3), avec chaque defendeur ; celle d'un autre, avec chaque demandeur ; rien pour
    /// une assignation. Le nom d'une partie porte sa civilite abregee, sauf PM et ND ; son adresse est sur une ligne, sans « | ».</summary>
    private async Task<string> VuActeDeSaisineAsync(int idInstance, string codeActe)
    {
        if (codeActe.Length == 0 || await Ligne("SELECT CodeActe AS R_CODEACTEPR_ISO, AuteurSaisine AS R_CODEACTEPR_AUTEUR_SAISINE FROM pcol.TypeActeProcedure WHERE Code = @c", ("@c", codeActe)) is not { } acte || T(acte, "R_CODEACTEPR_ISO") != "02") return "";
        var procureur = T(acte, "R_CODEACTEPR_AUTEUR_SAISINE") == "3";
        var texte = procureur ? "Vu la requête de Monsieur le Procureur de la République et les motifs y exposés, concernant" : "Vu la requête qui précède et les moyens exposés par :";
        foreach (var p in await Lignes("""
                SELECT Civilite AS PRT_CIVILITE, Denomination AS PRT_DESIGNATION, Siren AS PRT_SIREN, IdDossierRcs AS PRT_ID_DSRCS, CodeGreffe AS PRT_CODE_GREFFE, IdAdresse AS PRT_ID_ADRBS FROM pcol.PartieNommee WHERE IdInstance = @i AND QualitePartie LIKE @q ORDER BY Ordre, Id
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
            SELECT TOP 1 p.Id, a.EstAudience, a.DateAudience, CASE WHEN p.HeureAppel IS NULL OR p.HeureAppel = '' THEN REPLACE(a.Heure, ':', 'h') ELSE REPLACE(p.HeureAppel, ':', 'h') END AS Heure, j.Civilite AS JUG_CIVILITE, j.Patronyme AS JUG_NOM
            FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id LEFT JOIN pcol.Juge AS j ON j.Id = a.IdJuge WHERE p.IdInstance = @i ORDER BY a.DateAudience DESC, a.Heure DESC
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
          .Ult("Code Affaire texte de loi", FluxModelesHtml.Texte(await Scalaire("SELECT TexteLoi AS R_CODEAFFAIR_TEXTES_LEGAUX FROM pcol.TypeAffaire WHERE Code = @c", ("@c", T(i, "INSTN_CODE_AFFAIRE")))))
          .Ult("Dev Edition Contradictoire", FluxModelesHtml.Texte(await Scalaire("""
              SELECT TOP 1 Contradictoire.LibelleDeveloppe FROM pcol.Decision INNER JOIN pcol.Contradictoire ON Decision.Contradictoire = Contradictoire.Code WHERE Decision.IdInstance = @i ORDER BY Decision.DatePrevue DESC
              """, ("@i", id))));
        var calendrier = await Ligne("""
            SELECT TOP 1 a.DateAudience, REPLACE(a.Heure, ':', 'h') AS Heure FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id INNER JOIN pcol.TypeClassement AS t ON t.Code = p.TypeClassement
            WHERE a.EstAudience = 1 AND p.IdInstance = @i AND t.EstDeCalendrier = 1 ORDER BY a.DateAudience DESC, a.Heure
            """, ("@i", id));
        op.Ult("audience pour calendrier", T(calendrier, "DateAudience")).Ult("heure pour calendrier", T(calendrier, "Heure"));
    }

    /// <summary>« Président audience » et « Greffier audience » (EDIT_INS) de l'appel <paramref name="idAppel"/> : le premier siegeant de sa composition et son greffier.</summary>
    private async Task<(string President, string Greffier)> CompositionAsync(object? idAppel)
    {
        if (idAppel is not int id) return ("", "");
        async Task<string> Lire(string sql) => FluxModelesHtml.Texte(await Scalaire(sql, ("@a", id)));
        return (await Lire("""
                SELECT ISNULL(c.LibelleDeveloppe + ' ', '') + ISNULL(j.Prenom + ' ', '') + j.Patronyme FROM pcol.AppelAffaire AS p INNER JOIN pcol.Siege AS s ON s.IdComposition = p.IdComposition
                INNER JOIN pcol.Juge AS j ON j.Id = s.IdJuge LEFT JOIN ref.Civilite AS c ON c.Code = j.Civilite WHERE s.NumeroOrdre = 1 AND p.Id = @a
                """),
            await Lire("""
                SELECT ISNULL(c.LibelleDeveloppe + ' ', '') + ISNULL(g.Prenom + ' ', '') + g.Nom FROM pcol.AppelAffaire AS p INNER JOIN pcol.Composition AS m ON m.Id = p.IdComposition
                INNER JOIN ref.GreffierAssermente AS g ON g.Id = m.IdGreffierAssermente LEFT JOIN ref.Civilite AS c ON c.Code = g.Civilite WHERE p.Id = @a
                """));
    }

    // ------------------------------------------------------------------------------------------------------------- LE DOSSIER RCS D'UNE PC OU D'UNE PREVENTION

    /// <summary>Operation « Inscrit PM » (2PD1, 2R91) : la societe inscrite du dossier RCS, sa forme et son capital (« Récupérer type et montant » : fixe, ou le minimum puis le maximum
    /// statutaire d'un capital variable) ; rien sans societe inscrite.</summary>
    private async Task InscritPmAsync(FluxXml.Noeud etape, object? idDossier)
    {
        if (idDossier is not int id || await Ligne("""
                SELECT IdInscrit, FormeJuridique, NomCommercial, Sigle, MontantCapital, EstCapitalVariable, CapitalMinimum, CapitalMaximum, MonnaieCapital FROM rcs.InscritMoral WHERE IdDossier = @d
                """, ("@d", id)) is not { } p) return;
        var (type, montant) = ("au capital fixe de", Montant(p, "MontantCapital"));
        if (T(p, "EstCapitalVariable") == "1")
        {
            (type, montant) = ("", "");
            if (p["CapitalMinimum"] is not null) (type, montant) = ("au capital variable minimum de", Montant(p, "CapitalMinimum"));
            if (p["CapitalMaximum"] is not null) (type, montant) = ("au capital variable maximum de", Montant(p, "CapitalMaximum"));
        }
        var forme = T(p, "FormeJuridique");
        etape.Operation("Inscrit PM").Ult("ID_INSPM : ID inscrit personne morale", T(p, "IdInscrit")).Ult("Forme juridique", await Reference("FORME_JURIDIQUE_UTI", "FORMEJURID", forme))
            .Ult("Forme juridique Abrégée", await Reference("FORME_JURIDIQUE_UTI", "FORMEJURID", forme, "ABREGE_EDIT")).Ult("Nom commercial", T(p, "NomCommercial")).Ult("Sigle", T(p, "Sigle"))
            .Ult("Type", type).Ult("Montant", montant).Ult("monnaie", await Reference("MONNAIE", "MONNAIE", T(p, "MonnaieCapital")));
    }

    /// <summary>Les operations rares d'« Evenements de procedure » : l'examen futur de la cloture (4CLO attendu), et ce que l'evenement supprime par l'agent a laisse dans les parametres de
    /// l'edition (3801_PRCS_SUPM : le registre doit effacer la mention). <paramref name="tous"/> : l'historique entier de la PC (« Infos EP », 2PB).</summary>
    private async Task EvenementsRaresAsync(FluxXml.Noeud etape, int? idPc, bool tous)
    {
        etape.Operation("Examen futur cloture PC").Ult("Date Eve", idPc is int id ? FluxModelesHtml.Texte(await Scalaire("""
            SELECT MAX(COALESCE(DateFixe, DateMinimale, DateMaximale)) FROM pcol.Evenement WHERE TypeEvenement = '4CLO' AND EstSurvenu = 0 AND EstDelaiExpire = 0 AND IdProcedure = @p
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
                SELECT Id AS EVNPR_ID_EVNPR, DateEvenement AS EVNPR_DATE, DateFixe AS EVNPR_DATE_FIXE, DateMinimale AS EVNPR_DATE_MINI, DateMaximale AS EVNPR_DATE_MAXI, Texte AS EVNPR_TEXTE, TypeEvenement AS EVNPR_CODE_EVE_PRO FROM pcol.Evenement WHERE IdProcedure = @p
                ORDER BY COALESCE(DateEvenement, DateFixe, DateMinimale, DateMaximale), Id
                """, ("@p", pc)))
            etape.Operation("Infos EP").Ult("ID_EVNPR : ID évènement procédure", T(e, "EVNPR_ID_EVNPR")).Ult("Date", T(e, "EVNPR_DATE")).Ult("Date Fixe", T(e, "EVNPR_DATE_FIXE")).Ult("Texte", T(e, "EVNPR_TEXTE"))
                .Ult("Date Mini", T(e, "EVNPR_DATE_MINI")).Ult("Date Maxi", T(e, "EVNPR_DATE_MAXI")).Ult("Code Eve", T(e, "EVNPR_CODE_EVE_PRO"));
    }

    /// <summary>Etape « Elements actif » (2P3, EDIT_EP) : le repreneur de chaque actif cede ; « * », la valeur de depart de la zone, sans actif saisi.</summary>
    public async Task ElementsActifAsync(int? idPc)
    {
        var etape = Flux.Etape("Elements actif");
        var actifs = idPc is int id ? await Lignes("SELECT Cessionnaire AS ELMAC_CESSIONNAIRE FROM pcol.ElementActif WHERE IdProcedure = @p ORDER BY Ordre, Id", ("@p", id)) : [];
        if (actifs.Count == 0) etape.Operation("Elements actif").Ult("Cessionnaire", "*");
        foreach (var a in actifs) etape.Operation("Elements actif").Ult("Cessionnaire", T(a, "ELMAC_CESSIONNAIRE"));
    }

    /// <summary>L'instance d'une fiche de prevention (EDIT_PRV) : sa « Date Audience » est la derniere audience de l'instance la plus recente de la prevention ; « * » sans audience.</summary>
    public async Task InstanceDePreventionAsync(int? idInstance, int? idPrevention)
        => await InstanceAsync(idInstance, ecriteSansInstance: true, dateAudience: idPrevention is int id && await Scalaire("""
            SELECT MAX(a.DateAudience) FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON a.Id = p.IdAudience
            WHERE p.IdInstance = (SELECT TOP (1) Id FROM pcol.Instance WHERE IdPrevention = @p ORDER BY DateEnrolement DESC)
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
                SELECT d.NumeroGestion, d.Siren, d.TypeRcs, i.IdAdresse, m.IdInscrit AS IdMoral, m.Denomination, m.FormeJuridique, m.DateDissolution,
                       p.IdInscrit AS IdPhysique, p.Civilite, p.Prenom, p.NomUsage, p.Patronyme, p.DateNaissance, p.LieuNaissance
                FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS i ON i.Id = d.IdIdentite LEFT JOIN rcs.InscritMoral AS m ON m.IdDossier = d.Id LEFT JOIN rcs.InscritPhysique AS p ON p.IdDossier = d.Id
                WHERE d.Id = @d
                """, ("@d", id)) is not { } d) return;
        // GetAdresseComplete ecrit l'adresse en majuscules.
        var adresse = (await AdresseLignes(d["IdAdresse"])).Replace(";cr;;lf;", "\n", StringComparison.Ordinal).ToUpperInvariant();
        // Une somme SQL : vide des qu'un des trois manque.
        var personne = d["Civilite"] is null || d["Prenom"] is null || d["NomUsage"] is null ? "" : $"{T(d, "Civilite")} {T(d, "Prenom")} {T(d, "NomUsage")}";
        var ville = FluxModelesHtml.Texte(await Scalaire("SELECT Ville FROM ref.Greffe WHERE Code = @c", ("@c", await CodeGreffeAsync())));
        etape.Operation("Info sur le Dossier RCS").Ult("ID_DSRCS : ID dossier RCS", id.ToString(System.Globalization.CultureInfo.InvariantCulture)).Ult("Num gestion", T(d, "NumeroGestion")).Ult("SIREN - N° SIREN", T(d, "Siren"))
            .Ult("type de dossier RCS", T(d, "TypeRcs")).Ult("RCS Ville", (T(d, "TypeRcs") == "AC" ? "RCSAC " : "RCS ") + ville)
            .Ult("Adresse", adresse).Ult("Adresse avec sauts de ligne", adresse.Replace("\n", ";cr;;lf;", StringComparison.Ordinal))
            .Ult("Denomination", d["Denomination"] is null ? personne : T(d, "Denomination")).Ult("civ Nom prénom PP", personne)
            .Ult("Date de Naissance", T(d, "DateNaissance")).Ult("Lieu de Naissance", T(d, "LieuNaissance"));
        if (d["IdPhysique"] is not null)
            etape.Operation("info Inscrit PP").Ult("ID_INSPP", T(d, "IdPhysique")).Ult("civilité", T(d, "Civilite")).Ult("patronyme", T(d, "Patronyme")).Ult("nom d'usage", T(d, "NomUsage"))
                .Ult("prénom d'usage", T(d, "Prenom")).Ult("date naissance", T(d, "DateNaissance")).Ult("lieu de naissance", T(d, "LieuNaissance"));
        if (d["IdMoral"] is not null)
            etape.Operation("info Inscrit PM").Ult("ID_INSPM", T(d, "IdMoral")).Ult("dénomination d'usage", T(d, "Denomination")).Ult("forme juridique", T(d, "FormeJuridique"))
                .Ult("Date de dissolution", T(d, "DateDissolution"));
        etape.Operation("Info Activité").Ult("activité déclarée", FluxModelesHtml.Texte(await Scalaire("SELECT TOP (1) ActiviteDeclaree FROM rcs.Activite WHERE IdDossier = @d AND Niveau = N'Inscrit' ORDER BY Id", ("@d", id))));
    }
}
