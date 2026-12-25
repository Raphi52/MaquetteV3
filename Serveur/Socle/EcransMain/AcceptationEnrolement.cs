using System.Data;
using System.Globalization;
using System.Text;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// ACCEPTER UN ENROLEMENT RECU D'UN AVOCAT (« Consultation judiciaire », PROC_CJUD, mode CJUDINFOG) : l'affaire creee depuis le flux de la
/// plateforme. Lot 17 du plan-9ec7f16d, 23/12/2026 ; appele par EcritureConsultationJud.
///
/// SOURCE (RIG v2) : PROC_CJUD.cs:440-479 et :1360-1445 ; Instance.CreateInstanceFromXmlRPJCEnr (RigMetier\JUDICIAIRE\Instance.cs:3568-3756) ;
/// Partie.CreatePartieFromXmlRPJCEnr, Personne et Avocat (Partie.cs:493-560, :853-985) ; NoteProcedure.cs:184-469 ; AppelAffaire.cs:708-730.
/// CE QUI S'ECRIT, comme les 509 enrolements acceptes depuis 2025 dans RIG_DEV :
///   - v2.INSTANCE : le code affaire, la nature et la delivrance traduits du flux ; acte « ASS », sa date celle de la premiere assignation ;
///     saisine = le jour de la demande, enrolement = aujourd'hui ; origine « RPVA » ; role et repertoire general numerotes ;
///   - v2.PARTIE : les defendeurs « F » puis les demandeurs « D », avec leur avocat (postulant ou plaidant), leur adresse, leur assignation ;
///   - pcol.AppelAffaire : la premiere audience, classement « REF » pour un refere (type 09), « ANL » sinon ;
///   - v2.NOTE_PROCEDURE : le paiement (note 1) et les tarifs (note 2), au texte de RIG v2 ;
///   - v2.DEMAT_RPJC_ENR : accepte, a renvoyer a la plateforme ; la demande validee, au role de l'affaire.
/// Un code que la V3 ne sait pas traduire, une audience introuvable, une partie sans nom : REFUSE, rien d'ecrit ; RIG v2 ouvre sa saisie pour que
/// l'agent complete ; la V3 offre le code affaire, la nature et la date de l'acte : depuis 2025, 509 audiences sur 509 et tous les codes transmis etaient connus du greffe.
/// PUIS (lot 29 du plan-9ec7f16d, 25/12/2026) : l'evenement d'enrolement et son placet, la facture, l'assignation classee au dossier numerique (Echanges/AvocatsAcceptation.cs).
/// « Vérifier » rend, sans rien ecrire, le code affaire, le client, le mode et les articles que l'agent relit avant de valider.
/// </summary>
internal static class AcceptationEnrolement
{
    private const string Assignation = "ASS", Refere = "09";
    /// <summary>Le separateur des listes de correspondances, passe en parametre : LectureV2 refuse un point-virgule dans le texte d'une lecture.</summary>
    private const string Separateur = ";";
    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    private sealed class Refus(string motif) : Exception(motif);

    internal sealed record Partie(string Qualifiant, string Civilite, string Designation, string Siren, Dictionary<string, object?> Reste, XmlNode? Adresse = null);

    /// <summary>L'enrolement a accepter : sa ligne DEMAT_RPJC_ENR, sa demande et son affaire.</summary>
    internal sealed record Recu(int Id, int IdDemande, string NumeroDemande, int IdAffaire, DateTime DemandeLe, string Reference, string EtatFlux);

    /// <summary>Accepte l'enrolement <paramref name="id"/> ; leve rien : un refus est rendu, la transaction du geste est alors annulee. <paramref name="lirePieces"/> : les pieces
    /// de l'avocat, dans la base commune (vide : la V3 ne les a pas recues).</summary>
    internal static async Task<IssueGeste> AccepterAsync(GesteEnCours geste, int id, Func<int, CancellationToken, Task<IReadOnlyList<AvocatsAcceptation.Assignation>>> lirePieces, ILogger journal, CancellationToken ct)
    {
        try { return await EcrireAsync(geste, id, lirePieces, journal, ct); }
        catch (AvocatsAcceptation.Impossible e) { return IssueGeste.Refuser(e.Message + " Rien n'est enregistré."); }
        catch (Refus e) { return IssueGeste.Refuser(e.Message + " Rien n'est enregistré."); }
        catch (Exception e) when (e is XmlException or FormatException) { return IssueGeste.Refuser($"Le flux de cet enrôlement ne se lit pas ({e.Message}). Rien n'est enregistré."); }
    }

    private static async Task<IssueGeste> EcrireAsync(GesteEnCours geste, int id, Func<int, CancellationToken, Task<IReadOnlyList<AvocatsAcceptation.Assignation>>> lirePieces, ILogger journal, CancellationToken ct)
    {
        byte[] flux;
        int idDemande, idAffaire;
        DateTime demandeLe;
        string reference, etatFlux, cnbf, numeroDemande;
        await using (var r = await geste.LireAsync("""
            SELECT e.RPJCE_FLUX, e.RPJCE_ID_DMND, e.RPJCE_DATE_DEMANDE, e.RPJCE_REFERENCE_DEMANDE, e.RPJCE_ETAT, d.DMND_ID_AFFRE, e.RPJCE_CNBF_DEMANDE, d.DMND_NUM_DEMANDE
            FROM v2.DEMAT_RPJC_ENR AS e WITH (UPDLOCK, HOLDLOCK) LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = e.RPJCE_ID_DMND
            WHERE e.RPJCE_ID_RPJCE = @id AND ISNULL(e.RPJCE_ETAT_TRAITEMENT_RIG, '') = ''
            """, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) throw new Refus("Cet enrôlement vient d'être traité.");
            flux = r[0] as byte[] ?? throw new Refus("Le flux de cet enrôlement n'est pas dans la base du greffe.");
            idDemande = r[1] as int? ?? throw new Refus("Cet enrôlement n'a pas de demande RIG.");
            demandeLe = r[2] as DateTime? ?? throw new Refus("Cet enrôlement n'a pas de date de demande.");
            (reference, etatFlux) = ((r[3] as string ?? "").Trim(), (r[4] as string ?? "").Trim());
            idAffaire = r[5] as int? ?? throw new Refus("La demande de cet enrôlement n'a pas d'affaire.");
            (cnbf, numeroDemande) = ((r[6] as string ?? "").Trim(), (r[7] as string ?? "").Trim());
        }
        var doc = new XmlDocument { XmlResolver = null };
        doc.Load(new MemoryStream(flux));
        if (EnrolementsSiteWeb.EstDuSite(doc)) return await EnrolementsSiteWeb.AccepterAsync(geste, new Recu(id, idDemande, numeroDemande, idAffaire, demandeLe, reference, etatFlux), doc, lirePieces, journal, ct);
        var racine = doc.SelectSingleNode("demandeEnrolement") ?? throw new Refus("Le flux de cet enrôlement n'est pas une demande d'enrôlement.");

        // Le code affaire et la nature : ceux que l'agent choisit, sinon ceux du flux ; la nature propre a un code affaire l'emporte (CboCodeAffaire_ChangementValeur, OPE_INSTANCE.cs:583-592).
        string Saisi(string champ) => (geste.Valeur(TraitementEnrolement.Section, champ) ?? "").Trim();
        var codeAffaire = Saisi(TraitementEnrolement.CodeAffaire) is { Length: > 0 } choisi ? choisi
            : await TraduireAsync(geste, "CODE_AFFAIRE", Texte(racine, "assignation/codeTypeAssignation"), "le type d'assignation", ct) ?? throw new Refus("Le flux ne dit pas le type d'assignation.");
        var code = await CodeAffaireAsync(geste, codeAffaire, Assignation, ct) ?? throw new Refus($"Le code affaire {codeAffaire} n'existe pas au greffe.");
        var nature = Saisi(TraitementEnrolement.Nature) is { Length: > 0 } voulue ? await NatureSaisieAsync(geste, voulue, ct)
            : await NatureDuCodeAsync(geste, codeAffaire, ct) ?? await NatureAsync(geste, Texte(racine, "assignation/codeNatureContentieux"), ct);
        var premier = racine.SelectSingleNode("defendeur") ?? throw new Refus("Le flux ne porte aucun défendeur.");
        var delivrance = await TraduireAsync(geste, "DELIVRANCE", Texte(premier, "codeModeSignification"), "le mode de signification", ct);

        var defendeurs = new List<Partie>();
        foreach (XmlNode n in racine.SelectNodes("defendeur")!) defendeurs.Add(await PartieAsync(geste, n, "defendeur", "F", ct));
        var demandeurs = new List<Partie>();
        foreach (XmlNode n in racine.SelectNodes("demandeur")!) demandeurs.Add(await PartieAsync(geste, n, "demandeur", "D", ct));
        if (demandeurs.Count == 0) throw new Refus("Le flux ne porte aucun demandeur.");
        var audience = await AudienceAsync(geste, racine.SelectSingleNode("audience"), ct);

        var avocats = new[] { "PRT_ID_MNDTR_POS", "PRT_ID_MNDTR_PLAI" }.Select(c => demandeurs[0].Reste.GetValueOrDefault(c)).OfType<int>().ToList();
        var prevu = await AvocatsAcceptation.PrevoirAsync(geste, code, nature, Assignation, [.. demandeurs.Concat(defendeurs).Select(p => (p.Qualifiant, p.Designation))], avocats,
            Texte(racine, "paiement/paiementCompteGreffe/identifiantCompteClient"), cnbf, demandeLe.Date, ct);
        geste.Proposer(TraitementEnrolement.Section, TraitementEnrolement.Nature, nature);
        // La date de l'acte transmise peut suivre la saisine (enrolement 2935 : l'avocat s'est trompe) : RIG v2 la refuse aussi, et l'agent la corrige.
        var acte = Saisi(TraitementEnrolement.DateActe) is not { Length: > 0 } jour ? defendeurs.Select(d => d.Reste["PRT_DATE_ACTE"] as DateTime?).Min()
            : DateTime.TryParse(jour, Francais, DateTimeStyles.None, out var lue) ? lue.Date : throw new Refus($"« {jour} » n'est pas une date.");
        geste.Proposer(TraitementEnrolement.Section, TraitementEnrolement.DateActe, acte?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "");
        var pieces = geste.Demande.Verifier ? [] : await lirePieces(id, ct);

        var saisie = new InstanceSaisie(codeAffaire, nature, "", Assignation, acte, demandeLe.Date, geste.Maintenant.Date, null);
        if (VerifierDates(saisie) is { } dates) throw new Refus(dates);
        // La premiere ecriture : les controles sont passes, « Vérifier » s'arrete la.
        foreach (var p in defendeurs.Concat(demandeurs)) p.Reste["PRT_ID_ADRBS"] = p.Adresse is null ? null : await AdresseAsync(geste, p.Adresse, p.Qualifiant == "D" ? "Demandeur" : "Defendeur", p.Designation, ct);
        PartieSaisie Saisie(Partie p) => new(p.Civilite, p.Designation, p.Siren);
        var (instance, refus) = await CreerInstanceAsync(geste, code, saisie, idAffaire, Saisie(demandeurs[0]), "D", Saisie(defendeurs[0]), "F", ct);
        if (instance is null) throw new Refus(refus ?? "Le numéro de rôle n'a pas pu être attribué.");
        await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_DELIVRANCE = @d, INSTN_DEMAT_ORIGINE = 'RPVA' WHERE INSTN_ID_INSTN = @i", ct,
            new SqlParameter("@d", (object?)delivrance ?? DBNull.Value), new SqlParameter("@i", instance.Id));
        foreach (var cote in new[] { defendeurs, demandeurs }) await EcrirePartiesAsync(geste, instance.Id, cote, ct);
        await InsererAsync(geste, "pcol.AppelAffaire", "Id", new Dictionary<string, object?>
        {
            ["IdInstance"] = instance.Id, ["NumeroOrdre"] = (short)1, ["IdAudience"] = audience.Id, ["TypeClassement"] = code.TypeInstance == Refere ? "REF" : "ANL", ["HeureAppel"] = audience.Convocation,
            ["EtatPreparation"] = "0", ["EtatRetour"] = "0",
        }, ct);
        var ordre = 0;
        foreach (var note in new[] { await PaiementAsync(geste, racine.SelectSingleNode("paiement"), ct), Tarifs(racine) })
            if (note.Length > 0)
                await InsererAsync(geste, "v2.NOTE_PROCEDURE", "NTPRC_ID_NTPRC", new Dictionary<string, object?>
                {
                    ["NTPRC_ID_INSTN"] = instance.Id, ["NTPRC_NUM_ORDRE"] = (short)++ordre, ["NTPRC_TEXTE_NOTE"] = note, ["NTPRC_DIFFUSABLE"] = false,
                }, ct);

        await CloreAsync(geste, id, idDemande, instance, AvocatsRpva.EtatTraite, ct);
        var (suite, traces) = await AvocatsAcceptation.EcrireAsync(geste, prevu, instance, new DemandeCreee(idDemande, numeroDemande, idAffaire), demandeLe.Date, demandeLe, pieces, journal, ct);
        return IssueGeste.Ecrit($"Enrôlement accepté : affaire {instance.NumRole}, « {instance.NomCourant} », audience du {audience.Date.ToString("dd/MM/yyyy", Francais)}. {suite}",
            [id.ToString(CultureInfo.InvariantCulture)],
            [new TraceGeste("affaire", $"l'affaire {instance.NumRole} depuis l'enrôlement RPVA {reference}", instance.Id.ToString(CultureInfo.InvariantCulture), "a cree",
                new { Etat = etatFlux, Traitement = "" }, new { Etat = "2", Traitement = "A", instance.NumRole, instance.NumRepGeneral, Code = codeAffaire, Demandeurs = demandeurs.Count, Defendeurs = defendeurs.Count }), .. traces]);
    }

    /// <summary>Les parties d'un cote, dans leur ordre : la premiere est deja creee avec l'instance (CreerInstanceAsync), les autres s'ajoutent.</summary>
    internal static async Task EcrirePartiesAsync(GesteEnCours geste, int idInstance, IReadOnlyList<Partie> cote, CancellationToken ct)
    {
        for (var i = 0; i < cote.Count; i++)
        {
            var p = cote[i];
            var reste = new Dictionary<string, object?>(p.Reste) { ["PRT_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant() };
            if (i == 0)
            {
                var noms = reste.Keys.Select((c, k) => (c, p: "@v" + k)).ToList();
                await geste.EcrireAsync($"UPDATE v2.PARTIE SET {string.Join(", ", noms.Select(n => $"{n.c} = {n.p}"))} WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE = @q", ct,
                    [new SqlParameter("@i", idInstance), new SqlParameter("@q", p.Qualifiant), .. noms.Select(n => Parametre(n.p, reste[n.c]))]);
                continue;
            }
            foreach (var (c, v) in new (string, object?)[]
            {
                ("PRT_ID_INSTN", idInstance), ("PRT_NUM_ORDRE", (short)(i + 1)), ("PRT_CIVILITE", p.Civilite), ("PRT_DESIGNATION", p.Designation), ("PRT_NOM", p.Designation), ("PRT_SIREN", p.Siren.Length > 0 ? p.Siren : null),
                ("PRT_QUALIF_PARTIE", p.Qualifiant), ("PRT_EDITION_JUGEMENT", "D"), ("PRT_MANDATAIRE_EDITION_JUGEMENT", "D"), ("PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT", "D"),
            }) reste[c] = v;
            await InsererAsync(geste, "v2.PARTIE", "PRT_ID_PRT", reste, ct);
        }
    }

    /// <summary>L'enrolement accepte, a l'etat <paramref name="etatFlux"/> (« 2 », a renvoyer a la plateforme des avocats) ; sa demande validee, rattachee a l'affaire.</summary>
    internal static async Task CloreAsync(GesteEnCours geste, int id, int idDemande, InstanceCreee instance, string etatFlux, CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE v2.DEMAT_RPJC_ENR SET RPJCE_ETAT_TRAITEMENT_RIG = 'A', RPJCE_ETAT = @etat, RPJCE_DATE_TRAITEMENT_RIG = @le, RPJCE_ID_INSTN = @i WHERE RPJCE_ID_RPJCE = @id;
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V', DMND_EN_COURS = 0, DMND_DATE_VALIDATION = @le, DMND_NUM_INDICATIF = LEFT(@role, 14), DMND_LES_NUMEROS = LEFT(@numeros, 128) WHERE DMND_ID_DMND = @d;
            """, ct, Parametre("@le", geste.Maintenant), new SqlParameter("@etat", etatFlux), new SqlParameter("@i", instance.Id), new SqlParameter("@id", id), new SqlParameter("@role", instance.NumRole),
            new SqlParameter("@numeros", $"{instance.NumRole} {instance.NumRepGeneral}".Trim()), new SqlParameter("@d", idDemande));
        await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
        {
            ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = VerrouDemandeV2.SequenceurInstance, ["DSSDM_VALEUR_SEQUENCEUR"] = instance.Id.ToString(CultureInfo.InvariantCulture),
        }, ct);
        await EcrireLigneRapportAsync(geste, idDemande, await IdV2Async(geste, ct), 1, "V", ct);
    }

    internal static SqlParameter Parametre(string nom, object? v) => v is DateTime ? new SqlParameter(nom, SqlDbType.DateTime) { Value = v } : new SqlParameter(nom, v ?? DBNull.Value);

    /// <summary>Le texte d'un noeud ; null s'il manque ou s'il est vide, comme un DBString de RIG v2.</summary>
    private static string? Texte(XmlNode noeud, string chemin) => noeud.SelectSingleNode(chemin)?.InnerText is { Length: > 0 } t ? t : null;

    /// <summary>TableRef.RecupInfoGreffe : la valeur RIG d'un code de la plateforme, la premiere si plusieurs. Sans traduction, RIG v2 garde le code brut et le dit en anomalie ;
    /// la V3 refuse.</summary>
    private static async Task<string?> TraduireAsync(GesteEnCours geste, string table, string? code, string quoi, CancellationToken ct)
    {
        if (code is null) return null;
        var requete = table switch
        {
            "CODE_AFFAIRE" => "SELECT TOP (1) R_CODEAFFAIR_VALEUR FROM v2.CODE_AFFAIRE WHERE CHARINDEX(@s + @c + @s, @s + R_CODEAFFAIR_INFOGREFFE + @s) > 0 ORDER BY R_CODEAFFAIR_VALEUR",
            "DELIVRANCE" => "SELECT TOP (1) R_DELIVRANCE_VALEUR FROM v2.DELIVRANCE WHERE CHARINDEX(@s + @c + @s, @s + R_DELIVRANCE_INFOGREFFE + @s) > 0 ORDER BY R_DELIVRANCE_VALEUR",
            _ => $"SELECT TOP (1) Code FROM {ListeDeCodes.Referentiel(table).Table} WHERE CHARINDEX(@s + @c + @s, @s + CodeInfogreffe + @s) > 0 ORDER BY Code",
        };
        await using var r = await geste.LireAsync(requete, ct, new SqlParameter("@c", code), new SqlParameter("@s", Separateur));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : throw new Refus($"Le greffe n'a pas de correspondance pour {quoi} « {code} » de la plateforme : complétez la table {table}.");
    }

    /// <summary>La nature propre a un code affaire (ARJ : 4AE), null s'il les admet toutes.</summary>
    private static async Task<string?> NatureDuCodeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT R_CODEAFFAIR_NATURE_AFF FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && r[0] is string n && n.Trim().Length > 0 ? n.Trim() : null;
    }

    private static async Task<string> NatureSaisieAsync(GesteEnCours geste, string nature, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT R_NATUREAFFA_VALEUR FROM v2.NATURE_AFFAIRE WHERE R_NATUREAFFA_VALEUR = @c", ct, new SqlParameter("@c", nature));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : throw new Refus($"« {nature} » n'est pas une nature d'affaire du greffe.");
    }

    /// <summary>NATURE_AFFAIRE.GetNatureAffaireByISO : la premiere nature utilisable en saisie.</summary>
    private static async Task<string> NatureAsync(GesteEnCours geste, string? iso, CancellationToken ct)
    {
        if (iso is null) throw new Refus("Le flux ne dit pas la nature du contentieux.");
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) R_NATUREAFFA_VALEUR FROM v2.NATURE_AFFAIRE WHERE CHARINDEX(@s + @iso + @s, @s + ISNULL(R_NATUREAFFA_ISO, '') + @s) > 0
            ORDER BY R_NATUREAFFA_UTILISABLE_SAISIE DESC, R_NATUREAFFA_VALEUR
            """, ct, new SqlParameter("@iso", iso), new SqlParameter("@s", Separateur));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : throw new Refus($"Le greffe n'a pas de nature d'affaire pour le code « {iso} » de la plateforme.");
    }

    private static async Task<Partie> PartieAsync(GesteEnCours geste, XmlNode noeud, string cote, string qualifiant, CancellationToken ct)
    {
        var physique = noeud.SelectSingleNode(cote + "PersonnePhysique");
        var personne = noeud.SelectSingleNode(cote + "PersonneMorale") ?? physique ?? throw new Refus($"Un {cote} du flux n'est ni une personne physique ni une personne morale.");
        var designation = Texte(personne, "denomination") ?? (Texte(personne, "nom") is { } nom ? $"{nom} {Texte(personne, "prenom")}".Trim() : throw new Refus($"Un {cote} du flux n'a pas de nom."));
        var civilite = Texte(personne, "denomination") is not null ? "PM" : await TraduireAsync(geste, "CIVILITE", Texte(personne, "civilite"), "la civilité", ct) ?? throw new Refus($"{designation} n'a pas de civilité dans le flux.");
        var reste = new Dictionary<string, object?>
        {
            ["PRT_MODE_PRESENTATION"] = "A", ["PRT_FORME_JURIDIQUE_UTI"] = await TraduireAsync(geste, "FORME_JURIDIQUE_UTI", Texte(personne, "formeJuridique"), "la forme juridique", ct),
            ["PRT_DATE_NAISSANCE"] = Jour(personne, "dateDeNaissance"),
            ["PRT_DATE_ACTE"] = cote == "defendeur" ? Jour(noeud, "dateAssignation") : null, ["PRT_DELIVRANCE"] = cote == "defendeur" ? await TraduireAsync(geste, "DELIVRANCE", Texte(noeud, "codeModeSignification"), "le mode de signification", ct) : null,
        };
        if (cote == "demandeur") await AvocatsAsync(geste, noeud.SelectNodes("avocatDemandeur")!, reste, ct);
        return new Partie(qualifiant, civilite, designation, (Texte(personne, "numeroSiren") ?? "").Replace(" ", "", StringComparison.Ordinal), reste,
            noeud.SelectSingleNode("adresse" + (cote == "demandeur" ? "Demandeur" : "Defendeur")));
    }

    private static DateTime? Jour(XmlNode noeud, string champ) => Texte(noeud, champ) is { } t ? DateTime.Parse(t, Francais) : null;

    /// <summary>Partie.Avocat : le mandataire du numero CNBF (le dernier saisi) ; seul, il est postulant ; a deux, le plaidant est celui de qualite « 1 ».
    /// Deux plaidants sans postulant (6 fois depuis 2025, souvent le meme avocat transmis deux fois) : RIG v2 laisse le postulant vide et le dit en anomalie, l'agent y porte le dernier ;
    /// la V3 le fait, sinon la demande de provision irait a la partie. Un avocat inconnu du greffe
    /// est une anomalie, que l'ecran montre avant l'acceptation : la partie reste sans mandataire.</summary>
    private static async Task AvocatsAsync(GesteEnCours geste, XmlNodeList avocats, Dictionary<string, object?> reste, CancellationToken ct)
    {
        var plaidants = new List<int>();
        foreach (XmlNode avocat in avocats)
        {
            var personne = avocat.SelectSingleNode("avocatPersonneMorale") ?? avocat.SelectSingleNode("avocatPersonnePhysique");
            if (personne is null || Texte(personne, "numeroCnbf") is not { } cnbf || Texte(avocat, "qualiteAvocat") is not { } qualite) continue;
            await using var r = await geste.LireAsync("SELECT TOP (1) MNDTR_ID_MNDTR FROM v2.MANDATAIRE WHERE MNDTR_ABREGE IS NOT NULL AND MNDTR_ACTIF = 1 AND MNDTR_NUMERO_CNBF = @c ORDER BY MNDTR_ID_MNDTR DESC", ct, new SqlParameter("@c", cnbf));
            if (!await r.ReadAsync(ct)) continue;
            reste[avocats.Count > 1 && qualite == "1" ? "PRT_ID_MNDTR_PLAI" : "PRT_ID_MNDTR_POS"] = r.GetInt32(0);
            reste["PRT_MODE_PRESENTATION"] = "RA";
            if (avocats.Count > 1 && qualite == "1") plaidants.Add(r.GetInt32(0));
        }
        if (plaidants.Count == 0 || reste.ContainsKey("PRT_ID_MNDTR_POS") || avocats.Cast<XmlNode>().Any(a => Texte(a, "qualiteAvocat") != "1")) return;
        reste["PRT_ID_MNDTR_POS"] = plaidants[^1];
        if (plaidants.FindLast(p => p != plaidants[^1]) is var autre and > 0) reste["PRT_ID_MNDTR_PLAI"] = autre; else reste.Remove("PRT_ID_MNDTR_PLAI");
    }

    /// <summary>GetouCreateAdresseFromXMLRPJC : l'adresse, reprise ou creee ; incomplete ou hors de France, elle reste vide (« Adresse non récupérée », en anomalie a l'ecran).</summary>
    private static async Task<int?> AdresseAsync(GesteEnCours geste, XmlNode a, string titre, string designation, CancellationToken ct)
    {
        if (Texte(a, "codePays") is { } pays && await TraduireAsync(geste, "PAYS", pays, $"le pays de {titre.ToLowerInvariant()} {designation}", ct) != "FRA") return null;
        var indice = Texte(a, "indiceDeRepetition") is { Length: 1 } i && char.IsAsciiLetter(i[0]) ? i.ToUpperInvariant() : null;
        return await EcrivainNotificationsLc.AdresseBaseAsync(geste, Texte(a, "numeroDeVoie"), indice, await TraduireAsync(geste, "TYPE_VOIE", Texte(a, "typeDeVoie"), "le type de voie", ct), Texte(a, "libelleDeVoie"),
            Texte(a, "codePostal"), Texte(a, "localite") ?? Texte(a, "bureauDistributeur"), null, null, ct);
    }

    /// <summary>AudienceCabinet.GetAudienceFromXmlRPJC : par son numero, sinon par sa date et son heure. RIG v2 la laisse choisir a l'agent quand elle ne se trouve pas ; la V3 refuse.</summary>
    private static async Task<(int Id, DateTime Date, string? Convocation)> AudienceAsync(GesteEnCours geste, XmlNode? noeud, CancellationToken ct)
    {
        if (noeud is null) throw new Refus("Le flux ne porte pas d'audience.");
        var numero = int.TryParse(Texte(noeud, "numeroAudience"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : (int?)null;
        var (date, heure) = (Jour(noeud, "dateAudience"), Texte(noeud, "heureAudience"));
        var lues = new List<(int Id, DateTime Date)>();
        await using (var r = await geste.LireAsync($"SELECT TOP (2) Id, CONVERT(datetime, DateAudience) FROM pcol.Audience WHERE DateAudience IS NOT NULL AND {(numero is null ? "DateAudience = @d AND ISNULL(Heure, '') = ISNULL(@h, '') AND EstAudience = 1" : "Id = @n")}", ct,
                         new SqlParameter("@n", (object?)numero ?? DBNull.Value), new SqlParameter("@d", SqlDbType.Date) { Value = (object?)date ?? DBNull.Value }, new SqlParameter("@h", (object?)heure ?? DBNull.Value)))
            while (await r.ReadAsync(ct)) lues.Add((r.GetInt32(0), r.GetDateTime(1)));
        return lues.Count == 1 ? (lues[0].Id, lues[0].Date, Texte(noeud, "heureConvocation"))
            : throw new Refus($"{(lues.Count == 0 ? "Aucune audience ne correspond" : "Plusieurs audiences correspondent")} à celle de l'avocat ({date?.ToString("dd/MM/yyyy", Francais)} {heure}{(numero is null ? "" : $", n° {numero}")}).");
    }

    /// <summary>La note des tarifs (Instance.cs:3704-3730), texte de RIG v2 : le TTC n'y est qu'avec une TVA.</summary>
    private static string Tarifs(XmlNode racine)
        => string.Join("\r\n", racine.SelectNodes("tarif")!.Cast<XmlNode>().Select(t => string.Concat(
            new[] { "codeRubrique", "codeNomenclature", "montantHT", "montantTVA" }.Where(c => t.SelectSingleNode(c) is not null).Select(c => $" - {c} : {t.SelectSingleNode(c)!.InnerXml}"))
            + (t.SelectSingleNode("montantTVA") is not null ? $" - montantTTC : {t.SelectSingleNode("montantTTC")?.InnerXml}" : "")));

    /// <summary>La note du paiement (NoteProcedure.CreateNoteProcedureFromXmlRPJCEnr) : une carte bancaire, un paiement differe ou un compte au greffe. Un compte abonne (jamais vu depuis
    /// 2025) n'est pas repris : son mot de passe y serait recopie en clair.</summary>
    private static async Task<string> PaiementAsync(GesteEnCours geste, XmlNode? paiement, CancellationToken ct)
    {
        if (paiement is null) return "";
        var note = new StringBuilder();
        string? B(XmlNode? n, string champ) => n?.SelectSingleNode(champ)?.InnerXml;
        void Ligne(XmlNode n, string champ) { if (B(n, champ) is { } v) note.Append($" - {champ} : {v}\r\n"); }
        async Task Adresse(XmlNode? a)
        {
            if (a is null) return;
            note.Append(" - Adresse : ").Append(B(a, "numeroDeVoie"));
            if (B(a, "indiceDeRepetition") is { } i) note.Append(i.ToUpperInvariant());
            if (B(a, "typeDeVoie") is { } t) note.Append(' ').Append(await TraduireAsync(geste, "TYPE_VOIE", t, "le type de voie", ct));
            foreach (var champ in new[] { "libelleDeVoie", "localite", "complementDeLocalisation", "codePostal", "bureauDistributeur", "codePays", "adresseEmail" }) if (B(a, champ) is { } v) note.Append(' ').Append(v);
            note.Append("\r\n");
        }
        if (paiement.SelectSingleNode("paiementCarteBleue") is { } carte)
        {
            var payeur = carte.SelectSingleNode("identitePayeur");
            if (B(payeur, "nomPayeur") is { } nom) note.Append(" - Nom payeur : ").Append(nom);
            if (B(payeur, "prenomPayeur") is { } prenom) note.Append(' ').Append(prenom).Append("\r\n");
            await Adresse(carte.SelectSingleNode("adressePayeur"));
            foreach (var champ in new[] { "montantFormalite", "referencePaiement", "dateHeurePaiement" }) Ligne(carte, champ);
            if (carte.SelectSingleNode("validationPaiement") is not null) foreach (var champ in new[] { "idTransaction", "numAutorisation" }) Ligne(carte, champ);
        }
        if (paiement.SelectSingleNode("paiementCompteGreffe") is { } compte)
            foreach (var champ in new[] { "codeGreffeCompteClient", "identifiantCompteClient" }) if (B(compte, champ) is { } v) note.Append($"  - {champ} : {v}\r\n");
        var texte = note.ToString();
        return texte.EndsWith("\r\n", StringComparison.Ordinal) ? texte[..^2] : texte;
    }
}
