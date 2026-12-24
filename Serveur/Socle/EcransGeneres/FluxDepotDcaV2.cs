using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CE QUE LE FLUX D'UN DCADEMAT DIT ET QUE LA LIGNE DEMAT_DCA NE DIT PAS (lot 35 du plan-9ec7f16d, 24/12/2026), et le courriel que son depot prepare. Utilise par
/// EcrivainComptesAnnuels.cs ; la confidentialite, aussi par le panneau « Analyse du dépôt » (AnalyseDepots/DossierDca.cs) et la liste (LecteurComptesAnnuels.cs).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source ; mesures sur RIG_DEV le 24/12/2026) :
///   - LA CONFIDENTIALITE : RIG v2 laisse DMTDCA_CONFIDENTIALITE, _RESULTAT_CONFI et _PRESENTATION_SIMPLIFIEE a 0 et relit le flux a chaque ouverture
///     (FluxGeneriqueDca.cs:201-206 : infoDepot porte UN de confidentialite, confidentialiteCompteResultat, publicationSimplifiee ; PROC_DCA.cs:1722-1730 coche les cases).
///     Un depot recu par RIG v2 et traite dans la V3 paraissait donc non confidentiel ;
///   - LE PAYEUR (DMTDCA_XML_PAIEMENT ; OPE_FACTU_RCS._CreateClientFromInfosDemat) : le client propose est le payeur -- celui du compte, sinon le client divers de ce nom
///     a cette adresse, sinon un client divers neuf --, ses references sont celles du paiement et son courriel celui du flux (FDDA 17931). Sur 4 728 depots de novembre 2025 a
///     fevrier 2026 : courriel du flux 97 %, references du paiement 94 % quand le client est le payeur et qu'aucune reclamation n'a precede (5 sur 1 633 apres une reclamation) ;
///   - LE COURRIEL AU DEPOSANT (PROC_DCA.cs:1167-1200 ; DemandeEditionEmail.CreateDemandeEditionEmail, DemandeEditionEmail.cs:239-265) : chaque edition au deposant qui a un
///     courriel porte le modele du reglage INPI_MODELE_EMAIL_DCA (depot), _RECLA (reclamation) ou _REFUS, son objet et son texte, et une ligne DEMANDE_EDITION_EMAIL.
///     La V3 le PREPARE et le RANGE, elle n'envoie rien ici : l'envoi est le passage de la file (EnvoiDocuments), eteint sauf sur un serveur declare de production.
/// </summary>
internal static class FluxDepotDcaV2
{
    /// <summary>Ce que le flux declare de la publicite des comptes. <paramref name="Lu"/> faux : le flux est absent ou illisible.</summary>
    internal sealed record Confidentialite(bool Lu, bool Bilan, bool Resultat, bool Simplifiee);

    /// <summary>La confidentialite declaree par le flux <paramref name="xml"/> (DMTDCA_XML).</summary>
    internal static Confidentialite LireConfidentialite(string? xml)
    {
        if (Racine(xml) is not { } racine) return new(false, false, false, false);
        bool Vrai(string nom) => racine.Descendants().FirstOrDefault(e => e.Name.LocalName == nom)?.Value.Trim().ToLowerInvariant() is "true" or "1";
        return new(true, Vrai("confidentialite"), Vrai("confidentialiteCompteResultat"), Vrai("publicationSimplifiee"));
    }

    /// <summary>La confidentialite d'une ligne DEMAT_DCA : le flux decide, comme RIG v2 ; les colonnes ne servent qu'a un flux absent ou illisible. Mesure de juin 2025 a mars 2026 :
    /// 11 313 depots declares confidentiels par leur flux ont leurs colonnes a 0, et 61 ont « résultat confidentiel » en colonne quand le flux dit « comptes confidentiels ».</summary>
    internal static Confidentialite Declaree(string? xml, bool bilan, bool resultat, bool simplifiee)
        => LireConfidentialite(xml) is { Lu: true } flux ? flux : new(false, bilan, resultat, simplifiee);

    // fix-ok: cause mesuree (lot 35, demande 6720088) -- la V3 ne lisait que DMTDCA_TYPE_COMPTE, que RIG v2 laisse vide : un depot consolide passait en comptes sociaux et annulait le depot
    // social de l'exercice. RIG_DEV depuis juin 2025 : 45 des 47 flux « CONSO » sont des DCACO, 1 seul sur 15 190 sans.
    /// <summary>Le flux annonce-t-il des comptes consolides (identifiantDepot/typeDeCompte « CONSO », FluxGeneriqueDca.cs:203) ?</summary>
    internal static bool Consolides(string? xml) => Racine(xml)?.Descendants().FirstOrDefault(e => e.Name.LocalName == "typeDeCompte")?.Value.Trim() == "CONSO";

    private static XElement? Racine(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) return null;
        try { return XDocument.Parse(xml.TrimStart('\uFEFF', ' ', '\r', '\n')).Root; }
        catch (System.Xml.XmlException) { return null; }
    }

    // ------------------------------------------------------------ LE PAYEUR

    /// <summary>Le payeur du flux : son identite (<paramref name="Civilite"/> « PM » sans prenom, « ND » avec), le compte cite, son adresse, son courriel et la reference du paiement.</summary>
    internal sealed record Payeur(string Nom, string? Prenom, string Civilite, string Compte, string? Courriel, string? Reference, XElement? Adresse)
    {
        /// <summary>Le client facture est-il ce payeur (le meme nom, comme RIG v2 : casse et accents ignores) ?</summary>
        internal bool Est(FacturationV2.ClientChoisi c) => Compte.Length > 0 ? c.Abrege.Equals(Compte, StringComparison.OrdinalIgnoreCase)
            : string.Compare(c.Nom.Trim(), Nom.Trim(), CultureInfo.GetCultureInfo("fr-FR"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0;
    }

    /// <summary>Le payeur du flux <paramref name="idDemat"/> ; null si la base ou le flux ne le dit pas (un flux sans paiement, un nom « . »).</summary>
    internal static async Task<Payeur?> PayeurAsync(GesteEnCours geste, int idDemat, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMAT_DCA", "DMTDCA_XML_PAIEMENT", ct)) return null;
        string? xml = null;
        await using (var r = await geste.LireAsync("SELECT CONVERT(nvarchar(max), DMTDCA_XML_PAIEMENT) FROM v2.DEMAT_DCA WHERE DMTDCA_ID_DMTDCA = @f", ct, new SqlParameter("@f", idDemat)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) xml = r.GetString(0);
        if (Racine(xml) is not { } racine) return null;
        static XElement? Sous(XElement? e, string nom) => e?.Descendants().FirstOrDefault(x => x.Name.LocalName == nom);
        static string T(XElement? e, string nom) => Sous(e, nom)?.Value.Trim() ?? "";
        if (Sous(racine, "paiementCompteAuGreffe") is { } compte && T(compte, "numeroClient") is { Length: > 0 } numero)
            return new(T(compte, "nomDeclarant"), null, "PM", numero, Vide(T(compte, "emailDeclarant")), null, null);
        if (Sous(racine, "paiementCarteBleue") is not { } carte || T(carte, "nomPayeur") is not { Length: > 0 } nom || nom == ".") return null;
        var prenom = Vide(T(carte, "prenomPayeur"));
        var reference = Vide(T(carte, "referencePaiement"));
        return new(nom, prenom, prenom is null ? "PM" : "ND", "", Vide(T(carte, "adresseEmail")), reference is { Length: > 100 } ? reference[..100] : reference, Sous(carte, "adressePayeur"));
    }

    private static string? Vide(string s) => s.Length == 0 ? null : s;

    /// <summary>
    /// Le client que RIG v2 propose pour ce payeur (OPE_FACTU_RCS._CreateClientFromInfosDemat ; Client.CreateClientFromAdresseAndName, Client.cs) : le client du compte cite (son
    /// abrege, sinon son numero de compte), en activite ; sinon le client de ce nom et de cette civilite a la meme adresse ; sinon un client divers a creer avec l'adresse du flux.
    /// Null : un compte absent ou en sommeil, un payeur sans adresse -- la proposition ordinaire reprend.
    /// </summary>
    internal static async Task<FacturationV2.ClientChoisi?> ClientAsync(GesteEnCours geste, Payeur p, CancellationToken ct)
    {
        const string client = "SELECT TOP (1) c.Id, RTRIM(c.Abrege), RTRIM(c.Type), ISNULL(RTRIM(c.Civilite), ''), RTRIM(c.Nom), RTRIM(c.Prenom), c.EstComptePc FROM rec.Client AS c ";
        async Task<FacturationV2.ClientChoisi?> Lire(string suite, params SqlParameter[] parametres)
        {
            await using var r = await geste.LireAsync(client + suite, ct, parametres);
            return !await r.ReadAsync(ct) ? null
                : new(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5), null, r.GetBoolean(6));
        }
        if (p.Compte.Length > 0)
            return await Lire("WHERE c.Statut = 'A' AND @c IN (c.Abrege, c.NumeroCompte) ORDER BY CASE WHEN c.Abrege = @c THEN 0 ELSE 1 END, c.Id", new SqlParameter("@c", p.Compte));
        if (p.Adresse is null || await AdresseAsync(geste, p.Adresse, ct) is not { } a) return null;
        return await Lire("""
            JOIN rec.ClientAdresse AS ca ON ca.IdClient = c.Id JOIN rcs.Adresse AS a ON a.Id = ca.IdAdresse
            WHERE c.Nom COLLATE French_CI_AI = @nom AND ISNULL(c.Civilite, '') = @civilite AND ISNULL(c.Statut, 'A') = 'A'
              AND ISNULL(a.NumeroVoie, '') = @numero AND ISNULL(a.ComplementNumero, '') = @complement AND ISNULL(a.TypeVoie, '') = @type AND ISNULL(a.NomVoie, '') = @voie
              AND ISNULL(a.SuiteAdresse, '') = @suite AND ISNULL(a.CodePostal, '') = @cp AND ISNULL(a.Localite, '') = @localite
            ORDER BY c.Id
            """, new SqlParameter("@nom", p.Nom), new SqlParameter("@civilite", p.Civilite), new SqlParameter("@numero", a.NumeroVoie ?? ""), new SqlParameter("@complement", a.ComplementNumero ?? ""),
                new SqlParameter("@type", a.TypeVoie ?? ""), new SqlParameter("@voie", a.NomVoie), new SqlParameter("@suite", a.Suite ?? ""), new SqlParameter("@cp", a.CodePostal),
                new SqlParameter("@localite", a.Localite))
            ?? new FacturationV2.ClientChoisi(null, "", "D", p.Civilite, p.Nom, p.Prenom, null) { Adresse = a, Origine = "payeur du dépôt dématérialisé" };
    }

    /// <summary>L'adresse du payeur (OPE_FACTU_RCS._GetIdAdresse) : un type de voie inconnu du greffe reste dans le nom de la voie ; le pays sur deux lettres devient celui du greffe.</summary>
    private static async Task<FacturationV2.AdresseSaisie?> AdresseAsync(GesteEnCours geste, XElement e, CancellationToken ct)
    {
        string T(string nom) => e.Elements().FirstOrDefault(x => x.Name.LocalName == nom)?.Value.Trim() ?? "";
        async Task<string?> Un(string sql, string valeur)
        {
            await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur));
            return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : null;
        }
        var localite = T("bureauDistributeur") is { Length: > 0 } bureau ? bureau : T("localite");
        if (localite.Length == 0 || T("codePostal").Length == 0) return null;
        var (type, voie) = (T("typeDeVoie"), T("libelleDeVoie"));
        var typeConnu = type.Length > 0 ? await Un("SELECT TOP (1) Code FROM ref.TypeVoie WHERE Code = @v ORDER BY Code", type) : null;
        if (type.Length > 0 && typeConnu is null) voie = $"{type} {voie}".Trim();
        var pays = T("codePays") is { Length: 2 } deux && deux != "FR" ? await Un("SELECT TOP (1) Code FROM ref.Pays WHERE CodeDeuxLettres = @v ORDER BY Code", deux) : null;
        return new FacturationV2.AdresseSaisie(voie, T("codePostal"), localite.ToUpperInvariant(), pays ?? "FRA", Vide(T("complementDeLocalisation")))
            { NumeroVoie = Vide(T("numeroDeVoie")), ComplementNumero = Vide(T("indiceDeRepetition")), TypeVoie = typeConnu };
    }

    // ------------------------------------------------------------ LE CLIENT DE LA DEMANDE

    /// <summary>
    /// EXPRIMER, le client de la demande, ses references et son « à l'attention de » (OPE_FACTU_RCS._AddOrUpdateExprimer, OPE_FACTU_RCS.cs:234-255) : ecrit a chaque depot, reclamation et
    /// refus -- 30 128 des 30 139 DCA et DCADEMAT valides depuis 2025. Une demande qui l'a deja (arrivee, reclamation) le met a jour pour CE client seulement, comme le UPDATE de RIG v2
    /// (Exprimer.Sauve : WHERE demande AND client).
    /// </summary>
    internal static async Task ExprimerAsync(GesteEnCours geste, int idDemande, int idClient, FacturationV2.Interlocuteur? i, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.EXPRIMER", ct)) return;
        SqlParameter[] Parametres() => [new("@d", idDemande), new("@c", idClient), new("@r", (object?)i?.References ?? DBNull.Value), new("@a", (object?)i?.Attention ?? DBNull.Value)];
        const string categorie = "CASE WHEN (SELECT Type FROM rec.Client WHERE Id = @c) = 'D' THEN 'DIVERS' ELSE 'COMPTE' END";
        await geste.EcrireAsync($"""
            UPDATE v2.EXPRIMER SET X_EXPRM_ALATTENTION = @a, X_EXPRM_REFERENCES = @r, X_EXPRM_TYPE_ADRESSE = 'P', X_EXPRM_CATEGORIE_CLIENT = {categorie}
            WHERE X_EXPRM_ID_DMND = @d AND X_EXPRM_ID_CLIEN = @c
            """, ct, Parametres());
        // X_EXPRM_DESIGNATION et _LOCALITE_POSTALE : NOT NULL, a leur DEFAULT ('') dans RIG v2, que la base V3 ne recopie pas (EcrivainParaphes.ExprimerAsync).
        await geste.EcrireAsync($"""
            INSERT INTO v2.EXPRIMER (X_EXPRM_ALATTENTION, X_EXPRM_REFERENCES, X_EXPRM_ID_DMND, X_EXPRM_ID_CLIEN, X_EXPRM_TYPE_ADRESSE, X_EXPRM_CATEGORIE_CLIENT, X_EXPRM_DESIGNATION, X_EXPRM_LOCALITE_POSTALE)
            SELECT @a, @r, @d, @c, 'P', {categorie}, '', '' WHERE NOT EXISTS (SELECT 1 FROM v2.EXPRIMER WHERE X_EXPRM_ID_DMND = @d)
            """, ct, Parametres());
    }

    // ------------------------------------------------------------ LE COURRIEL AU DEPOSANT

    /// <summary>Le modele de courriel du reglage <paramref name="reglage"/> ; null sans reglage, ou un modele que le greffe n'a pas.</summary>
    internal sealed record Modele(string Type, string Sujet, string Corps, string? De, string? Copie, bool Html);

    internal static async Task<Modele?> ModeleAsync(GesteEnCours geste, string reglage, CancellationToken ct)
    {
        if ((await FacturationV2.ReglageAsync(geste, reglage, ct))?.Trim() is not { Length: > 0 } type || !await DemandeClotureeV2.TableAsync(geste, "soc.ModeleMessage", ct)) return null;
        await using var r = await geste.LireAsync("SELECT Type, Sujet, Corps, Expediteur, Copie, CorpsHtml FROM soc.ModeleMessage WHERE Type = @t", ct, new SqlParameter("@t", type));
        return !await r.ReadAsync(ct) ? null
            : new(FormeLigne.Texte(r, "Type").Trim(), FormeLigne.Texte(r, "Sujet"), FormeLigne.Texte(r, "Corps"), r["Expediteur"] as string, r["Copie"] as string, r["CorpsHtml"] is true);
    }

    /// <summary>
    /// PREPARE le courriel des editions de <paramref name="idDemande"/> (<paramref name="ids"/>, celles que le geste vient d'ecrire) : pour chacune qui part a un destinataire dont le
    /// courriel est connu, le modele, l'objet, le texte et le mode d'envoi « courriel » sur l'edition, et sa ligne dans la file des courriels (v2.DEMANDE_EDITION_EMAIL), sans envoi.
    /// Rend les adresses.
    /// </summary>
    internal static async Task<IReadOnlyList<string>> PreparerCourrielAsync(GesteEnCours geste, IReadOnlyList<int> ids, Modele modele, CancellationToken ct)
    {
        var edition = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        var file = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION_EMAIL", ct);
        if (file.Count == 0 || !edition.Contains("DMNED_EMAIL_TYPE")) return [];
        var adresses = new List<string>();
        foreach (var id in ids)
        {
            string adresse;
            bool imprimee;
            await using (var r = await geste.LireAsync("""
                SELECT RTRIM(DMNED_ADRESSE_MAIL_DESTINATAIRE), CONVERT(bit, ISNULL(DMNED_IMPRESSION, 0)) FROM v2.DEMANDE_EDITION
                WHERE DMNED_ID_DMNED = @i AND ISNULL(DMNED_ADRESSE_MAIL_DESTINATAIRE, '') <> '' AND ISNULL(DMNED_DESIGNATION_DESTINATAIRE, @interne) <> @interne
                """, ct, new SqlParameter("@i", id), new SqlParameter("@interne", EditionsRcsV2.DocumentInterne)))
            {
                if (!await r.ReadAsync(ct)) continue;
                (adresse, imprimee) = (r.GetString(0), r.GetBoolean(1));
            }
            var pose = new Dictionary<string, object?>
            {
                ["DMNED_EMAIL_TYPE"] = modele.Type, ["DMNED_EMAIL_SUJET"] = modele.Sujet, ["DMNED_EMAIL_CORPS"] = modele.Corps, ["DMNED_MAIL_ENVOYE_VALIDATION"] = true,
                // _MAJModeEnvoi (DemandeEdition.cs:1235-1290) : 8 une lettre imprimee, 512 un courriel ; RIG_DEV : 520 imprimee et envoyee, 512 envoyee seulement.
                ["DMNED_MODE_ENVOI"] = (imprimee ? 8 : 0) + 512,
            }.Where(c => edition.Contains(c.Key)).ToList();
            await geste.EcrireAsync($"UPDATE v2.DEMANDE_EDITION SET {string.Join(", ", pose.Select((c, n) => $"{c.Key} = @v{n}"))} WHERE DMNED_ID_DMNED = @i", ct,
                [.. pose.Select((c, n) => new SqlParameter($"@v{n}", c.Value ?? DBNull.Value)), new SqlParameter("@i", id)]);
            await geste.InsererAsync("v2.DEMANDE_EDITION_EMAIL", "DMEEE_ID_DMEEE", new Dictionary<string, object?>
            {
                ["DMEEE_ID_DMNED"] = id, ["DMEEE_TYPE"] = modele.Type, ["DMEEE_SUJET"] = modele.Sujet, ["DMEEE_CORPS"] = modele.Corps, ["DMEEE_FROM"] = modele.De, ["DMEEE_COPY_TO"] = modele.Copie,
                ["DMEEE_CORPS_HTML"] = modele.Html, ["DMEEE_TO"] = adresse, ["DMEEE_DATE_CREATION"] = geste.Maintenant, ["DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE"] = false,
            }.Where(c => file.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value), ct);
            if (!adresses.Contains(adresse, StringComparer.OrdinalIgnoreCase)) adresses.Add(adresse);
        }
        return adresses;
    }
}
