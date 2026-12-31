using System.Globalization;
using System.Xml.Linq;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Dépôts PC en masse » (PROC_DEPPCM) : CREER le depot d'UNE etape du lot -- un numero de PC, son evenement et sa date ; le mode
/// « par lot » de l'ecran (lot 2 du plan-0b5d53ce) en joue plusieurs, une ligne par PC. Mode d'emploi : EcrivainEcran.cs ; la liste :
/// LecteurDepotsPcEnMasse.cs ; le commun : DepotsPcV2.cs. Plan « RIG v3 100 % fonctionnel », lot 5, 26/11/2026 ; la facture, le
/// certificat, la liste des depots et l'evenement a venir : plan-0b5d53ce, lot 8, 03/12/2026.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_DEPPCM) : PROC_DEPPCM.cs, OPE_ENTITE_JUD_RECHERCHE_DEPPCM.cs,
/// OPE_FACTU_MASSE.cs.
///
/// CONTROLES DE RIG v2, avant toute ecriture (un refus n'ecrit rien ; le champ fautif passe en rouge, en mode par lot sa cellule) :
///   1. le numero de PC est obligatoire : « Veuillez saisir un numéro de PC pour l'étape 1/1. » (_VerifierNumPcNull,
///      PROC_DEPPCM.cs:110-123 ; la saisie V3 porte une etape) ; il designe une PC de la base ;
///   2. le code de l'evenement et sa date sont obligatoires ; le code porte un depot PC (MetierDepotPcObligatoire, ETP_DEPPCM.cs:49 ;
///      ULT_COMBO_CODE_EVE_PRO.cs:79) ;
///   3. la facture de la PC (OPE_FACTU_MASSE : la case « Facturer » cochee quand les articles de l'evenement ont un montant et que la PC
///      n'est pas au forfait, :98-118 ; DepotsPcV2.PreparerFactureAsync) ; le certificat (DepotsPcV2.CertificatPrevuAsync) ;
///   4. l'annonce BODACC du code (DepotsPcV2.AnnonceAsync) : un code « avec BODACC » sans type BODACC est refuse ;
///   5. la numerotation donne le numero de depot : sinon refus, rien d'ecrit.
/// Le controle des doublons (meme PC, meme code, meme date entre deux etapes du lot, PROC_DEPPCM.cs:127-152) est un AVERTISSEMENT de
/// RIG v2 (eTypeErreur.Warning) : la V3 le donne dans le message quand la PC a deja un depot du meme code a la meme date.
///
/// LE LOT (decision du chef, option b, plan-0b5d53ce) : les lignes d'un MEME lot de l'ecran portent un identifiant commun
/// (GesteEcran.Lot, pose par la route /lots) ; la PREMIERE ligne ecrite cree la demande du lot et la liste LDEPPCM, chaque ligne suivante
/// les retrouve (la trace de la liste au journal des gestes porte l'identifiant) et s'y rattache : sa demande fille sur la demande du lot,
/// son numero de PC ajoute au libelle source de la liste (« , », _GetNumerosRoles, PROC_DEPPCM.cs:56-71). Chaque ligne garde sa
/// transaction : une ligne refusee n'ecrit rien et ne bloque pas les autres. Un depot unitaire a sa demande de lot a lui.
///
/// CE QUI S'ECRIT : la demande du LOT (DEPPCM, validee) puis, sur la PC, sa demande fille DEPPCM validee (pc.CreateDemande,
/// OPE_ENTITE_JUD_RECHERCHE_DEPPCM.cs:102-110, DMND_ID_DMND_MERE = le lot, CloturerDemande :379-386), l'evenement survenu et son
/// evenement a venir lie avec leurs textes calcules (EvenementProcedure.ConstructionTexte), la renumerotation des evenements de la PC et le depot numerote (DepotsPcV2.EcrireAsync) ; la facture de la PC
/// sur la demande fille (FactureArticles, OPE_FACTU_MASSE.cs:71-90 : au compte PC, a la date de reference de la PC) ; le certificat
/// « Certificat de dépôt PC - n° » sur la demande fille (_GenererEditions, :337-374) ; la « Liste des dépôts PC crées » (LDEPPCM) sur la
/// demande du lot, ses numeros de PC en libelle source (DoGenererLesDemandesEditions, PROC_DEPPCM.cs:41-60) ; l'annonce BODACC « a envoyer »
/// de l'evenement, envoi le jour (OPE_BODACC.cs:186-190, DepotsPcV2.EcrireAnnonceAsync) ; la PUBLICITE JAL de l'evenement (lot 37 du
/// plan-0b5d53ce : l'operation de publicite de l'evenement, en mode restreint dans l'etape du lot, ETP_DEPPCM.cs:50 ; le texte calcule, le
/// journal du greffe ou celui de « Journal d'annonces légales » ; DepotsPcV2.PubliciteJalAsync puis EcrirePubliciteJalAsync, comme PROC_DEP),
/// dont le texte BODACC lit le journal et la date d'envoi. Trace : famille « affaire ».
///
/// LES PARAMETRES DE GENERATION (DMNED_PARAMETRE_GENERATION, comme ListeParametre.GetXmlParametre) : la liste porte GreffeNom (le nom du
/// greffe des editions, DepotsPcV2.GreffeNomAsync), HAS_OBSERVATION, NUM_DEMANDE (la demande du lot), SQL (la requete des depots du lot,
/// RequeteListe, completee a chaque ligne ecrite) et TitreEtat (PROC_DEPPCM.cs:41-84), comme la liste 4431737 de RIG_DEV ; le certificat,
/// HAS_OBSERVATION, NUM_DEMANDE, et son destinataire comme RIG v2 l'enregistre : le document interne, ou l'organe deposant de la piece numerisee
/// saisi dans « Déposant de la pièce numérisée » (DepotsPcV2.DeposantAsync et EcrireCertificatAsync ; OPE_ENTITE_JUD_RECHERCHE_DEPPCM.cs:359-365).
/// </summary>
internal sealed class EcrivainDepotsPcEnMasse : IEcrivainEcran
{
    internal const string NomEcran = "Dépôts PC en masse";

    /// <summary>Les etapes et champs du descripteur PROC_DEPPCM (Ouvrir.cs), au mot pres.</summary>
    internal const string EtapePc = "Numéro de PC", EtapeEvenement = "Événement";

    internal const string ChampNumero = "Numéro de PC", ChampCode = "Code événement", ChampDate = "Date";

    /// <summary>Le parametre de la liste des depots crees (PROC_DEPPCM.cs:43).</summary>
    internal const string ParametreListe = "LDEPPCM";

    public string Procedure => "PROC_DEPPCM";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    /// <summary>L'état du client de la PC quand il n'est pas actif, sinon null (OPE_FACTU_MASSE.GetLibelleEtatClient, RIG v2 2026.6.6 ; contrôle de
    /// PROC_DEPPCM._VerifierEtatClientActif, :126-164) : le client de la PC, même si un autre est saisi, et seulement si le dépôt est facturé.</summary>
    private static async Task<string?> ClientNonActifAsync(GesteEnCours geste, int? idClient, CancellationToken ct)
    {
        if (idClient is not { } id) return "Client introuvable";
        await using var r = await geste.LireAsync("SELECT Statut FROM fac.Client WHERE Id = @id", ct, new Microsoft.Data.SqlClient.SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return "Client introuvable";
        return FormeLigne.Texte(r, "Statut").ToUpperInvariant() switch
        {
            "A" => null, "S" => "Client en sommeil", "B" => "Client bloqué", _ => "Statut client inconnu",
        };
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        static IssueGeste Rouge(string etape, string champ, string motif) => IssueGeste.Refuser(motif, [IssueGeste.Champ(etape, champ, motif)]);
        if (S(EtapePc, ChampNumero).Length == 0)
            return Rouge(EtapePc, ChampNumero, "PC manquante : Veuillez saisir un numéro de PC pour l'étape 1/1.");
        foreach (var champ in new[] { ChampCode, ChampDate })
            if (S(EtapeEvenement, champ).Length == 0) return Rouge(EtapeEvenement, champ, Obligatoire($"{EtapeEvenement} › {champ}"));
        if (Date(S(EtapeEvenement, ChampDate)) is not { } date)
            return Rouge(EtapeEvenement, ChampDate, $"« {EtapeEvenement} › {ChampDate} » : date illisible ({S(EtapeEvenement, ChampDate)}).");

        var numero = S(EtapePc, ChampNumero).Replace(" ", "", StringComparison.Ordinal);
        if (await DepotsPcV2.TrouverAsync(geste, numero, ct) is not { } pc)
            return Rouge(EtapePc, ChampNumero, $"Aucune procédure collective ne porte le numéro « {numero} » dans la base du greffe.");
        var codeSaisi = S(EtapeEvenement, ChampCode);
        if (await DepotsPcV2.CodeAsync(geste, codeSaisi, ct) is not { } codeLu)
            return Rouge(EtapeEvenement, ChampCode, DepotsPcV2.CodeNonPropose(codeSaisi));
        // La categorie du depot : celle du code, sinon celle que l'agent choisit (OPE_DEPOT.cs:174-183).
        var (code, refusCategorie) = await DepotsPcV2.CategorieAsync(geste, codeLu, S(EtapeEvenement, DepotsPcV2.ChampCategorie), ct);
        if (code is null) return Rouge(EtapeEvenement, DepotsPcV2.ChampCategorie, refusCategorie!);
        var (facture, refusFacture) = await DepotsPcV2.PreparerFactureAsync(geste, pc, code.Code, "DEPPCM", ct);
        // Avant le refus de la facturation : le meme client l'arrete aussi, sans le nommer comme RIG v2 (« saisir l'abrégé », que RIG v2 n'admet pas ici).
        if (facture is not { Preparation: null } && await ClientNonActifAsync(geste, pc.IdClient, ct) is { } nonActif)
            return Rouge(FacturationV2.Etape, DepotsPcV2.ChampSansFacture,
                $"PC {pc.Numero} (étape 1/1) : {nonActif}. Seuls les clients actifs peuvent être facturés.");
        if (facture is null) return refusFacture!;
        var (certificat, refusCertificat) = await DepotsPcV2.CertificatPrevuAsync(geste, EtapeEvenement, code, ct);
        if (refusCertificat is not null) return refusCertificat;
        // La publicite JAL de l'evenement (lot 37 du plan-0b5d53ce) : l'operation de publicite de l'evenement reste dans l'etape du lot, en mode
        // restreint (ETP_DEPPCM.cs:50) ; le texte est le calcul de RIG v2, le journal celui du greffe (« Journal d'annonces légales » s'ils sont
        // plusieurs). Avant l'annonce BODACC, dont le texte lit le journal et la date d'envoi (DepotsPcV2.PubliciteJalAsync, comme PROC_DEP).
        var (jal, refusJal) = await DepotsPcV2.PubliciteJalAsync(geste, pc, code, surPrevention: false, date, EtapeEvenement,
            S(EtapeEvenement, DepotsPcV2.ChampJournal), "", ct);
        if (refusJal is not null) return refusJal;
        var (annonce, refusAnnonce) = await DepotsPcV2.AnnonceAsync(geste, pc, code, EtapeEvenement, ChampCode, ct, jal?.Libelle, jal?.DateEnvoi);
        if (refusAnnonce is not null) return refusAnnonce;
        // Le deposant de la piece numerisee, a qui le certificat est adresse (OPE_ENTITE_JUD_RECHERCHE_DEPPCM.cs:359-365) ; vide : le document
        // interne. Les depots en masse de RIG_DEV vont a l'organe deposant (5 591 certificats sur 5 676 depuis 2025).
        DepotsPcV2.Deposant? deposant = null;
        if (S(EtapeEvenement, DepotsPcV2.ChampDeposant) is { Length: > 0 } saisieDeposant)
        {
            var (d, refusDeposant) = await DepotsPcV2.DeposantAsync(geste, "PRCLL", pc.Id, code, saisieDeposant, new DepotsPcV2.OrganesDuDepot([], []), ct);
            if (d is null) return Rouge(EtapeEvenement, DepotsPcV2.ChampDeposant, refusDeposant!);
            if (certificat is null)
                return Rouge(EtapeEvenement, DepotsPcV2.ChampSansCertificat, $"Le déposant {d.Fonction} {d.Abrege} reçoit le certificat de dépôt : décochez « {DepotsPcV2.ChampSansCertificat} ».");
            deposant = d;
        }
        // PROC_DEPPCM.cs:43 : sans parametre LDEPPCM, CreateDemandeEditionByParametreGeneration rend null et RIG v2 tombe a la validation.
        if (await EditionsV2.ParametreAsync(geste, ParametreListe, ct) is not { } liste)
            return IssueGeste.Refuser($"Le paramètre d'édition {ParametreListe} (« Liste des dépôts PC crées ») n'existe pas dans la base du greffe : " +
                                      "RIG v2 ne peut pas valider le lot. Faites créer ce paramètre dans RIG v2.");
        // L'avertissement des doublons (PROC_DEPPCM.cs:144-150), lu avant l'ecriture.
        var doublon = false;
        await using (var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM pcol.Evenement AS e JOIN pcol.DepotProcedure AS d ON d.IdEvenement = e.Id
            WHERE e.IdProcedure = @pc AND e.TypeEvenement = @c AND CONVERT(date, e.DateEvenement) = @d
            """, ct, new Microsoft.Data.SqlClient.SqlParameter("@pc", pc.Id), new Microsoft.Data.SqlClient.SqlParameter("@c", code.Code),
            new Microsoft.Data.SqlClient.SqlParameter("@d", date.Date)))
            doublon = await r.ReadAsync(ct) && r.GetInt32(0) > 0;

        // La demande du lot : celle de la 1re ligne ecrite du meme lot, sinon une neuve (PROC_DEPPCM.cs:41-60, option b du chef).
        var existant = await LotEnCoursAsync(geste, ct);
        DemandeCreee lot;
        if (existant is not null) lot = existant.Demande;
        else
        {
            var (creee, refusLot) = await CreerDemandeAvecArriveeAsync(geste, "DEPPCM", "V", ct); // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la demande DEPPCM creee ici n'avait ni arrivee ni ligne du rapport (CreationV2.cs:386)
            if (creee is null) return IssueGeste.Refuser(refusLot!);
            lot = creee;
        }
        var (depot, refus) = await DepotsPcV2.EcrireAsync(geste, "DEPPCM", pc, code, date, lot.Id, ct);
        if (depot is null) return IssueGeste.Refuser(refus!);
        if (deposant is not null) await DepotsPcV2.EcrireDeposantAsync(geste, depot.IdEvenement, deposant, ct);
        int? idJal = jal is null ? null : await DepotsPcV2.EcrirePubliciteJalAsync(geste, jal, pc, depot, ct);
        FacturationV2.Facturation? facturation = null;
        int? idClientCree = null;
        if (facture.Preparation is { } preparation)
        {
            var (f, cree, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation,
                new FacturationV2.DemandeAFacturer(depot.IdDemande, depot.NumeroDemande, depot.IdAffaire), ct);
            if (f is null) return IssueGeste.Refuser(refusEcriture!);
            (facturation, idClientCree) = (f, cree);
        }
        int? idCertificat = certificat is null ? null : await DepotsPcV2.EcrireCertificatAsync(geste, certificat, depot, ct, deposant: deposant);
        // Le certificat lie la demande a son depot (2D) : 3 783 demandes DEPPCM sur 4 115 depuis juin 2025, celles qui ont un certificat (RIG_DEV).
        await DepotsInstanceV2.LierAuxSourcesAsync(geste, depot.IdDemande, ct);
        int? idAnnonce = annonce is null ? null : await DepotsPcV2.EcrireAnnonceAsync(geste, annonce, pc, depot, date, masse: true, ct);
        int idListe;
        if (existant is not null)
        {
            idListe = existant.IdListe;
            // La requete de la liste reprend le depot de cette ligne (_Requete, PROC_DEPPCM.cs:75-84 : les numeros sources des depots du lot).
            string? generation = null;
            await using (var r = await geste.LireAsync("SELECT DMNED_PARAMETRE_GENERATION FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @liste", ct,
                             new Microsoft.Data.SqlClient.SqlParameter("@liste", idListe)))
                if (await r.ReadAsync(ct)) generation = r["DMNED_PARAMETRE_GENERATION"] as string;
            await geste.EcrireAsync("""
                UPDATE v2.DEMANDE_EDITION SET DMNED_LIBELLE_SOURCE = CASE WHEN ISNULL(DMNED_LIBELLE_SOURCE, '') = '' THEN @pc
                                                                         ELSE DMNED_LIBELLE_SOURCE + ', ' + @pc END,
                                              DMNED_PARAMETRE_GENERATION = @generation
                WHERE DMNED_ID_DMNED = @liste
                """, ct, new Microsoft.Data.SqlClient.SqlParameter("@pc", pc.Numero), new Microsoft.Data.SqlClient.SqlParameter("@liste", idListe),
                new Microsoft.Data.SqlClient.SqlParameter("@generation", (object?)AjouterALaListe(generation, depot.NumeroSourceDepot) ?? DBNull.Value));
        }
        else
            idListe = await EditionsV2.DemandeEditionAsync(geste, lot.Id, liste, "Liste des dépôts PC crées", null, null, null, null, ct,
                new Dictionary<string, object?>
                {
                    // Sans sa maquette, la liste ne se produisait jamais (ListeDepotsPc la reconnait par elle) ; RIG_DEV : 1 290 listes sur 1 290 la portent.
                    ["DMNED_CODE_MAQUETTE"] = liste.Maquette.Length > 0 ? liste.Maquette : null,
                    ["DMNED_LIBELLE_SOURCE"] = pc.Numero,
                    ["DMNED_PARAMETRE_GENERATION"] = DepotsPcV2.Generation(new Dictionary<string, string>
                    {
                        ["GreffeNom"] = await DepotsPcV2.GreffeNomAsync(geste, ct), ["HAS_OBSERVATION"] = await DepotsPcV2.ObservationAsync(geste, ParametreListe, ct),
                        ["NUM_DEMANDE"] = lot.Numero, ["SQL"] = RequeteListe([depot.NumeroSourceDepot]), ["TitreEtat"] = TitreListe,
                    }),
                });

        var message = $"Dépôt {depot.NumeroDepot} créé dans la base du greffe pour la PC {pc.Numero} ({code.Code} du " +
                      $"{date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)})";
        if (depot.CodeFutur is not null) message += $", événement à venir {depot.CodeFutur} créé";
        message += " ; " + (facturation?.Message() ?? facture.SansFacture);
        message += (certificat is null ? " ; sans certificat de dépôt" : $" ; certificat de dépôt PC - {depot.NumeroDepot}") +
                   (existant is null ? " et liste des dépôts PC créés sur la demande du lot dans la file des éditions."
                                     : $" ; rattaché à la demande du lot {lot.Numero}, dont la liste des dépôts PC créés reprend la PC.");
        if (annonce is not null) message += $" Annonce BODACC {annonce.Type} à envoyer.";
        if (jal is not null)
            message += $" Publicité JAL{(jal.TypeJal is null ? "" : " " + jal.TypeJal)}{(jal.Edi ? " à envoyer" : " enregistrée, sans envoi EDI")}" +
                       $" ({jal.Journal ?? "journal non précisé"}, envoi le {jal.DateEnvoi.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}).";
        if (doublon) message += $" Attention : La PC {pc.Numero} avec le même code évènement et la même date a déja été saisie.";
        List<TraceGeste> traces = [DepotsPcV2.Trace("dépôt PC en masse", depot, pc, code, date)];
        if (facturation is not null) traces.AddRange(facturation.Traces(idClientCree));
        if (idCertificat is { } ed)
            traces.Add(new TraceGeste("demande", $"le certificat de dépôt PC - {depot.NumeroDepot}", ed.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Edition = DepotsPcV2.ParametreCertificat, Depot = depot.NumeroDepot, Demande = depot.NumeroDemande }));
        if (idAnnonce is { } bod) traces.Add(DepotsPcV2.TraceAnnonce(bod, annonce!, depot));
        if (idJal is { } pubJal) traces.Add(DepotsPcV2.TraceJal(pubJal, jal!, depot));
        traces.Add(existant is null
            ? new TraceGeste("demande", "la liste des dépôts PC crées", idListe.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Edition = ParametreListe, Lot = lot.Numero, Pc = pc.Numero, IdentifiantLot = geste.Demande.Lot, IdDemandeLot = lot.Id, IdListe = idListe })
            : new TraceGeste("demande", "la liste des dépôts PC crées", idListe.ToString(CultureInfo.InvariantCulture), "a modifie", null,
                new { Edition = ParametreListe, Lot = lot.Numero, PcAjoutee = pc.Numero }));
        // Le tableau des editions apres la validation (ResultatGeste.Editions, EditionsV2.DuGesteAsync ; modele : EcrivainComptesAnnuels).
        return new IssueGeste.Fait(message, [.. traces], [depot.IdDemande.ToString(CultureInfo.InvariantCulture), lot.Id.ToString(CultureInfo.InvariantCulture)])
        {
            Editions = await EditionsV2.DuGesteAsync(geste, [depot.IdDemande, lot.Id], ct),
        };
    }

    /// <summary>Le titre de l'etat de la liste (PROC_DEPPCM.cs:46).</summary>
    internal const string TitreListe = "Liste des dépôts PC créés";

    /// <summary>La requete de la liste, au mot pres (_Requete, PROC_DEPPCM.cs:75-84) : les depots dont le numero source est dans le lot,
    /// chacun en litteral SQL (DBString.ToSQL : entre apostrophes, separes par « , »).</summary>
    internal static string RequeteListe(IEnumerable<string> sources)
        => "select [DPTPC_DATE], [DPTPC_NUM_DEPOT], [PRCLL_NUM_PC], [PRCLL_NOM_AFFAIRE] from [DEPOT_PC] " +
           "inner join [EVENEMENT_PROCEDURE] on [DPTPC_ID_EVNPR] = [EVNPR_ID_EVNPR] " +
           "inner join [PROCEDURE_COLLECTIVE] on [EVNPR_ID_PRCLL] = [PRCLL_ID_PRCLL] " +
           "where [DPTPC_NUMERO_SOURCE] in (" + string.Join(", ", sources.Select(s => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'")) + ")";

    /// <summary>Les parametres de la liste avec le depot <paramref name="source"/> en plus dans sa requete (le lot s'ecrit ligne par ligne) ;
    /// une liste sans parametres (ecrite avant le lot 8) garde son etat, sans requete.</summary>
    private static string? AjouterALaListe(string? generation, string source)
    {
        if (string.IsNullOrWhiteSpace(generation)) return generation;
        var xml = XElement.Parse(generation);
        if (xml.Attribute("SQL") is { } sql && sql.Value.EndsWith(')'))
            sql.Value = sql.Value[..^1] + ", '" + source.Replace("'", "''", StringComparison.Ordinal) + "')";
        return xml.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>La demande du lot et sa liste, creees par une ligne deja ecrite du MEME lot (<see cref="GesteEcran.Lot"/>) : la trace de la
    /// liste au journal des gestes porte l'identifiant du lot ; null pour un geste unitaire ou la 1re ligne ecrite du lot.</summary>
    private sealed record LotEnCours(DemandeCreee Demande, int IdListe);

    private static async Task<LotEnCours?> LotEnCoursAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Lot is not { Length: > 0 } identifiant) return null;
        string? idDemande = null, idListe = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) JSON_VALUE(Apres, '$.idDemandeLot') AS IdDemande, JSON_VALUE(Apres, '$.idListe') AS IdListe FROM soc.Journal
            WHERE Ecran = @ecran AND Famille = 'demande' AND Verbe = 'a cree' AND JSON_VALUE(Apres, '$.identifiantLot') = @lot ORDER BY Id
            """, ct, new Microsoft.Data.SqlClient.SqlParameter("@ecran", NomEcran), new Microsoft.Data.SqlClient.SqlParameter("@lot", identifiant)))
            if (await r.ReadAsync(ct)) (idDemande, idListe) = (FormeLigne.Texte(r, "IdDemande"), FormeLigne.Texte(r, "IdListe"));
        if (!int.TryParse(idDemande, NumberStyles.None, CultureInfo.InvariantCulture, out var demande)
            || !int.TryParse(idListe, NumberStyles.None, CultureInfo.InvariantCulture, out var liste)) return null;
        await using (var r = await geste.LireAsync("""
            SELECT d.NumeroDemande AS DMND_NUM_DEMANDE, d.IdAffaire AS DMND_ID_AFFRE FROM rcs.Demande AS d
            JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = d.Id AND e.DMNED_ID_DMNED = @liste
            WHERE d.Id = @demande
            """, ct, new Microsoft.Data.SqlClient.SqlParameter("@demande", demande), new Microsoft.Data.SqlClient.SqlParameter("@liste", liste)))
            if (await r.ReadAsync(ct))
                return new LotEnCours(new DemandeCreee(demande, FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim(), r.GetInt32(1)), liste);
        return null;
    }
}
