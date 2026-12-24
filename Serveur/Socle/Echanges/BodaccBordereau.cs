using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Préparation locale, avant l'extraction EdiBodacc. Les créations seules, jamais les avis
/// suspendus, déjà préparés, rattachés ou transmis. Un bordereau par type de parution.</summary>
internal static class BodaccBordereau
{
    // RIG V2, VB6\Bin Ult\ULT_CPETIOT\modFctBodaccXML.bas:1548-1720 et
    // RIG\DLL\Processus\BODACC\PROC_ENV_BOD\Operations\OPE_A_ENVOYER.cs:109-152,382-420.
    // En judiciaire, la saisie contient déjà le jugement, jamais le dossier complet de l'annonce.
    private static string Candidats(bool reserver, string greffe) => $"""
        SELECT b.BDCCR_ID_BDCRC, CASE WHEN b.BDCCR_ID_EVNPR IS NOT NULL THEN 'A_PCL' ELSE t.R_TYPEBODACC_BORDEREAU END
        FROM v2.BODACC b {(reserver ? "WITH (UPDLOCK)" : "")} JOIN v2.TYPE_BODACC t ON t.R_TYPEBODACC_VALEUR=b.BDCCR_TYPE_BODACC
        WHERE b.BDCCR_ETAT_BODACC='1' AND b.BDCCR_TYPE_ANNONCE='C'
          AND b.BDCCR_ID_BRDRC IS NULL AND b.BDCCR_NUM_BORDEREAU IS NULL
          AND (b.BDCCR_DATE_ENVOI IS NULL OR b.BDCCR_DATE_ENVOI < DATEADD(day,1,CONVERT(date,@jour)))
          AND ((b.BDCCR_ID_EVNPR IS NULL AND b.BDCCR_FLUX_XML IS NULL AND b.BDCCR_ETAT_XML IS NULL
                AND t.R_TYPEBODACC_BORDEREAU IN ('AP','AU','ANU','B','BR','C'))
            OR (b.BDCCR_ID_EVNPR IS NOT NULL AND t.R_TYPEBODACC_DOMAINE='JUD' AND b.BDCCR_ETAT_XML='1'
                AND b.BDCCR_FLUX_XML IS NOT NULL))
          {(AnnoncesBodacc.EstPolynesie(greffe) ? "AND (b.BDCCR_ID_EVNPR IS NOT NULL OR t.R_TYPEBODACC_BORDEREAU <> 'C')" : "")}
        """;

    public static async Task<bool> APreparerAsync(SqlConnection cn, string greffe, DateTime jour, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(Candidats(false, greffe), cn);
        cmd.Parameters.AddWithValue("@jour", jour);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    private sealed record Avis(int Id, string Identifiant, XElement Xml, DateTime Date);

    public static async Task PreparerAsync(SqlConnection cn, string greffe, DateTime jour, Func<FamilleBodacc, SchemaBodacc> schema,
                                           List<string> erreurs, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
            new Appelant(0, "AMISERVICE", "AMISERVICE", false, false, false), jour, new DistributeurNumeros());
        var candidats = new List<(int Id, string Type)>();
        await using (var r = await geste.LireAsync(Candidats(true, greffe) + " ORDER BY 1", ct, new SqlParameter("@jour", jour)))
            while (await r.ReadAsync(ct)) candidats.Add((r.GetInt32(0), r.GetString(1).Trim()));
        // Les rectificatifs et annulations saisis dans la V3 (EcrivainCorrectionFormalite.cs, EvenementsSaisisPcV2.cs) ne se preparent pas encore : le dire, chaque soir ou l'on prepare.
        await using (var r = await geste.LireAsync("""
            SELECT COUNT(*), MIN(BDCCR_ID_BDCRC) FROM v2.BODACC WHERE BDCCR_TYPE_ANNONCE IN ('M', 'S') AND BDCCR_ETAT_BODACC IN ('1', '8') AND BDCCR_ID_BRDRC IS NULL
              AND BDCCR_NUM_BORDEREAU IS NULL AND (BDCCR_DATE_ENVOI IS NULL OR BDCCR_DATE_ENVOI < DATEADD(day, 1, CONVERT(date, @jour)))
            """, ct, new SqlParameter("@jour", jour)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) is > 0 and var attente)
                erreurs.Add($"BODACC : {attente} rectificatif(s) ou annulation(s) en attente (première annonce {r.GetInt32(1)}). La V3 ne les prépare pas : à envoyer au BODACC autrement.");
        foreach (var groupe in candidats.GroupBy(c => c.Type))
        {
            var f = AnnoncesBodacc.FamillesDe(greffe).Single(f => f.TypesBordereau.Contains(groupe.Key));
            Func<XElement, string?> verifier;
            try { verifier = AnnoncesBodacc.ValidateurAvis(f, schema(f), jour); }
            catch (SchemaIllisibleException e) { erreurs.Add($"BODACC {groupe.Key} : {e.Message} {groupe.Count()} annonce(s) en attente de bordereau."); continue; }
            var avis = new List<Avis>();
            foreach (var (id, _) in groupe)
            {
                try
                {
                    var a = await ComposerAsync(geste, id, greffe, f, ct);
                    if (verifier(a.Xml) is { } erreur) throw new InvalidDataException(erreur);
                    avis.Add(a);
                }
                catch (Exception e) when (e is InvalidDataException or System.Xml.XmlException)
                {
                    erreurs.Add($"BODACC {groupe.Key}, annonce {id} : {e.Message}");
                }
            }
            if (avis.Count == 0) continue;
            var (numero, refus) = await CreationV2.NumeroAsync(geste, "RBOE", jour.Year, ct);
            if (numero is null) throw new InvalidOperationException(refus);
            var (demande, motif) = await CreationV2.CreerDemandeAsync(geste, f.ParBordereau ? "BORD_JUD" : "BORENV", "V", ct);
            if (demande is null) throw new InvalidOperationException(motif);
            // MajFluxBodacc (:1713) concatène les avis. PROC_ENV_BOD (:135,420) enregistre listeAvis.
            var donnees = f.ParBordereau ? new XElement(f.Liste, avis.Select(a => a.Xml)).ToString()
                : string.Concat(avis.Select(a => a.Xml.ToString(SaveOptions.DisableFormatting)));
            var bord = await geste.InsererAsync("v2.BORDEREAU", "BRDRC_ID_BRDRC", new Dictionary<string, object?>
            {
                ["BRDRC_ID_DMND"] = demande.Id, ["BRDRC_NUMERO_BORDEREAU"] = numero, ["BRDRC_TYPE_BODACC"] = groupe.Key,
                ["BRDRC_NOMBRE"] = avis.Count, ["BRDRC_MODE_SELECTION"] = "D",
                ["BRDRC_MINIMUM"] = avis.Min(a => a.Date).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                ["BRDRC_MAXIMUM"] = avis.Max(a => a.Date).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                ["BRDRC_DATE_CREATION"] = f.ParBordereau ? null : jour, ["BRDRC_DATE_CREA_XML"] = f.ParBordereau ? jour.Date : jour,
                ["BRDRC_DONNEES_XML"] = donnees, ["BRDRC_ETAT_XML"] = "2"
            }, ct);
            foreach (var a in avis)
            {
                var nb = await geste.EcrireAsync("""
                    UPDATE v2.BODACC SET BDCCR_ID_BRDRC=@bord, BDCCR_NUM_BORDEREAU=@numero, BDCCR_ETAT_BODACC='2',
                        BDCCR_IDENTIFIANT_CLIENT=@client, BDCCR_ETAT_XML=CASE WHEN @pcl=1 THEN '2' ELSE '1' END,
                        BDCCR_DATE_ENVOI=CASE WHEN @pcl=1 THEN BDCCR_DATE_ENVOI ELSE @jour END,
                        BDCCR_DATE_CREA_XML=CASE WHEN @pcl=1 THEN BDCCR_DATE_CREA_XML ELSE @jour END,
                        BDCCR_FLUX_XML=CASE WHEN @pcl=1 THEN CONVERT(varchar(max),BDCCR_FLUX_XML) ELSE @xml END
                    WHERE BDCCR_ID_BDCRC=@id AND BDCCR_ETAT_BODACC='1' AND BDCCR_ID_BRDRC IS NULL AND BDCCR_NUM_BORDEREAU IS NULL
                    """, ct, new SqlParameter("@bord", bord), new SqlParameter("@numero", numero), new SqlParameter("@id", a.Id),
                    new SqlParameter("@client", a.Identifiant), new SqlParameter("@pcl", f.ParBordereau), new SqlParameter("@jour", jour),
                    new SqlParameter("@xml", a.Xml.ToString(SaveOptions.DisableFormatting)));
                if (nb != 1) throw new InvalidOperationException($"Annonce {a.Id} déjà prise en charge.");
            }
        }
        await tx.CommitAsync(ct);
    }

    private static async Task<Dictionary<string, object>> LigneAsync(GesteEnCours geste, string sql, int id, string greffe, CancellationToken ct, string absente = "Dossier ou référence du greffe absent.")
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@id", id), new SqlParameter("@g", greffe));
        if (!await r.ReadAsync(ct)) throw new InvalidDataException(absente);
        var ligne = Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, r.GetValue);
        if (await r.ReadAsync(ct)) throw new InvalidDataException("Plusieurs dossiers pour une même annonce.");
        return ligne;
    }

    private const string Tribunal = """
        SELECT b.BDCCR_IDENTIFIANT_CLIENT, b.BDCCR_COUT_BODACC, b.BDCCR_MONNAIE,
            g.CodeGreffeBodacc AS Numero, g.Ville AS Ville,
            t.TypeTribunalBodacc AS Tribunal,
            d.Siren, d.NumeroGestion, d.EstAutoEntrepreneur,
        """;
    private const string Greffe = """
        JOIN ref.Greffe g ON g.Code=@g
        JOIN ref.TypeGreffe t ON t.Code=g.TypeGreffe
        WHERE b.BDCCR_ID_BDCRC=@id
        """;

    // modFctBodaccXML.bas:1548-1703. Les adresses, dossiers et actions sont les fiches rec.* de la V3.
    private const string Registre = Tribunal + """

            x.*, a.DateArrivee, i.DateFormalite AS Formalite, p.DateDepot AS Depot,
            c.R_BODACCCATE_EXHAUSTIF_EDIT AS Categorie, c.R_BODACCCATE_TYPE_CATEGORIE AS Nature,
            fj.LibelleExhaustif AS Forme, gi.Ville AS Immat
        FROM v2.BODACC b
        JOIN v2.BODACC_RCS_XML x ON x.BDCRCX_ID_BDCRC=b.BDCCR_ID_BDCRC
        JOIN rcs.Action a ON a.IdAnnonceBodacc=b.BDCCR_ID_BDCRC
        JOIN rcs.Dossier d ON d.Id=a.IdDossier
        LEFT JOIN rcs.InscriptionRegistre i ON i.Id=a.IdInscriptionRegistre
        LEFT JOIN rcs.Depot p ON p.Id=a.IdDepot
        LEFT JOIN v2.BODACC_CATEGORIE c ON c.R_BODACCCATE_VALEUR=x.BDCRCX_BODACC_CATEGORIE
        LEFT JOIN ref.FormeJuridique fj ON fj.Code=x.BDCRCX_FORME_JURIDIQUE_UTI
        LEFT JOIN ref.Greffe gi ON gi.Code=x.BDCRCX_CODE_GREFFE

        """ + Greffe;

    // GenerationXml.GenererAnnonce : cas du débiteur personne morale immatriculée, établissement de la PC.
    private const string Judiciaire = Tribunal + """

            b.BDCCR_DATE_ENVOI AS Envoi, b.BDCCR_FLUX_XML AS Jugement, d.TypeRcs,
            pm.Denomination AS Denomination, pm.Sigle AS Sigle, fj.LibelleExhaustif AS Forme,
            e.ETBPC_ID_ADRBS AS Adresse, e.ETBPC_ACTIVITE AS Activite, e.ETBPC_ENSEIGNE AS Enseigne
        FROM v2.BODACC b
        JOIN v2.EVENEMENT_PROCEDURE ev ON ev.EVNPR_ID_EVNPR=b.BDCCR_ID_EVNPR
        JOIN v2.PROCEDURE_COLLECTIVE pc ON pc.PRCLL_ID_PRCLL=ev.EVNPR_ID_PRCLL
        JOIN rcs.Dossier d ON d.Id=pc.PRCLL_ID_DSRCS
        JOIN rcs.InscritMoral pm ON pm.IdDossier=d.Id
        JOIN ref.FormeJuridique fj ON fj.Code=pm.FormeJuridique
        JOIN v2.ETABLISSEMENT_PC e ON e.ETBPC_ID_PRCLL=pc.PRCLL_ID_PRCLL AND e.ETBPC_NUM_ORDRE=1
        AND pc.PRCLL_JURIDICTION_EXTERIEURE IS NULL AND ISNULL(pc.PRCLL_INSCRIT_REGISTRE_METIER,0)=0

        """ + Greffe;

    /// <summary>NumeroFormatePapeete (ULT_CPETIOT\modFctGenerales.bas:805) : « 2025A02449 » devient « 25 2449 A », « 2025NI0024 » « 25 24 NI » ; null hors format.</summary>
    internal static string? NumeroPolynesie(string gestion)
    {
        if (gestion.Length != 10) return null;
        gestion = gestion.Replace("NI", "F");
        var chrono = gestion[5..].TrimStart('0');
        return $"{gestion[2..4]} {chrono} {(gestion[4] == 'F' ? "NI" : gestion[4])}";
    }

    private static XElement? Champ(string nom, string? texte) => string.IsNullOrWhiteSpace(texte) ? null : new XElement(nom, texte.Trim());
    private static string? Date(object valeur) => (valeur as DateTime?)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Montant(object valeur) => Convert.ToDecimal(valeur, CultureInfo.InvariantCulture).ToString("00.00", CultureInfo.InvariantCulture);
    private static string Mots(string texte, bool premier = false) =>
        MentionsOfficeV2.MajusculePremiereLettreMots(texte, false, premier);

    private static async Task<Avis> ComposerAsync(GesteEnCours geste, int id, string greffe, FamilleBodacc f, CancellationToken ct)
    {
        var pcl = f.ParBordereau;
        var a = f.TypesBordereau == AnnoncesBodacc.A.TypesBordereau;
        var c = f == AnnoncesBodacc.C;
        var r = await LigneAsync(geste, pcl ? Judiciaire : Registre, id, greffe, ct, pcl
            ? "Le débiteur n'est pas une société immatriculée au greffe (personne physique, non-inscrit, registre des métiers ou juridiction extérieure) : la V3 ne prépare pas cet avis, à envoyer au BODACC autrement."
            : "Dossier ou référence du greffe absent.");
        string T(string cle) => r[cle].ToString()!.Trim();
        string X(string cle) => T("BDCRCX_" + cle);
        string? Jour(string cle) => Date(r["BDCRCX_" + cle]);
        var identifiant = T("BDCCR_IDENTIFIANT_CLIENT");
        if (identifiant.Length == 0 && !pcl) identifiant = BodaccV2.IdentifiantClient(greffe, id);
        var ville = T("Ville");
        var siren = T("Siren").Replace(" ", "");
        // BODACC_SIREN_FACULTATIF (« pour Papeete notamment ») : sans SIREN, le numero de gestion fait l'identification (NumeroFormatePapeete).
        var numero = siren.Length == 9 && siren.All(char.IsAsciiDigit) ? $"{siren[..3]} {siren[3..6]} {siren[6..]}"
            : siren.Length == 0 && f.EstPolynesie ? NumeroPolynesie(T("NumeroGestion")) : null;
        if (numero is null || identifiant.Length == 0 || ville.Length == 0)
            throw new InvalidDataException("SIREN, identifiant client ou ville du greffe manquant.");
        var departement = T("Numero") switch
        {
            "2001" => "2A", "2002" or "2097" or "2098" or "2099" or "2088" => "2B",
            _ => greffe.StartsWith("97", StringComparison.Ordinal) || f.EstPolynesie ? greffe[..3] : greffe[..2]
        };
        var nom = pcl && ville.StartsWith("Le ", StringComparison.OrdinalIgnoreCase) ? "du " + ville[3..]
            : ("AEIOUY".Contains(char.ToUpperInvariant(ville[0])) ? "d'" : "de ") + ville;
        var dossier = new XElement("dossier", Champ("numeroGreffe", T("Numero")), Champ("numeroDepartement", departement),
            new XElement("tribunal", Champ("typeTribunal", T("Tribunal")), Champ("nomTribunal", nom)));
        var statut = pcl ? T("TypeRcs") switch
        {
            "B1" or "B2" => "B", "C1" or "C2" => "C", "D1" or "D2" => "D",
            _ => throw new InvalidDataException("Statut du débiteur non traité.")
        } : X("STATUT_RCS");
        var immat = pcl || T("Immat").Length == 0 ? ville : T("Immat");
        var inscription = new XElement("inscriptionRCS", new XElement("numeroImmatriculation",
            Champ("numeroIdentification", numero), Champ("codeRCS", "RCS"),
            Champ("nomGreffeImmat", immat), Champ("statutRCS", statut)));
        var date = (pcl ? r["Envoi"] : c ? r["Depot"] : a && r["DateArrivee"] is DateTime ? r["DateArrivee"] : r["Formalite"]) as DateTime?;
        if (date is null || r["BDCCR_COUT_BODACC"] is DBNull) throw new InvalidDataException("Date de dépôt ou tarif manquant.");
        var facture = new XElement("facturation", Champ("dateDepotAvis", Date(date.Value)),
            Champ("montantTarif", pcl ? Convert.ToString(r["BDCCR_COUT_BODACC"], CultureInfo.InvariantCulture) : Montant(r["BDCCR_COUT_BODACC"])),
            Champ("devise", T("BDCCR_MONNAIE")));
        var xml = new XElement("annonce", Champ("identifiantClient", identifiant), dossier);
        if (pcl)
        {
            var jugement = XElement.Parse(T("Jugement").Replace("  ", " "));
            if (jugement.Name != "jugement") throw new InvalidDataException("Jugement manquant.");
            dossier.Add(new XElement("personneMorale", Champ("denomination", T("Denomination")), Champ("formeJuridique", T("Forme")),
                Champ("sigle", T("Sigle")), inscription, Champ("enseigne", Mots(T("Enseigne"), true)),
                Champ("activite", T("Activite").Replace('/', ',').Replace('\\', ',').ToLowerInvariant()),
                await AdresseAsync(geste, r["Adresse"], true, false, ct)));
            xml.Add(facture, jugement);
            return new Avis(id, identifiant, xml, date.Value);
        }

        var siege = await AdresseAsync(geste, r["BDCRCX_ID_ADRBS_SP"], false, false, ct);
        var denomination = Champ("denomination", X("DENOMINATION_USAGE"));
        var forme = Champ("formeJuridique", T("Forme"));
        var sigle = Champ("sigle", X("SIGLE"));
        var descriptif = Champ("descriptif", X("DESCRIPTIF"));
        if (c)
        {
            dossier.Add(inscription, denomination, sigle, forme, siege);
            xml.Add(new XElement("depot", Champ("dateCloture", Jour("DATE_CLOTURE")), Champ("typeDepot", T("Categorie")), descriptif), facture);
            return new Avis(id, identifiant, xml, date.Value);
        }
        var administration = new List<XElement>();
        await using (var det = await geste.LireAsync("""
            SELECT BDCRCXD_TYPE_DETAIL, BDCRCXD_ADMINISTRATION FROM v2.BODACC_RCS_XML_DET
            WHERE BDCRCXD_ID_BDCRCX=@id ORDER BY BDCRCXD_ID_BDCRCXD
            """, ct, new SqlParameter("@id", r["BDCRCX_ID_BDCRCX"])))
            while (await det.ReadAsync(ct))
            {
                if (det.GetString(0).Trim() != "DIRI") throw new InvalidDataException("L'annonce cite un vendeur, un précédent exploitant ou un second acquéreur : la V3 ne prépare pas encore cet avis, à envoyer au BODACC autrement.");
                if (Champ("administration", det[1] as string) is { } dirigeant) administration.Add(dirigeant);
            }
        var ep = await AdresseAsync(geste, r["BDCRCX_ID_ADRBS_EP"], false, a, ct);
        var activite = Champ("activite", X("ACTIVITE_DECLAREE"));
        var commercial = Champ("nomCommercial", X("NOM_COMMERCIAL"));
        var pp = statut == "A";
        if (pp)
            dossier.Add(new XElement("personnePhysique", Champ("nom", X("PATRONYME")),
                X("PRENOMS_ETAT_CIVIL").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => Champ("prenom", p)),
                r["EstAutoEntrepreneur"] is true ? Champ("StatutQualite", "autoentrepreneur") : null,
                Champ("nomUsage", X("NOM_USAGE")), Champ("pseudonyme", X("PSEUDONYME")), commercial, inscription, a ? null : activite, a ? null : ep));
        else
        {
            XElement? capital = null;
            if (r["BDCRCX_MONTANT"] is not DBNull)
            {
                var montant = Montant(r["BDCRCX_MONTANT"]);
                capital = r["BDCRCX_VARIABLE"] is true
                    ? new XElement("capital", Champ("capitalVariable", montant + " " + X("MONNAIE")))
                    : new XElement("capital", Champ("montantcapital", montant), Champ("devise", X("MONNAIE")));
            }
            dossier.Add(a
                ? new XElement("personneMorale", denomination, forme, commercial, sigle, administration, inscription, capital, siege)
                : new XElement("personneMorale", denomination, forme, capital, commercial, administration, sigle, inscription, activite,
                    siege is null ? null : new XElement("siegeSocial", siege), ep is null ? null : new XElement("etablissementPrincipal", ep)));
        }
        var effet = Champ("dateEffet", Jour("DATE_EFFET"));
        var debut = Champ("dateCommencementActivite", Jour("DATE_DEBUT_ACTIVITE"));
        if (a)
        {
            var genre = T("Nature") switch { "C" => "creation", "I" => "immatriculation", "V" => "vente",
                _ => throw new InvalidDataException("Catégorie RCI inconnue.") };
            var acte = new XElement(genre, Champ("categorie" + char.ToUpperInvariant(genre[0]) + genre[1..], T("Categorie")),
                genre == "creation" ? null : effet, debut);
            if (genre == "vente")
            {
                if (X("JOURNAL_TITRE").Length > 0 || Jour("JOURNAL_DATE") is not null)
                    acte.Add(new XElement("journal", Champ("titre", X("JOURNAL_TITRE")), Champ("date", Jour("JOURNAL_DATE"))));
                acte.Add(Champ("oppositions", X("OPPOSITIONS")), Champ("declarationCreances", X("DECLARATION_CREANCES")));
            }
            acte.Add(descriptif);
            xml.Add(facture, new XElement("acte", acte));
            var etablissement = new XElement("etablissement", Champ("origineFonds", X("ORIGINE_FONDS")),
                Champ("qualiteEtablissement", X("TYPE_ADRESSE")), activite, ep);
            if (etablissement.HasElements) xml.Add(etablissement);
        }
        else
        {
            var acte = r["BDCRCX_RADIATION"] is true || X("TYPE_FORMALITE") == "RAD"
                ? new XElement("radiationAuRCS", pp ? new XElement("radiationPP", Champ("dateCessationActivitePP", Jour("DATE_CESSATION_ACTIVITE")))
                                                  : Champ("radiationPM", "O"))
                : new XElement("modificationsGenerales", descriptif, effet, debut);
            xml.Add(new XElement("acte", acte), facture);
        }
        return new Avis(id, identifiant, xml, date.Value);
    }

    private static async Task<XElement?> AdresseAsync(GesteEnCours geste, object id, bool pcl, bool etablissement, CancellationToken ct)
    {
        if (id is not int cle) return null;
        var r = await LigneAsync(geste, """
            SELECT a.NumeroVoie, a.ComplementNumero, a.NomVoie, a.SuiteAdresse, a.PreAdresse, a.BoitePostale,
                a.CodePostal, a.Cedex, a.Localite, a.Pays, p.Libelle AS LibellePays,
                t.LibelleDeveloppe AS Voie, t.Libelle AS Libelle,
                (SELECT TOP (1) NomMinuscule FROM ref.Commune
                 WHERE CodePostal LIKE LEFT(a.CodePostal,2)+'%'
                   AND (Nom=a.Localite OR NomMajuscule=a.Localite)
                 ORDER BY CASE WHEN CodePostal=a.CodePostal THEN 0 ELSE 1 END,NomMinuscule) AS Commune
            FROM rcs.Adresse a LEFT JOIN ref.TypeVoie t ON t.Code=a.TypeVoie
            LEFT JOIN ref.Pays p ON p.Code=a.Pays WHERE a.Id=@id
            """, cle, "", ct);
        string T(string cle) => r[cle].ToString()!.Trim();
        static string Limite(string s, int max) => s[..Math.Min(max, s.Length)];
        var numero = Limite((T("NumeroVoie") + " " + T("ComplementNumero").ToLowerInvariant()).Trim(), 10);
        var type = pcl ? T("Libelle").ToLowerInvariant() : Mots(T("Voie"), true);
        var voie = Mots(T("NomVoie"), !pcl);
        var suite = Mots((pcl ? T("PreAdresse") + " " : "") + T("SuiteAdresse"), !pcl);
        var cp = Limite(T("CodePostal"), 5);
        var ville = T("Commune").Length > 0 ? T("Commune") : Mots(T("Localite"), true);
        if (!pcl && T("Cedex").Length != 0) ville += " cedex" + (T("Cedex") == "." ? "" : " " + T("Cedex"));
        if (T("Pays") is not ("" or "FRA"))
            return new XElement("adresseEtranger", Champ("adresse", string.Join(" ", new[] { numero.Length > 0 ? numero + "," : "",
                type, voie, suite, cp, ville }.Where(s => s.Length > 0))), Champ("pays", T("LibellePays")));
        var bp = T("BoitePostale").Replace("BP", "", StringComparison.OrdinalIgnoreCase).Trim();
        return new XElement(etablissement ? "adresse" : "adresseFrance", Champ("numeroVoie", numero), Champ("typeVoie", type),
            Champ("nomVoie", voie), Champ("complGeographique", suite), bp.Length > 0 ? Champ("BP", "BP " + Limite(bp, 5)) : null,
            Champ("codePostal", cp), Champ("ville", ville));
    }
}
