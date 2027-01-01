using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Schema;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES RETOURS DES ANNONCES BODACC (lot 14 du plan-9ec7f16d, 23/12/2026) : la DILA (métropole et DROM) et le journal officiel de Polynésie répondent, annonce par
// annonce, « publiée » (parution, numéro d'annonce, facture) ou « rejetée » (motifs).
//
// La V2 : Edi\DLL\EdiMetier\EdiBodacc\BodaccEdiEntrant.cs (DILA) et BodaccPFRetourEdiEntrant.cs (Polynésie). Les deux fichiers ont la même forme
// (Retour_XML/listeRetourAvis ; Bodacc_Retour_V05.xsd, BOPF_Retour_v01.xsd) :
//   1. TRAITER : un flux par avis, pour le greffe des quatre premiers caractères de son identifiant client. Le retour de la DILA arrive zippé ;
//   2. INTÉGRER l'avis dans l'annonce du greffe. REJETÉ : état 9, motifs, commentaire, bordereau vidé. PUBLIÉ : état 5 (10 pour un confirmatif, état 4), parution,
//      date, numéro d'annonce, facture, adresse du journal, contrôle qualité à vérifier, « à envoyer à Infogreffe » ; les annonces qui attendaient cet avis
//      préalable (état 12) sont débloquées : 8, ou 7 si le dossier n'a pas de SIREN définitif ;
//   3. les CERTIFICATS DE PARUTION : pour chaque annonce urgente (A000x, A0107) publiée la première fois, une demande BODCP (lettre d'envoi EFORMA1_1_IMP à
//      l'adresse de la formalité, certificat ABODCP_1_IMP), précédées de la liste du jour (LBODCP), le tout dans la file des certificats.
// La Polynésie ne fait que le 1 et les états 5 ou 9 : ni certificat, ni Infogreffe, ni avis préalable.
//
// ÉCARTS VOULUS. Tout le lot d'un greffe tient dans UNE transaction, un point de reprise par avis : la V2 créait les certificats après coup, une coupure les
// perdait. Un fichier déjà reçu (mêmes octets) n'est pas repris. Un rejet de Polynésie à un seul motif faisait lever la V2 (motifRejet[1]) : il est intégré. Un
// fichier illisible est inscrit en erreur : la V2 le laissait « reçu » et le relisait sans fin. Un avis rejeté ou publié sans son annonce : flux en erreur.
// ============================================================

public static class RetoursBodacc
{
    /// <summary>L'EDI entrant de la Polynésie est BOPF_RETOUR (EDI_ENTRANT, EDI_GREFFE_2025) ; celui de la DILA n'y est pas encore déclaré.</summary>
    public const string CodeDila = "BODACC_RETOUR", CodePolynesie = "BOPF_RETOUR";

    public const string FileCertificats = "BODCP";

    private static string Classe(string codeEdi) => codeEdi == CodePolynesie ? "BodaccPFRetourEdiEntrant" : "BodaccEdiEntrant";

    private static string? Texte(XmlNode noeud, string chemin) => noeud.SelectSingleNode(chemin)?.InnerText;

    private static string Obligatoire(XmlNode noeud, string nom) => Texte(noeud, nom) ?? throw new InvalidDataException($"élément « {nom} » absent de l'avis");

    private static DateTime Jour(string texte) => DateTime.TryParse(texte, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
        : throw new InvalidDataException($"date illisible (« {texte} »)");

    /// <summary>Le document du fichier reçu : le XML, ou la première entrée d'un zip ou d'un gz. Ni DTD ni entité externe : le fichier vient du dehors.</summary>
    internal static XmlDocument Document(string nom, byte[] contenu, string? schema)
    {
        Stream flux = new MemoryStream(contenu);
        if (nom.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var archive = new ZipArchive(flux, ZipArchiveMode.Read);
            flux = (archive.Entries.FirstOrDefault(e => e.Length > 0) ?? throw new InvalidDataException("archive vide")).Open();
        }
        else if (nom.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)) flux = new GZipStream(flux, CompressionMode.Decompress);
        using (flux)
        {
            var reglages = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            var erreurs = new List<string>();
            if (!string.IsNullOrWhiteSpace(schema))
            {
                (reglages.ValidationType, reglages.Schemas) = (ValidationType.Schema, AnnoncesBodacc.ChargerSchema(schema));
                reglages.ValidationEventHandler += (_, e) => { if (e.Severity == XmlSeverityType.Error) erreurs.Add($"{e.Message} (ligne {e.Exception.LineNumber})"); };
            }
            var doc = new XmlDocument { XmlResolver = null };
            using (var lecteur = XmlReader.Create(flux, reglages)) doc.Load(lecteur);
            return erreurs.Count == 0 ? doc : throw new InvalidDataException($"non conforme au schéma {Path.GetFileName(schema)} : {string.Join(" ; ", erreurs.Take(5))}");
        }
    }

    /// <summary>TraiterFichier : le fichier inscrit, un flux « extrait » par avis. Rend l'erreur du fichier, ou null.</summary>
    public static async Task<string?> RecevoirAsync(SqlConnection commune, string codeEdi, string nom, byte[] contenu, string? origine, string? schema, DateTime le, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("""
            SELECT TOP (1) Id FROM edi.FichierEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @edi AND Etat = @traite AND HASHBYTES('SHA2_256', Contenu) = @h;
            """, commune, tx))
        {
            deja.Parameters.AddWithValue("@edi", codeEdi);
            deja.Parameters.AddWithValue("@traite", EtatsFichierEntrant.Traite);
            deja.Parameters.AddWithValue("@h", SHA256.HashData(contenu));
            if (await deja.ExecuteScalarAsync(ct) is int id) return $"{Classe(codeEdi)}.TraiterFichier : le fichier {nom} a déjà été reçu (fichier {id}), il n'est pas repris";
        }
        var type = Path.GetExtension(nom).TrimStart('.').ToUpperInvariant();
        var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, codeEdi, nom, type.Length is > 0 and <= 3 ? type : "XML", contenu, EtatsFichierEntrant.Recu, le, origine, null, null, ct);
        string? erreur = null;
        List<(string Greffe, string Reference, byte[] Flux)> avis = [];
        try
        {
            foreach (XmlNode a in Document(nom, contenu, schema).SelectNodes("/Retour_XML/listeRetourAvis")!)
            {
                var identifiant = Texte(a, "identifiantClient");
                if (identifiant is not { Length: >= 4 }) { erreur = $"Un noeud listeRetourAvis sans identifiantClient a été rencontré dans le fichier {nom}"; continue; }
                avis.Add((identifiant[..4], Reference(codeEdi, a, identifiant), Encoding.UTF8.GetBytes(a.OuterXml)));
            }
        }
        catch (Exception e) when (e is XmlException or XmlSchemaException or InvalidDataException or IOException or FormatException)
        {
            (avis, erreur) = ([], $"Erreur durant le traitement du fichier entrant d'id {fichier} ({nom}) : {e.Message}");
        }
        foreach (var (greffe, reference, flux) in avis) await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, codeEdi, greffe, "XML", flux, null, reference, le, ct);
        await FluxEntrants.FinirFichierAsync(commune, tx, fichier, avis.Count == 0 && erreur is not null ? EtatsFichierEntrant.ErreurTraitement : EtatsFichierEntrant.Traite, erreur, le, null, null, ct);
        await tx.CommitAsync(ct);
        return erreur is null ? null : $"{Classe(codeEdi)}.TraiterFichier : {erreur}";
    }

    private static string Reference(string codeEdi, XmlNode avis, string identifiant)
    {
        var rejete = avis.SelectSingleNode("avisRejete");
        var reference = new ParametresV2().Fixer("TypeAvis", rejete is null ? "Publie" : "Rejete");
        if (codeEdi == CodeDila) reference.Fixer("Identifiant", identifiant);
        else if (rejete is not null) reference.Fixer("MotifRejet", string.Join("; ", rejete.SelectNodes("motifRejet")!.Cast<XmlNode>().Select(m => m.InnerText)));
        else if (Texte(avis, "avisPublie/typeBOPF") is { } type) reference.Fixer("TypeBopf", type);
        if (rejete is not null) return reference.ToString();
        if (Texte(avis, "avisPublie/numeroParution") is { } numero) reference.Fixer("NumeroParution", numero);
        if (Texte(avis, "avisPublie/dateParution") is { } date)
            reference.Fixer("DateParution", codeEdi == CodeDila ? date : Jour(date).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        return reference.ToString();
    }

    /// <summary>L'avis d'une annonce que le greffe n'a pas : la V2 le note tel quel, sans le préfixe de ses autres pannes (BodaccEdiEntrant.cs, 200-206).</summary>
    private sealed class AnnonceInconnue(string message) : Exception(message);

    /// <summary>Une annonce publiée, et qui elle concerne : son dossier, ou le numéro RIG v2 de son non-inscrit ; Gestion : le numéro de gestion de l'un ou de l'autre.</summary>
    private sealed record Publiee(int IdAnnonce, int IdAction, int? Dossier, int? NonInscrit, int? DossierNonInscrit, string Gestion);

    /// <summary>IntegrerRig(greffe) : tous les avis reçus du greffe, puis leurs certificats, dans une transaction du greffe ; ensuite les flux sont notés.</summary>
    public static async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string codeEdi, string greffe, DistributeurNumeros numeros,
                                                                  Func<DateTime> maintenant, CancellationToken ct)
    {
        var flux = await FluxEntrants.AIntegrerAsync(commune, codeEdi, greffe, ct);
        if (flux.Count == 0) return [];
        var (erreurs, issues, publiees) = (new List<string>(), new List<(FluxEntrantAIntegrer Flux, int Etat, string? Erreur)>(), new List<Publiee>());
        await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
        {
            var geste = new GesteEnCours(baseGreffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
                new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), maintenant(), numeros);
            foreach (var f in flux)
            {
                ct.ThrowIfCancellationRequested();
                await tx.SaveAsync("avis", ct);
                try
                {
                    var (erreur, publiee) = await IntegrerAsync(geste, codeEdi, greffe, f, ct);
                    if (publiee is not null) publiees.Add(publiee);
                    issues.Add((f, EtatsFluxEntrant.Integre, erreur));
                }
                catch (Exception e) when (e is SqlException or AnnonceInconnue or InvalidDataException or XmlException or FormatException or OverflowException)
                {
                    await tx.RollbackAsync("avis", ct);
                    issues.Add((f, EtatsFluxEntrant.ErreurIntegration, e is AnnonceInconnue ? e.Message : $"Erreur d'intégration du flux entrant d'id {f.Id} : {e.Message}"));
                }
            }
            if (publiees.Count > 0) await CertificatsAsync(geste, publiees, ct);
            await tx.CommitAsync(ct);
        }
        // Une coupure ici rejoue les avis : le même état est réécrit, et une annonce déjà publiée ne redemande pas son certificat.
        foreach (var (f, etat, erreur) in issues)
        {
            await FluxEntrants.FinirFluxAsync(commune, f.Id, etat, null, f.Reference, erreur, maintenant(), ct);
            if (erreur is not null) erreurs.Add($"{Classe(codeEdi)}.IntegrerRig : greffe {greffe} : {erreur}");
        }
        return erreurs;
    }

    private static async Task<(string? Erreur, Publiee? Publiee)> IntegrerAsync(GesteEnCours geste, string codeEdi, string greffe, FluxEntrantAIntegrer f, CancellationToken ct)
    {
        var avis = Document("flux.xml", f.Flux ?? [], null).DocumentElement!;
        var identifiant = Obligatoire(avis, "identifiantClient");
        int id;
        string etat, type;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id, Etat, TypeAnnonce FROM edi.Annonce WITH (UPDLOCK) WHERE Support = N'Bodacc' AND IdentifiantClient = @c ORDER BY Id
            """, ct, new SqlParameter("@c", SqlDbType.VarChar, 50) { Value = identifiant }))
        {
            if (!await r.ReadAsync(ct)) throw new AnnonceInconnue($"Aucun bodacc trouvé pour l'identifiant client {identifiant} sur le greffe {greffe}");
            (id, etat, type) = (r.GetInt32(0), FormeLigne.Texte(r, "Etat"), FormeLigne.Texte(r, "TypeAnnonce"));
        }
        var dila = codeEdi == CodeDila;
        if (avis.SelectSingleNode("avisRejete") is { } rejet)
        {
            var motifs = rejet.SelectNodes("motifRejet")!.Cast<XmlNode>().Select(m => m.InnerText).Where(m => m.Length > 0).ToList();
            // La DILA remplace les motifs et vide le bordereau ; la Polynésie n'écrit que les motifs reçus.
            await EcrireAsync(geste, id, dila
                ? """
                  Etat = '9', MotifRejet1 = @m1, MotifRejet2 = @m2, Commentaire = @c, NumeroBordereau = NULL,
                  IdentifiantReemission = ISNULL(@r, IdentifiantReemission)
                  """
                : "Etat = '9', MotifRejet1 = ISNULL(@m1, MotifRejet1), MotifRejet2 = ISNULL(@m2, MotifRejet2)",
                ct, ("@m1", motifs.ElementAtOrDefault(0)), ("@m2", motifs.ElementAtOrDefault(1)), ("@c", Vide(Texte(rejet, "commentairesRejet"))), ("@r", Vide(Texte(avis, "identifiantReemission"))));
            return (null, null);
        }
        if (avis.SelectSingleNode("avisPublie") is not { } p) return ($"L'avis de l'identifiant client {identifiant} n'est ni publié ni rejeté", null);

        var qualite = dila ? Texte(p, "controleQualite") : null;
        await EcrireAsync(geste, id, """
            Etat = @etat, NumeroParution = @parution, DatePublication = @le, NumeroAnnonce = @annonce, NumeroFacture = @facture,
            DateFacture = @factureLe, MontantFacture = @montant, DeviseFacture = @devise, Url = ISNULL(@url, Url)
            """ + (dila ? """
            , IdentifiantReemission = NULL, ControleQualite = CASE WHEN @aQualite = 1 THEN @qualite ELSE ControleQualite END,
            EstControleVerifie = CASE WHEN @aQualite = 1 THEN 0 ELSE EstControleVerifie END
            """ : ""), ct,
            ("@etat", dila && etat == "4" ? "10" : "5"), ("@parution", Obligatoire(p, "numeroParution")), ("@le", Jour(Obligatoire(p, "dateParution"))),
            ("@annonce", int.Parse(Obligatoire(p, "numeroAnnonce"), NumberStyles.Integer, CultureInfo.InvariantCulture)), ("@facture", Vide(Obligatoire(p, "numeroFacture"))),
            ("@factureLe", Jour(Obligatoire(p, "dateFacture"))), ("@montant", double.Parse(Obligatoire(p, "montantFacture"), NumberStyles.Float, CultureInfo.InvariantCulture)),
            ("@devise", Obligatoire(p, "deviseFacture")), ("@url", Vide(Texte(p, "URL"))), ("@aQualite", qualite is null ? 0 : 1), ("@qualite", Vide(FluxEntrants.Couper(qualite, 250))));
        if (!dila) return (null, null);
        // L'annonce publiee est a envoyer a Infogreffe, meme si elle y est deja partie.
        await geste.EcrireAsync("""
            UPDATE edi.Transmission SET Etat = N'AEnvoyer' WHERE IdAnnonce = @id AND Partenaire = N'Infogreffe';
            IF @@ROWCOUNT = 0 INSERT INTO edi.Transmission (Partenaire, IdAnnonce, Etat) VALUES (N'Infogreffe', @id, N'AEnvoyer');
            """, ct, new SqlParameter("@id", id));

        // L'action du registre de l'annonce (Bodacc._LoadActionRCS), son dossier ou son non-inscrit.
        Publiee? publiee = null;
        var sansSiren = false;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) a.Id, a.IdDossier, n.Id AS NonInscrit, ISNULL(n.Numero, d.NumeroGestion) AS NumeroGestion, CASE WHEN d.Siren IS NULL OR d.EstSirenProvisoire = 1 THEN 1 ELSE 0 END AS SansSiren, a.IdNonInscrit
            FROM rcs.Action AS a LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier LEFT JOIN rcs.NonInscrit AS n ON n.IdDossier = a.IdNonInscrit WHERE a.IdAnnonceBodacc = @id ORDER BY a.Id
            """, ct, new SqlParameter("@id", id)))
            if (await r.ReadAsync(ct))
            {
                publiee = new Publiee(id, r.GetInt32(0), r["IdDossier"] as int?, r["NonInscrit"] as int?, r["IdNonInscrit"] as int?, FormeLigne.Texte(r, "NumeroGestion"));
                sansSiren = r.GetInt32(4) == 1;
            }
        if (publiee?.Dossier is not null)
            await geste.EcrireAsync("UPDATE edi.Annonce SET Etat = @e WHERE Etat = '12' AND IdAvisPrealable = @id", ct,
                new SqlParameter("@e", SqlDbType.VarChar, 2) { Value = sansSiren ? "7" : "8" }, new SqlParameter("@id", id));
        var urgente = type == "A0107" || type.StartsWith("A000", StringComparison.Ordinal);
        return (null, urgente && etat is not ("5" or "10") ? publiee : null);
    }

    private static string? Vide(string? t) => string.IsNullOrEmpty(t) ? null : t;

    private static async Task EcrireAsync(GesteEnCours geste, int id, string champs, CancellationToken ct, params (string Nom, object? Valeur)[] p)
    {
        var ps = p.Select(x => x.Valeur is null or string ? new SqlParameter(x.Nom, SqlDbType.VarChar, -1) { Value = x.Valeur ?? DBNull.Value } : new SqlParameter(x.Nom, x.Valeur)).Append(new SqlParameter("@id", id));
        await geste.EcrireAsync($"UPDATE edi.Annonce SET {champs} WHERE Id = @id", ct, [.. ps]);
    }

    /// <summary>_CreerDemandesEdition : la liste du jour (LBODCP), puis un certificat par annonce (BODCP). Tout est différé, dans le lot ouvert de la file des certificats.</summary>
    private static async Task CertificatsAsync(GesteEnCours geste, IReadOnlyList<Publiee> publiees, CancellationToken ct)
    {
        var agent = await DematComptesAnnuels.AgentEdiAsync(geste, ct);
        int lot;
        try { lot = await CommandesInfogreffe.LotOuvertAsync(geste, FileCertificats, ct); }
        catch (CommandesInfogreffe.CommandeRefusee e) { throw new InvalidOperationException(e.Message); }

        async Task<int> DemandeAsync(string processus, string nom, Publiee? p, string? indicatif)
        {
            var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
            if (numero is null) throw new InvalidOperationException(refus);
            var (id, refusArrivee) = await CreationV2.InsererDemandeAvecArriveeAsync(geste, processus, "V", new Dictionary<string, object?>
            {
                ["NumeroDemande"] = numero, ["Etat"] = "V", ["CodeFonction"] = processus, ["Nom"] = FluxEntrants.Couper(nom, 255), ["NumeroIndicatif"] = Vide(indicatif),
                ["IdDossier"] = p?.NonInscrit is null ? p?.Dossier : null, ["IdNonInscrit"] = p?.DossierNonInscrit, ["IdAction"] = p?.IdAction, ["EstArriveeSaisie"] = true,
                ["EstEnCours"] = false, ["CreeLe"] = geste.Maintenant, ["ValideeLe"] = geste.Maintenant,
                ["IdCompte"] = agent?.Id, ["NomAgent"] = agent?.Nom ?? DematComptesAnnuels.AgentEdi,
            }, ct);
            return id ?? throw new InvalidOperationException(refusArrivee);
        }
        Task<int> DestinataireAsync(string nom, string? bloc) => geste.InsererAsync("v2.INFO_DESTINATAIRE", "INFDS_ID_INFDS", new Dictionary<string, object?>
        {
            ["INFDS_NOM_DESTINATAIRE"] = nom, ["INFDS_CLIENT"] = false, ["INFDS_TRANSMISSION"] = "IMP", ["INFDS_FORMAT_NON_STRUCTURE"] = false, ["INFDS_LOT_PRET"] = false,
            ["INFDS_LOT_TRANSMIS"] = false, ["INFDS_ID_TRTED"] = lot, ["INFDS_BLOC_ADRESSE"] = bloc,
        }, ct);
        Task LigneAsync(int demande, string modele, short rang, string sceau, bool rectoVerso, int destinataire)
            => LignesEditionV2.AjouterAsync(geste, demande, modele, rang, "Production", sceau, ct, rectoVerso: rectoVerso, idDestinataire: destinataire, idUtilisateur: agent?.IdV2, differe: true);

        var liste = await DemandeAsync("LBODCP", "Liste des certificats de parution au Bodacc", null, null);
        await LigneAsync(liste, "LBODCP_1_IMP", 1, "", true, await DestinataireAsync("Document Interne", null));
        foreach (var p in publiees)
        {
            var designation = (await SuitesSuppressionPcV2.DebiteurAsync(geste, p.NonInscrit is null ? p.Dossier : null, p.NonInscrit, ct)).Designation;
            var adresse = await AdresseInitialeAsync(geste, p, ct);
            var demande = await DemandeAsync("BODCP", designation, p, p.Gestion);
            var destinataire = await DestinataireAsync(FluxEntrants.Couper(designation, 128)!, adresse);
            await LigneAsync(demande, "EFORMA1_1_IMP", 1, "signature", false, destinataire);
            await LigneAsync(demande, "ABODCP_1_IMP", 2, "sceau-et-signature", true, destinataire);
        }
    }

    /// <summary>
    /// _getInfoDestinataireIniByBodacc (RIG v2 2026.6.6, BodaccEdiEntrant.cs:507-590) : le bloc d'adresse de la formalité d'origine. Sa première lettre d'envoi (EFORMA1),
    /// sinon sa première ligne imprimée hors documents internes, sinon sa première demande d'édition EFORMA (ordre d'impression de la V2, DemandePourServices.cs:56 et
    /// Demande.cs:1684) ; une adresse vide ou « Document interne » n'arrête pas la recherche. Rien sur l'action : les demandes du dossier, ou du non-inscrit par son numéro
    /// (NonInscrit.cs:892), de la plus récente à la plus ancienne.
    /// </summary>
    private static async Task<string?> AdresseInitialeAsync(GesteEnCours geste, Publiee p, CancellationToken ct)
    {
        const string Exploitable = "i.INFDS_BLOC_ADRESSE <> '' AND i.INFDS_BLOC_ADRESSE NOT LIKE '%Document interne%' COLLATE Latin1_General_BIN2";
        const string Lignes = $"""
            SELECT TOP (1) i.INFDS_BLOC_ADRESSE AS Bloc FROM rcs.DemandeLiee AS d INNER JOIN v2.LIGNE_EDITION AS l ON l.LGEDT_ID_DMND = d.Id
            INNER JOIN v2.INFO_DESTINATAIRE AS i ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS WHERE @de AND @quoi AND {Exploitable}
            ORDER BY d.Id @sens, l.LGEDT_DESTINATION_PHYSIQUE, l.LGEDT_ID_INFDS, l.LGEDT_NUM_ORDRE
            """;
        foreach (var (de, valeur, sens) in new (string, object?, string)[]
        {
            ("d.IdAction = @v", p.IdAction, ""),
            p.NonInscrit is null ? ("d.IdDossier = @v", p.Dossier, "DESC") : ("d.NumeroIndicatif = @v AND d.NumeroIndicatif LIKE '%ni%'", p.Gestion, "DESC"),
        })
        {
            if (valeur is null) continue;
            foreach (var sql in new[]
            {
                Lignes.Replace("@quoi", "l.LGEDT_CODE_MODELE_DOC LIKE 'EFORMA1%'", StringComparison.Ordinal),
                Lignes.Replace("@quoi", "l.LGEDT_TRANSMISSION = 'IMP' AND l.LGEDT_CODE_MODELE_DOC NOT IN ('ANOTIF_1_IMP', 'BRDART3_1_IMP', 'KBISXML_1_PDF', 'AINPI_1_IMP')", StringComparison.Ordinal),
                $"""
                SELECT TOP (1) i.INFDS_BLOC_ADRESSE AS Bloc FROM rcs.DemandeLiee AS d INNER JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = d.Id
                INNER JOIN v2.INFO_DESTINATAIRE AS i ON i.INFDS_ID_INFDS = e.DMNED_ID_INFDS WHERE @de AND e.DMNED_CODE_PROCESSUS LIKE 'EFORMA%' AND {Exploitable}
                ORDER BY d.Id @sens, e.DMNED_IMPRIMANTE, e.DMNED_NUM_ORDRE_GROUPE, e.DMNED_ID_DMNED
                """,
            })
                await using (var r = await geste.LireAsync(sql.Replace("@de", de, StringComparison.Ordinal).Replace("@sens", sens, StringComparison.Ordinal), ct, new SqlParameter("@v", valeur)))
                    if (await r.ReadAsync(ct)) return FormeLigne.Texte(r, "Bloc");
        }
        return null;
    }
}

/// <summary>
/// La réception des retours, au fil de la journée, pour les greffes dont la V3 envoie les annonces (<see cref="EnvoiAnnoncesBodacc.CleGreffes"/>). Les fichiers sont pris
/// dans <see cref="CleDossier"/>, un sous-dossier par échange (BODACC_RETOUR, BOPF_RETOUR, INFOG_BODACC) ; clé vide : rien n'est lu. Un fichier réunit plusieurs
/// greffes : ses avis d'un greffe inactif restent en attente, il n'est lu qu'une fois.
/// </summary>
public sealed class ReceptionRetoursBodacc(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision,
                                           IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, EnvoiAnnoncesBodacc.CleGreffes, horloge)
{
    public const string NomTraitement = "echanges-bodacc-retours", ChargeRecevoir = "recevoir", ChargeIntegrer = "integrer";

    public const string CleDossier = "Echanges:Bodacc:Retours:DossierReception", CleSchemaDila = "Echanges:Bodacc:Retours:SchemaDila", CleSchemaPolynesie = "Echanges:Bodacc:Retours:SchemaPolynesie";

    /// <summary>EDI_ENTRANT_PARAMETRE de BOPF_RETOUR (« SchemaValidateur »). La DILA n'est pas validée par défaut, comme dans la V2.</summary>
    public const string SchemaPolynesieParDefaut = @"\\ged2\Schema_RIG_XSD$\BOPF\BOPF_Retour_v01.xsd";

    private static readonly string[] Codes = [RetoursBodacc.CodeDila, RetoursBodacc.CodePolynesie];

    public override string Nom => NomTraitement;

    private string? Racine => string.IsNullOrWhiteSpace(Configuration[CleDossier]) ? null : Configuration[CleDossier]!.Trim();

    private List<string> EnAttente(string code)
        => Racine is { } r && Directory.Exists(Path.Combine(r, code)) ? [.. Directory.EnumerateFiles(Path.Combine(r, code), "*.*", SearchOption.TopDirectoryOnly)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".xml" or ".zip" or ".gz").Order(StringComparer.OrdinalIgnoreCase)] : [];

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var charges = new List<string>();
        if (Codes.Any(c => EnAttente(c).Count > 0) && greffe.Code == (await ActifsAsync(ct)).FirstOrDefault()) charges.Add(ChargeRecevoir);
        foreach (var code in Codes)
            if (await FluxEntrants.FluxAIntegrerAsync(cn, code, greffe.Code, ct)) { charges.Add(ChargeIntegrer); break; }
        return charges;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        var erreurs = new List<string>();
        if (charge == ChargeRecevoir)
        {
            foreach (var code in Codes)
                foreach (var fichier in EnAttente(code))
                {
                    byte[] contenu;
                    try { contenu = await File.ReadAllBytesAsync(fichier, ct); }
                    catch (IOException) { continue; }   // encore en cours d'écriture : au passage suivant
                    var schema = code == RetoursBodacc.CodeDila ? Configuration[CleSchemaDila] : Configuration[CleSchemaPolynesie] ?? SchemaPolynesieParDefaut;
                    string? erreur;
                    try { erreur = await RetoursBodacc.RecevoirAsync(cn, code, Path.GetFileName(fichier), contenu, fichier, schema, Maintenant(), ct); }
                    // Sa transaction est annulee et le fichier reste en attente : il n'est pas range parmi les rejetes.
                    catch (SchemaIllisibleException e) { erreurs.Add($"{code}, fichier {Path.GetFileName(fichier)} : {e.Message}"); break; }
                    if (erreur is not null) erreurs.Add(erreur);
                    var rangement = Path.Combine(Path.GetDirectoryName(fichier)!, erreur is null ? TransportFichiers.DossierTraites : TransportFichiers.DossierRejetes);
                    Directory.CreateDirectory(rangement);
                    File.Move(fichier, Path.Combine(rangement, Path.GetFileName(fichier)), overwrite: true);
                }
            return erreurs;
        }
        if (charge != ChargeIntegrer) throw ChargeInconnue(charge);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        foreach (var code in Codes) erreurs.AddRange(await RetoursBodacc.IntegrerAsync(cn, baseGreffe, code, greffe, numeros, Maintenant, ct));
        return erreurs;
    }
}
