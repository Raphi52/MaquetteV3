using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les documents joints à chaque PC d'une demande d'ordonnance au Trésor (PROC_ORDOTPG) : l'état des frais, la répartition Chorus et, si l'agent le demande, le récapitulatif détaillé.
/// Chacun part dans les éditions de la demande, prêt à imprimer, comme TpgEdition.CreateTpgEdition (Outils\DLL\RigMetier\Facture\TpgEdition.cs:69-82) : « émission simple », la PC pour
/// source, un même groupe pour toute la création. Les pages et les calculs : Editions\DocumentsTresor.cs.
/// </summary>
internal static class DocumentsDemandeTresor
{
    internal static async Task DeposerAsync(GesteEnCours geste, int idLigne, int idFille, string groupe, bool recapitulatif, CancellationToken ct)
    {
        var (enTete, detail, chorus, idPc, titrePc) = await ContenuAsync(geste, idLigne, ct);
        var documents = new List<(string Titre, byte[] Pdf)>
        {
            ("État des frais", DocumentsTresor.EtatDesFrais(enTete, detail)), ("Répartition CHORUS", DocumentsTresor.TableauxChorus(enTete, chorus)),
        };
        if (recapitulatif) documents.Add(("Récapitulatif détaillé des ordonnances au Trésor", DocumentsTresor.Recapitulatif(enTete, detail)));
        foreach (var (titre, pdf) in documents)
        {
            var libelle = $"{titre} - {titrePc}";
            await EditionsV2.DemandeEditionAsync(geste, idFille, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle, "PROC_COLL", idPc.ToString(CultureInfo.InvariantCulture), null, "Production", ct,
                new Dictionary<string, object?>
                {
                    ["DMNED_PHASE_TRAITEMENT"] = "P", ["DMNED_NUM_GROUPE"] = groupe, ["DMNED_DESIGNATION_DESTINATAIRE"] = EditionsEvenementV2.DocumentInterne, ["DMNED_LIBELLE_SOURCE"] = "Procédure Collective", ["DMNED_NUM_DOCUMENT_EDITION"] = await EditionsV2.RangerPdfAsync(geste, pdf, ct),
                });
        }
    }

    /// <summary>Ce que les trois documents impriment, relu de la ligne de la demande : rien n'est repris d'une autre demande de la même PC.</summary>
    internal static async Task<(DocumentsTresor.EnTete EnTete, DocumentsTresor.Detail Detail, DocumentsTresor.Chorus Chorus, int IdPc, string TitrePc)> ContenuAsync(GesteEnCours geste, int idLigne,
        CancellationToken ct)
    {
        var greffe = await GreffeEditions.PiedExpressoAsync(geste.Base, ct, geste.Transaction);
        var lyon = await GreffeEditions.CodeGreffeAsync(geste.Base, ct, geste.Transaction) == "6901";
        var signataire = await FacturationV2.ReglageAsync(geste, "ORDOTPG_NOM_SIGNATAIRE_REQUETE", ct) ?? "";
        int idPc;
        int? adresse;
        DocumentsTresor.EnTete enTete;
        string titrePc, greffier, fonction;
        var parametre = new SqlParameter("@l", idLigne);
        await using (var r = await geste.LireAsync("""
            SELECT p.Id, p.NumeroProcedure, p.NomAffaire, p.NomDebiteurPrincipal, p.MotifCloture, p.DateCloture, p.Solution, p.DateSolution, p.TypeProcedure, p.DateOuverture, p.DateSortieCrise,
                   p.DateSauvegarde, p.DateRetablissementProfessionnel, p.EstAuForfait, c.Abrege, i.NumeroRole, e.Id AS IdEntreprise, e.Civilite, e.Denomination, e.Prenom, e.Patronyme,
                   e.SirenDeclare AS Siren, e.IdAdresse, g.Nom AS GreffierNom, g.Prenom AS GreffierPrenom, s.LibelleDeveloppe AS GreffierFonction, m.Fonction AS MandataireFonction,
                   m.Civilite AS MandataireCivilite, m.Denomination AS MandataireNom, m.ComplementDenomination AS MandataireComplement,
                   (SELECT COUNT(*) FROM pcol.DebiteurEtendu AS x WHERE x.IdProcedure = p.Id) AS Extensions
            FROM fac.LigneDemandeTresor AS l INNER JOIN pcol.ProcedureCollective AS p ON p.Id = l.IdProcedure
            LEFT JOIN fac.Client AS c ON c.Id = p.IdClient LEFT JOIN pcol.Decision AS j ON j.Id = l.IdDecision LEFT JOIN pcol.Instance AS i ON i.Id = j.IdInstance
            LEFT JOIN rcs.Identite AS e ON e.Id = p.IdIdentite LEFT JOIN ref.GreffierAssermente AS g ON g.Id = j.IdGreffierAssermente LEFT JOIN ref.Statut AS s ON s.Code = g.Statut
            OUTER APPLY (SELECT TOP (1) f.Libelle AS Fonction, n.Civilite, n.Denomination, n.ComplementDenomination
                         FROM pcol.MandataireDesigne AS d INNER JOIN pcol.MandataireNomme AS n ON n.Id = d.IdMandataireJudiciaire LEFT JOIN pcol.FonctionOrgane AS f ON f.Code = d.FonctionOrgane
                         WHERE d.IdProcedure = p.Id AND d.EstMissionTerminee = 0 AND d.FonctionOrgane IN ('LQJ', 'RDC', 'LIQ', 'MDJ') ORDER BY d.Ordre, d.Id) AS m
            WHERE l.Id = @l
            """, ct, parametre))
        {
            await r.ReadAsync(ct);
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            idPc = CriteresConsultation.EntierDe(r, "Id")!.Value;
            adresse = CriteresConsultation.EntierDe(r, "IdAdresse");
            var sansEntreprise = CriteresConsultation.EntierDe(r, "IdEntreprise") is null;
            var nom = T("Denomination").Length > 0 ? T("Denomination") : $"{T("Prenom")} {T("Patronyme")}".Trim();
            if (T("Civilite") is { Length: > 0 } civilite && civilite is not ("PM" or "PP" or "ND")) nom = $"{civilite} {nom}";
            var numero = T("NumeroProcedure");
            enTete = new DocumentsTresor.EnTete(greffe, numero.Length > 0 ? numero : T("Abrege"), T("NumeroRole"), sansEntreprise ? "" : nom, T("Siren"), "",
                string.Join(" ", new[] { T("MandataireFonction"), T("MandataireCivilite"), T("MandataireNom"), T("MandataireComplement") }.Where(x => x.Length > 0)), sansEntreprise);
            (greffier, fonction) = signataire.Trim() is { Length: > 0 } saisi ? (saisi, "greffier")
                : ($"{T("GreffierPrenom")} {T("GreffierNom")}".Trim(), T("GreffierFonction") is { Length: > 0 } f ? f : "greffier");
            titrePc = Titre(r, T, numero);
        }
        if (adresse is { } a && await EditionsEvenement.BlocAdresseAsync(geste, a, ct) is { Length: > 0 } bloc)
            enTete = enTete with { Adresse = bloc.Split('|')[0] };   // la maquette n'imprime que la première ligne (éditions 4451856, 4451861 et 4451867)

        var factures = new List<DocumentsTresor.Piece>();
        await using (var r = await geste.LireAsync("""
            SELECT f.NumeroFacture, f.DateFacture, f.MontantTtc, f.MontantTva, l.Id AS IdLigne, l.CodeArticle, l.Libelle, l.Commentaire, l.Quantite, l.PrixUnitaire, l.TauxTva, l.MontantTtc AS Ttc,
                   ISNULL(l.MontantInpi, 0) + ISNULL(l.MontantBodacc, 0) + ISNULL(l.MontantAutre, 0) AS Debours, a.TypeArticle, a.EstHuissier
            FROM (SELECT NumeroFacture, MIN(Id) AS Rang FROM fac.FactureDemandeTresor WHERE IdLigneDemandeTresor = @l AND NumeroFacture IS NOT NULL GROUP BY NumeroFacture) AS x
            INNER JOIN fac.Facture AS f ON f.NumeroFacture = x.NumeroFacture LEFT JOIN fac.LigneFacture AS l ON l.NumeroFacture = f.NumeroFacture
            OUTER APPLY (SELECT TOP (1) t.TypeArticle, t.EstHuissier FROM fac.Article AS t WHERE t.CodeArticle = l.CodeArticle AND t.DateApplication <= CONVERT(date, @le) ORDER BY t.DateApplication DESC, t.Id DESC) AS a
            ORDER BY x.Rang, l.Id
            """, ct, new SqlParameter("@l", idLigne), new SqlParameter("@le", geste.Maintenant)))
            while (await r.ReadAsync(ct))
            {
                decimal D(string c) => r[c] is DBNull ? 0 : Convert.ToDecimal(r[c], CultureInfo.InvariantCulture);
                var numero = FormeLigne.Texte(r, "NumeroFacture");
                if (factures.Count == 0 || factures[^1].Numero != numero)
                    factures.Add(new DocumentsTresor.Piece(numero, (DateTime)r["DateFacture"], D("MontantTtc"), D("MontantTva"), new List<DocumentsTresor.Article>()));
                if (r["IdLigne"] is DBNull) continue;
                ((List<DocumentsTresor.Article>)factures[^1].Articles).Add(new DocumentsTresor.Article(FormeLigne.Texte(r, "CodeArticle").Trim(), FormeLigne.Texte(r, "TypeArticle").Trim(),
                    FormeLigne.Texte(r, "Libelle"), FormeLigne.Texte(r, "Commentaire"), Convert.ToInt32(r["Quantite"], CultureInfo.InvariantCulture), D("PrixUnitaire"), D("TauxTva"), D("Ttc"), D("Debours"),
                    r["EstHuissier"] as bool?));
            }
        var encaisses = new List<DocumentsTresor.Encaisse>();
        await using (var r = await geste.LireAsync("""
            SELECT v.DateVentilation, v.Montant, e.NumeroTitre, e.NomPayeur
            FROM (SELECT IdVentilation, MIN(Id) AS Rang FROM fac.FactureDemandeTresor WHERE IdLigneDemandeTresor = @l AND IdVentilation IS NOT NULL GROUP BY IdVentilation) AS x
            INNER JOIN fac.Ventilation AS v ON v.Id = x.IdVentilation INNER JOIN fac.Encaissement AS e ON e.Id = v.IdEncaissement ORDER BY x.Rang
            """, ct, new SqlParameter("@l", idLigne)))
            while (await r.ReadAsync(ct))
                encaisses.Add(new DocumentsTresor.Encaisse(r["DateVentilation"] as DateTime?, FormeLigne.Texte(r, "NumeroTitre").Trim(), FormeLigne.Texte(r, "NomPayeur").Trim(), Convert.ToDecimal(r["Montant"], CultureInfo.InvariantCulture)));

        var detail = new DocumentsTresor.Detail(DocumentsTresor.Lignes(factures, encaisses), DocumentsTresor.Solde(factures, encaisses), DocumentsTresor.TvaParTaux(factures), greffier, fonction, geste.Maintenant);
        return (enTete, detail, DocumentsTresor.Repartir(factures, encaisses, lyon), idPc, titrePc);
    }

    /// <summary>Le titre d'une PC (ProcedureCollective.MetierTitreBase, JUDICIAIRE\ProcedureCollective.cs:159-213), sans la prochaine audience que RIG v2 y ajoute quand il y en a une.</summary>
    private static string Titre(SqlDataReader r, Func<string, string> T, string numero)
    {
        string? Le(string c) => r[c] is DateTime d ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : null;
        var extensions = CriteresConsultation.EntierDe(r, "Extensions") ?? 0;
        var titre = numero.Length == 0 ? "PC en attente de numérotation..."
            : $"PC n° {numero} : " + (extensions == 0 ? T("NomAffaire") : $"{T("NomDebiteurPrincipal")} ( + {extensions} extension{(extensions > 1 ? "s" : "")})");
        var etape = T("MotifCloture").Length > 0 && Le("DateCloture") is { } cloture ? $"{T("MotifCloture")} du {cloture}"
            : T("Solution").Length > 0 && Le("DateSolution") is { } solution ? $"{T("Solution")} du {solution}"
            : T("TypeProcedure") == "1" && Le("DateOuverture") is { } ouverture ? $"Redressement judiciaire du {ouverture}"
            : Le("DateSortieCrise") is { } crise ? $"Traitement sortie de crise du {crise}"
            : Le("DateSauvegarde") is { } sauvegarde ? $"Sauvegarde du {sauvegarde}"
            : Le("DateRetablissementProfessionnel") is { } retablissement ? $"Rétablissement professionnel du {retablissement}" : null;
        if (etape is not null) titre += $" ({etape}) ";
        return numero.Length == 0 ? titre : titre + (r["EstAuForfait"] is true ? " au forfait" : " à l'acte");
    }
}
