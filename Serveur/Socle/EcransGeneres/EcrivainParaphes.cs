using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Recommandes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Paraphe des livres » (PROC_PARAPH) : le greffe cote et paraphe les registres d'une entreprise (assemblées générales, mouvements de titres), les numérote et facture.
/// Lot 7 du plan-9ec7f16d, 23/12/2026 ; 1 503 saisies du greffe depuis 2025. Lignes : LecteurParaphes.cs.
///
/// SOURCE : le processus PARAPH du moteur VB6 de RIG v2 (M_ETAPE, M_OPERATION, M_ULT de RIG_DEV ; `RigV3.Repetition modele-processus --codes PARAPH`) :
///   - L'ENTREPRISE (étape 2PARAPH, RENTREP ; ULT_PARAPHCLI.cls) : trouvée par son n° de gestion ou son SIREN, sa désignation et son adresse ; ou saisie, si elle n'est
///     pas au registre ;
///   - LES LIVRES (RPARAPH) : un PARAPHE par livre -- libellé, nombre de pages, premier et dernier numéro -- à l'état 2, certificat 1, à la date du jour, au nom de l'agent ;
///   - LES NUMÉROS (étape 4RPARA ; ULT_5NUM_PAR.cls, ULT_ATT_NUMPA.cls) : un numéro de la série PARA de l'année par livre, rangés dans LISTE_PARAPHES (la demande y est liée) ;
///   - LA FACTURE (1CLIENTN, 9VALCLI) : le titre PARAPH de la période tarifaire (« Visa, cote et paraphe des livres », un par livre), au commentaire « Paraphes sur les
///     sociétés : … », et le client dans EXPRIMER ;
///   - LES ÉDITIONS (tableaux FACTURE, PARAPHES, LENVOI) : la facture FACT_3_IMP et le certificat CPARAPH_1_IMP, au même destinataire, le client ; la lettre d'envoi
///     EFORMA1_4_IMP quand les livres partent à une autre adresse (« Client d'expédition »).
/// MESURÉ : 20 saisies tirées au sort (tirer-demandes) rejouées par cet écran (rejouer-guichet), colonne par colonne.
/// ÉCART NOMMÉ : une saisie = une entreprise. RIG v2 en permettait plusieurs dans la même demande ; les 20 saisies tirées n'en ont qu'une.
/// </summary>
internal sealed class EcrivainParaphes : IEcrivainEcran
{
    public string Procedure => "PROC_PARAPH";
    public string Ecran => "Paraphe des livres";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    /// <summary>Le code du processus de RIG v2.</summary>
    internal const string Code = "PARAPH";

    /// <summary>Les marches et leurs champs, au mot près du descripteur (Pont/EcransGeneres/Paraphes.cs).</summary>
    internal const string EtapeEntreprise = "Entreprise", ChampDossier = "Dossier RCS", ChampDesignation = "Désignation", ChampNumeroVoie = "N° de voie", ChampTypeVoie = "Type de voie", ChampVoie = "Voie", ChampComplement = "Complément d'adresse", ChampCodePostal = "Code postal", ChampCommune = "Commune",
                          EtapeLivres = "Livres", ChampLivres = "Livres à parapher", ColonneLibelle = "Livre", ColonnePages = "Pages", ColonnePremier = "Premier numéro", ColonneDernier = "Dernier numéro",
                          SansCertificat = "Sans certificat", SansFacture = "Sans facture";

    private sealed record Livre(string Libelle, string Pages, string Premier, string Dernier);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => CreationV2.Saisi(geste, etape, champ);
        var erreurs = new List<ChampEnErreur>();

        // ------------------------------------------------ L'ENTREPRISE
        LettreDossier.Entreprise? entreprise = null;
        if (S(EtapeEntreprise, ChampDossier) is { Length: > 0 } dossier)
        {
            entreprise = await LettreDossier.EntrepriseAsync(geste, dossier, ct);
            if (entreprise is null) erreurs.Add(IssueGeste.Champ(EtapeEntreprise, ChampDossier, $"Aucun dossier RCS ne porte « {dossier} » dans ce greffe."));
        }
        var designation = S(EtapeEntreprise, ChampDesignation) is { Length: > 0 } saisie ? saisie : entreprise?.Designation ?? "";
        var (numeroVoie, typeVoie, complement) = (S(EtapeEntreprise, ChampNumeroVoie), S(EtapeEntreprise, ChampTypeVoie).ToUpperInvariant(), S(EtapeEntreprise, ChampComplement));
        var (voie, codePostal, commune) = (S(EtapeEntreprise, ChampVoie), S(EtapeEntreprise, ChampCodePostal), S(EtapeEntreprise, ChampCommune));
        var adresseSaisie = numeroVoie.Length + typeVoie.Length + complement.Length + voie.Length + codePostal.Length + commune.Length > 0;
        if (erreurs.Count == 0)
        {
            if (designation.Length == 0) erreurs.Add(IssueGeste.Champ(EtapeEntreprise, ChampDesignation, "Choisissez le dossier RCS de l'entreprise, ou saisissez sa désignation."));
            if (adresseSaisie || entreprise?.IdAdresse is null)
                foreach (var (champ, valeur) in new[] { (ChampVoie, voie), (ChampCodePostal, codePostal), (ChampCommune, commune) })
                    if (valeur.Length == 0) erreurs.Add(IssueGeste.Champ(EtapeEntreprise, champ, CreationV2.Obligatoire(champ)));
            if (typeVoie.Length > 0 && await PersonnesRcs.TypeVoieInconnuAsync(geste, typeVoie, ct) is { } inconnu) erreurs.Add(IssueGeste.Champ(EtapeEntreprise, ChampTypeVoie, inconnu));
        }

        // ------------------------------------------------ LES LIVRES
        var livres = new List<Livre>();
        foreach (var l in ListeSaisie.Lire(S(EtapeLivres, ChampLivres), EtapeLivres, ChampLivres, erreurs))
        {
            void Rouge(string message) => erreurs.Add(IssueGeste.Champ(EtapeLivres, ChampLivres, $"Ligne {l.Rang} : {message}"));
            var livre = new Livre(l[ColonneLibelle], l[ColonnePages], l[ColonnePremier], l[ColonneDernier]);
            if (livre.Libelle.Length == 0) Rouge("le nom du livre manque (REGISTRE DES ASSEMBLEES GENERALES…).");
            else if (livre.Libelle.Length > 128) Rouge($"le nom du livre a {livre.Libelle.Length} caractères, 128 au plus.");
            // Les colonnes de PARAPHE : quatre chiffres.
            foreach (var (nom, valeur) in new[] { (ColonnePages, livre.Pages), (ColonnePremier, livre.Premier), (ColonneDernier, livre.Dernier) })
                if (valeur.Length > 0 && (valeur.Length > 4 || !valeur.All(char.IsAsciiDigit))) Rouge($"« {nom} » : un nombre de quatre chiffres au plus.");
            livres.Add(livre);
        }
        if (livres.Count == 0 && erreurs.All(e => !e.Champ.StartsWith(EtapeLivres, StringComparison.Ordinal))) erreurs.Add(IssueGeste.Champ(EtapeLivres, ChampLivres, "Saisissez au moins un livre à parapher."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // ------------------------------------------------ LA FACTURE, préparée avant toute écriture
        // Le titre et son droit de visa (24-10, puis 26-10) : ARTICLE_COMPOSITION de RIG_DEV n'en donne pas au titre, les 20 factures tirées les portent tous les deux.
        var commentaire = $"Paraphes sur les sociétés : {designation}";
        var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, null, Code, 
            [new FacturationV2.ArticleDemande("21-PARAPH", livres.Count, commentaire) { TraiterCodeTitre = false }, new FacturationV2.ArticleDemande("21-10", livres.Count)], geste.Maintenant, false, ct);
        if (facturation is null) return refusFacturation!;

        // ------------------------------------------------ LES ÉCRITURES
        var numeros = new List<string>();
        foreach (var _ in livres)
        {
            var (numero, refus) = await CreationV2.NumeroAsync(geste, "PARA", geste.Maintenant.Year, ct);
            if (numero is null) return IssueGeste.Refuser(refus!);
            numeros.Add(numero);
        }
        var idAdresse = adresseSaisie || entreprise?.IdAdresse is null
            ? await DirigeantsV2.AdresseAsync(geste, numeroVoie, typeVoie, voie, complement, codePostal, commune, ct) : entreprise!.IdAdresse.Value;
        var affaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        // Le nom que RIG v2 donne à la demande : l'entreprise et ses numéros, séparés de deux blancs.
        var (demande, refusDemande) = await DemandeClotureeV2.EcrireAsync(geste, Code, $"{designation} {string.Join("  ", numeros)}", affaire, ct, modeArrivee: "PTT");
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        var liste = await geste.InsererAsync("v2.LISTE_PARAPHES", "LSTPR_ID_LSTPR", new Dictionary<string, object?> { ["LSTPR_NOMBRE"] = livres.Count, ["LSTPR_NUM_PARA_CREES"] = string.Join(";", numeros) }, ct);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_AUTRE = @l, DMND_FOCUS = 1, DMND_DATE_MODIFICATION = DMND_DATE_CREATION WHERE DMND_ID_DMND = @d", ct,
            new SqlParameter("@l", liste), new SqlParameter("@d", demande.Id));
        var auteur = await AuteurAsync(geste, ct);
        for (var i = 0; i < livres.Count; i++)
            await geste.InsererAsync("v2.PARAPHE", "PRPH_ID_PRPH", new Dictionary<string, object?>
            {
                ["PRPH_ID_LSTPR"] = liste, ["PRPH_ID_DMND"] = demande.Id, ["PRPH_ID_ADRBS"] = idAdresse, ["PRPH_LIBELLE"] = livres[i].Libelle, ["PRPH_NOMBRES_PAGES"] = Vide(livres[i].Pages),
                ["PRPH_NUMRO_PREMIERE"] = Vide(livres[i].Premier), ["PRPH_NUMERO_DERNIERE"] = Vide(livres[i].Dernier), ["PRPH_NUM_PARAPHE"] = numeros[i], ["PRPH_DATE_PARAPHE"] = geste.Maintenant.Date,
                ["PRPH_AUTEUR_PARAPHE"] = auteur, ["PRPH_ETAT_PARAPHE"] = "2", ["PRPH_ETAT_CERTIFICAT"] = "1", ["PRPH_ETAT_INFO"] = "0",
                ["PRPH_DESIGNATION"] = designation.Length > 512 ? designation[..512] : designation,
            }, ct);
        var (facture, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, affaire), ct);
        if (facture is null) return IssueGeste.Refuser(refusFacture!);
        await ExprimerAsync(geste, demande.Id, facture.Facture.Client, facturation.Client.Type, ct);

        var editions = new List<string>();
        var destinataire = await DestinataireClientAsync(geste, facture.Facture.Client, ct);
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        foreach (var (modele, sans, libelle, rectoVerso) in new[] { ("FACT_3_IMP", SansFacture, "facture", true), ("CPARAPH_1_IMP", SansCertificat, "certificat de paraphe", false) })
            if (!EditionsRcsV2.Coche(S(EditionsRcsV2.Etape, sans)))
            {
                await LignesEditionV2.AjouterAsync(geste, demande.Id, modele, 1, null, "sceau-et-signature", ct, rectoVerso: rectoVerso, idDestinataire: destinataire, idUtilisateur: utilisateur);
                editions.Add(libelle);
            }
        if (facturation.Expedition is { Id: { } expedition } && expedition != facture.Facture.Client)
        {
            await LignesEditionV2.AjouterAsync(geste, demande.Id, "EFORMA1_4_IMP", 1, null, "signature", ct, idDestinataire: await DestinataireClientAsync(geste, expedition, ct), idUtilisateur: utilisateur);
            editions.Add("lettre d'envoi");
        }

        var pluriel = numeros.Count > 1 ? "s" : "";
        return IssueGeste.Ecrit($"{numeros.Count} livre{pluriel} paraphé{pluriel} pour {designation} : n° {string.Join(", ", numeros)}, demande {demande.Numero} validée ; {facture.Message()} ; éditions mises dans la file : " +
                                $"{(editions.Count == 0 ? "aucune" : string.Join(", ", editions))}.", [demande.Id.ToString(CultureInfo.InvariantCulture)],
        [
            new TraceGeste("demande", $"le paraphe de {numeros.Count} livre{pluriel} de {designation}", demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Demande = demande.Numero, Numeros = numeros, Livres = livres.Select(l => l.Libelle).ToArray(), Facture = facture.Facture.Numero }),
            .. facture.Traces(idClientCree),
        ]);
    }

    /// <summary>L'auteur du paraphe, comme RIG v2 l'écrit : sa civilité, son prénom, son nom en capitales (« MR Renaud RIVAT »).</summary>
    private static async Task<string> AuteurAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Civilite, Prenom, Nom FROM soc.Compte WHERE Id = @a", ct, new SqlParameter("@a", geste.Agent.Id));
        if (!await r.ReadAsync(ct)) return geste.Agent.NomAffiche;
        var auteur = string.Join(" ", new[] { FormeLigne.Texte(r, "Civilite").Trim(), FormeLigne.Texte(r, "Prenom").Trim(), FormeLigne.Texte(r, "Nom").Trim().ToUpperInvariant() }.Where(t => t.Length > 0));
        return auteur.Length > 50 ? auteur[..50] : auteur;
    }

    /// <summary>Le client de la demande (EXPRIMER) : sa catégorie, en compte ou divers ; les colonnes que RIG v2 laisse à leur DEFAULT.</summary>
    private static async Task ExprimerAsync(GesteEnCours geste, int demande, int client, string type, CancellationToken ct)
    {
        if ((await EditionsV2.ColonnesAsync(geste, "v2.EXPRIMER", ct)).Count > 0)
            await geste.EcrireAsync("""
                INSERT INTO v2.EXPRIMER (X_EXPRM_ID_CLIEN, X_EXPRM_ID_DMND, X_EXPRM_DESIGNATION, X_EXPRM_LOCALITE_POSTALE, X_EXPRM_CATEGORIE_CLIENT, X_EXPRM_TYPE_ADRESSE) VALUES (@c, @d, '', '', @t, 'P')
                """, ct, new SqlParameter("@c", client), new SqlParameter("@d", demande), new SqlParameter("@t", type == "C" ? "COMPTE" : "DIVERS"));
    }

    /// <summary>Le client en destinataire d'une édition, son adresse détaillée et son bloc (INFO_DESTINATAIRE, tel que le moteur VB6 l'écrit).</summary>
    internal static async Task<int> DestinataireClientAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        var bloc = (await FacturationV2.AdresseClientAsync(geste, client, ct))?.Bloc ?? "";
        Dictionary<string, object?> valeurs;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) c.Civilite, c.Nom, c.Prenom, a.Id, a.NumeroVoie, a.ComplementNumero, tv.Libelle AS Voie, a.NomVoie, a.SuiteAdresse, a.BoitePostale, a.CodePostal, a.Localite, a.Cedex, a.Pays,
                   ca.CodePostal AS CpClient, ca.Localite AS LocaliteClient, ca.Pays AS PaysClient, ca.TypeAdresse
            FROM rec.Client AS c LEFT JOIN rec.ClientAdresse AS ca ON ca.IdClient = c.Id LEFT JOIN rcs.Adresse AS a ON a.Id = ca.IdAdresse LEFT JOIN ref.TypeVoie AS tv ON tv.Code = a.TypeVoie
            WHERE c.Id = @c ORDER BY ca.ParDefaut DESC, ca.Id
            """, ct, new SqlParameter("@c", client)))
        {
            await r.ReadAsync(ct);
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            var nom = $"{T("Nom")} {T("Prenom")}".Trim();
            var baseLue = r["Id"] is int;
            valeurs = new Dictionary<string, object?>
            {
                ["INFDS_ID_ADRBS"] = baseLue ? r["Id"] : null, ["INFDS_TRANSMISSION"] = "IMP", ["INFDS_DATE_EN_TETE"] = geste.Maintenant.Date, ["INFDS_CIVILITE"] = Vide(T("Civilite")),
                ["INFDS_NOM_DESTINATAIRE"] = nom.Length > 255 ? nom[..255] : nom, ["INFDS_FORMAT_NON_STRUCTURE"] = true, ["INFDS_BLOC_ADRESSE"] = $"{nom}|{bloc}",
                // Le complément d'adresse n'est que dans le bloc. Le type de voie sur trois lettres, celui de l'adresse du client (« Rue », « Ave », « Che »).
                ["INFDS_NUMERO_VOIE"] = Vide(T("NumeroVoie")), ["INFDS_COMPLEMENT_NO"] = Vide(T("ComplementNumero")), ["INFDS_TYPE_VOIE"] = T("Voie") is { Length: > 0 } v ? v[..Math.Min(3, v.Length)] : null,
                ["INFDS_NOM_VOIE"] = T("NomVoie") is { Length: > 0 } n ? n[..Math.Min(35, n.Length)] : null, ["INFDS_BOITE_POSTALE"] = Vide(T("BoitePostale")),
                ["INFDS_CODE_POSTAL"] = Vide(baseLue ? T("CodePostal") : T("CpClient")), ["INFDS_LOCALITE_POSTALE"] = (baseLue ? T("Localite") : T("LocaliteClient")) is { Length: > 0 } l ? l[..Math.Min(35, l.Length)] : null,
                ["INFDS_CEDEX"] = Vide(T("Cedex")), ["INFDS_PAYS"] = Vide(baseLue ? T("Pays") : T("PaysClient")), ["INFDS_CLIENT"] = true, ["INFDS_LOT_PRET"] = false, ["INFDS_LOT_TRANSMIS"] = false,
                ["INFDS_ID_CLIEN"] = client, ["INFDS_TYPE_ADRESSE"] = T("TypeAdresse") is { Length: > 0 } t ? t : "P",
            };
        }
        var presentes = await EditionsV2.ColonnesAsync(geste, "v2.INFO_DESTINATAIRE", ct);
        return await geste.InsererAsync("v2.INFO_DESTINATAIRE", "INFDS_ID_INFDS", valeurs.Where(v => presentes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }

    private static string? Vide(string t) => t.Length == 0 ? null : t;
}
