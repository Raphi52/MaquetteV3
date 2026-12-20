using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3Desktop;
using static RigV3.Contrats.EcransMain.ChampsDecisionCommandeWeb;
using static RigV3.Contrats.EcransMain.RoutesTraitementCommandesWeb;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>Contrôle commun à la lecture, à la préparation sans écriture et à la validation.
/// Référence NéoRIG 75b5223b3, src/RIG.Domain/Rcs/CommandesWeb et
/// src/RIG.Infrastructure/Persistence/Repositories. Les paramètres du greffe sont repris dans soc.Reglage.</summary>
public static class DecisionsCommandesWeb
{
    internal sealed record Fusion(string Source, string Identifiant, string? Numero, int? Procedure,
        string Generation, string? Processus, string Papier, bool RectoVerso);
    internal sealed record Piece(PieceCertificatLue Vue, Fusion? Fusion = null, int? Etablissement = null);
    internal sealed record Calcul(DecisionCommandeWebLue Vue, Piece[] Pieces, Dictionary<string, string> Choix,
        bool AvecNonFaillite = false);

    /// <summary>Les mêmes valeurs que Valider, dont Dossier ou NonInscrit. Rien n'est écrit.</summary>
    public static async Task<DecisionCommandeWebLue> LireAsync(SqlConnection cn, Appelant agent, string greffe, int commande,
        IReadOnlyDictionary<string, string> valeurs, DateTime maintenant, CancellationToken ct)
        => await AdressesCommandesWeb.AutoriseAsync(cn,agent,greffe,ct)
            ? (await CalculerAsync(cn, null, greffe, commande, valeurs, maintenant, ct)).Vue
            : new() { Refus = AdressesCommandesWeb.AccesRefuse };

    internal static async Task<Calcul> CalculerAsync(SqlConnection cn, GesteEnCours? geste, string greffe, int commande,
        IReadOnlyDictionary<string, string> valeurs, DateTime maintenant, CancellationToken ct)
    {
        var lecteur = new Lecture(cn, geste, greffe, commande, valeurs, DateOnly.FromDateTime(maintenant), ct);
        try { return await lecteur.CalculerAsync(); }
        catch (SqlException e) when (e.Number is 207 or 208)
        {
            // Un objet manquant ne prouve ni l'absence de procédure ni l'absence de formalité.
            return lecteur.Refuser("Contrôle impossible : la base du greffe ne fournit pas toutes les données nécessaires aux certificats.");
        }
    }

    private sealed class Lecture(SqlConnection cn, GesteEnCours? geste, string greffe, int commande,
        IReadOnlyDictionary<string, string> valeurs, DateOnly jour, CancellationToken ct)
    {
        private readonly Dictionary<string, string> choix = new(valeurs, StringComparer.Ordinal);
        private readonly List<Piece> pieces = [];
        private readonly List<string> reserves = [];
        private readonly List<object> lus = [];
        private DecisionCommandeWebLue vue = new() { DateTravail = jour };
        private int cible, entreprise;
        private bool ni;
        private string siren = "", recu = "", produit = "", typeRcs = "";
        private bool radie;
        private int exemplaires;
        // ConcordanceRecu.cs:40-46,80-81. Un identifiant incomplet ne suffit pas à l'automate.
        private bool MemeSiren
        {
            get
            {
                var chiffres = new string([.. siren.Where(char.IsAsciiDigit)]);
                return chiffres.Length == 9 && chiffres.SequenceEqual(recu.Where(char.IsAsciiDigit));
            }
        }
        private DateOnly? dateCommande;
        private bool affichage;
        private bool avecNonFaillite;
        private Procedure? procedure;
        private string? refus;

        public Calcul Refuser(string motif) => new(vue with { Refus = motif, Reserve = Message }, [], choix);
        private string? Message => reserves.Count > 0 ? string.Join(" ", reserves) : null;

        // En écriture, HOLDLOCK garde les lignes et les intervalles lus jusqu'à la fin de la transaction.
        // L'empreinte porte sur les entrées effectivement relues et le choix, jamais sur une décision du client.
        private async Task<List<T>> Lire<T>(string sql, Func<SqlDataReader, T> lire, params (string, object)[] parametres)
        {
            await using var cmd = new SqlCommand(sql, cn, geste?.Transaction);
            foreach (var (nom, valeur) in parametres) cmd.Parameters.AddWithValue(nom, valeur);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            var lignes = new List<T>();
            while (await r.ReadAsync(ct)) lignes.Add(lire(r));
            lus.Add(lignes);
            return lignes;
        }

        private static string Texte(SqlDataReader r, int n) => r.IsDBNull(n) ? "" : r.GetValue(n).ToString()!.Trim();
        private static DateOnly? Date(SqlDataReader r, int n) => r.IsDBNull(n) ? null : DateOnly.FromDateTime(r.GetDateTime(n));
        private static int Nombre(string? v) => int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1;
        private static string Chiffres(int n) => n.ToString(CultureInfo.InvariantCulture);

        private async Task<string?> Parametre(string code) =>
            (await Lire("SELECT Valeur FROM soc.Reglage WITH (HOLDLOCK) WHERE Code=@code", r => Texte(r, 0), ("@code", code))).SingleOrDefault();

        public async Task<Calcul> CalculerAsync()
        {
            choix.Remove(ChampsDecisionCommandeWeb.Version);
            choix.Remove(Confirmation);
            ni = !string.IsNullOrWhiteSpace(choix.GetValueOrDefault(ChampNonInscrit));
            cible = Nombre(choix.GetValueOrDefault(ni ? ChampNonInscrit : ChampDossier));
            if (cible <= 0 || ni && !string.IsNullOrWhiteSpace(choix.GetValueOrDefault(ChampDossier)))
                return Refuser(EcritureCommandesWeb.CibleNonRetenue);

            // CommandeWebRepository.cs:133,168. Les premières reprises n'avaient pas la colonne du compteur.
            bool compteur = (await Lire("SELECT COL_LENGTH('v2.COMMANDE_WEB','CMDWB_NB_EXEMPLAIRES')", r => !r.IsDBNull(0))).Single();
            var c = (await Lire($"""
                SELECT CMDWB_FAMILLE,CMDWB_SIREN,CMDWB_TYPE_PRODUIT,CMDWB_DATE_COMMANDE,CMDWB_ETAT,CMDWB_ORIGINE,
                       CMDWB_DATE_MODIFICATION,CMDWB_FLUX,CMDWB_REFERENCE_COMMANDE,CMDWB_ID_DMND,
                       {(compteur ? "CMDWB_NB_EXEMPLAIRES" : "1")},CMDWB_CODE_GREFFE
                FROM v2.COMMANDE_WEB WITH (HOLDLOCK) WHERE CMDWB_ID_CMDWB=@id
                """, r => new { Famille = Convert.ToInt32(r[0]), Siren = Texte(r,1), Produit = Texte(r,2).ToUpperInvariant(),
                    Date = Date(r,3), Etat = Texte(r,4), Origine = Texte(r,5), Modification = r[6], Flux = r[7] as byte[],
                    Reference = Texte(r,8), Demande = Texte(r,9), Nombre = Nombre(Texte(r,10)), Greffe = Texte(r,11) }, ("@id",commande))).SingleOrDefault();
            if (c is null) return Refuser(EcritureCommandesWeb.Introuvable);
            // LectureCommandesWeb.cs:336-355. La ligne appartient au greffe ouvert ; le flux peut viser son ancien code.
            var flux = FluxCommandeWeb.Lire(c.Flux);
            if (c.Greffe != greffe || !await AdressesCommandesWeb.DestinationsValidesAsync(cn,geste,greffe,[flux.CodeGreffe],ct))
                return Refuser(AdressesCommandesWeb.AccesRefuse);
            if (c.Etat is not ("A" or "T")) return Refuser(EcritureCommandesWeb.DejaTraitee);
            if (c.Origine is not ("IG" or "SL")) return Refuser(RejetCommandesWeb.SaisieAuGuichet);
            if (c.Famille is not (5 or 13)) return Refuser("Cette commande ne porte pas de certificat.");
            recu = c.Siren;
            produit = c.Produit;
            dateCommande = c.Date;
            exemplaires = Math.Max(1, c.Nombre);
            var dossier = (await Lire($"""
                SELECT e.Id,e.Siren,{(ni ? "d.NINSC_NUM_NON_INSCRIT" : "d.NumeroGestion")},e.Denomination,{(ni ? "NULL,d.NINSC_DATE_RADIATION" : "d.TypeRcs,d.DateRadiation")}
                FROM {(ni ? "v2.NON_INSCRIT" : "rec.DossierRcs")} AS d WITH (HOLDLOCK)
                JOIN rec.Entreprise AS e WITH (HOLDLOCK) ON e.Id={(ni ? "d.NINSC_ID_RPRTR" : "d.IdEntreprise")} WHERE {(ni ? "d.NINSC_ID_NINSC" : "d.Id")}=@id
                """, r => new { Entreprise = r.GetInt32(0), Siren = Texte(r,1), Gestion = Texte(r,2), Nom = Texte(r,3),
                    Type = Texte(r,4), Radiation = Date(r,5) }, ("@id",cible))).SingleOrDefault();
            if (dossier is null) return Refuser(EcritureCommandesWeb.CibleDisparue);
            entreprise = dossier.Entreprise;
            siren = dossier.Siren;
            typeRcs = dossier.Type;
            radie = dossier.Radiation is not null;
            // ArretAvantImpression.cs:24-42 : seule la valeur 0 coupe la relecture.
            affichage = await Parametre("CMDWB_AFFICHAGE_AVANT_IMPRESSION") != "0";
            if (c.Famille == 5) await FailliteAsync();
            else await OppositionAsync();
            if (refus is not null) return Refuser(refus);
            if (pieces.Count == 0) return Refuser(EcritureCommandesWeb.RienADelivrer);
            // EditionsV2.DemandeEditionAsync ne garde que les colonnes disponibles dans la reprise.
            // Un certificat ne peut être considéré comme édité sans ses informations de génération.
            var file = (await Lire("""
                SELECT COL_LENGTH('v2.DEMANDE_EDITION','DMNED_CODE_MAQUETTE'),
                       COL_LENGTH('v2.DEMANDE_EDITION','DMNED_NOMBRE_EXEMPLAIRE'),
                       COL_LENGTH('v2.DEMANDE_EDITION','DMNED_TYPE_GENERATION'),
                       COL_LENGTH('v2.DEMANDE_EDITION','DMNED_CODE_ENTITE_SOURCE'),
                       COL_LENGTH('v2.DEMANDE_EDITION','DMNED_VALEUR_ID_SOURCE'),
                       COL_LENGTH('v2.DEMANDE_EDITION','DMNED_AFF_AVANT_IMPRESSION')
                """, r => new { Complete = !Enumerable.Range(0,5).Any(r.IsDBNull), Relecture = !r.IsDBNull(5) })).Single();
            if (!file.Complete) return Refuser("La file des éditions ne permet pas de produire tous les certificats.");
            if (pieces.Any(p => p.Vue.AvantImpression) && !file.Relecture)
                return Refuser("La file des éditions ne permet pas la relecture avant impression.");
            if (c.Flux is null || flux.Illisible || flux.LignesLivraison.Count == 0)
                return Refuser("Livraison absente ou illisible : aucun certificat ne peut être édité.");
            if (!pieces.Any(p => p.Vue.Lettre))
            {
                if (string.IsNullOrWhiteSpace(await Parametre("NOM_FICHIER_SIGNATURE")))
                    return Refuser("Signature de la lettre d'accompagnement absente.");
                pieces.Insert(0, new(new(EscalierCommande.DocumentLettre, EcritureCommandesWeb.MaquetteLettre, 1, true, false)));
            }
            if (pieces.Any(p => p.Fusion is null && !p.Vue.Lettre))
            {
                if (string.IsNullOrWhiteSpace(await Parametre("NOM_FICHIER_SCEAU_ET_SIGNATURE")))
                    return Refuser("Sceau du certificat absent.");
                await Parametre("REQUI_RECTO_VERSO"); // Entrée de la version des pièces.
            }
            foreach (var p in pieces.Where(p => p.Fusion is null))
            {
                var modele = await Lire("""
                    SELECT R_CODEMODELE_LIBELLE_ECRAN FROM v2.CODE_MODELE_DOC WITH (HOLDLOCK) WHERE R_CODEMODELE_VALEUR=@m
                    """, r => Texte(r,0), ("@m",p.Vue.Maquette));
                if (string.IsNullOrWhiteSpace(modele.SingleOrDefault())) return Refuser($"Maquette {p.Vue.Maquette} absente du greffe.");
            }
            var selection = choix.Where(x => x.Key is ChampDossier or ChampNonInscrit or ChampCertificats or ChampCertificatDeFaillite
                or ChampQuantite or SousTypes or Publication or Opposition or Projet or Etablissement).OrderBy(x => x.Key, StringComparer.Ordinal);
            var version = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { cn.Database, commande, jour, selection, lus, pieces })));
            vue = vue with { Version = version, Reserve = Message, ConfirmationRequise = reserves.Count > 0,
                Pieces = [.. pieces.Select(p => p.Vue)] };
            choix[ChampsDecisionCommandeWeb.Version] = version;
            return new(vue, [.. pieces], choix, avecNonFaillite);
        }

        private sealed record Procedure(int Id, int? Dossier, string Source, string Numero, bool? Diffusable,
            DateTime? Ouverture, int? Entreprise);

        // CertificatsFailliteRepository.cs:189-250, ProcedureDeLaCibleQuery.cs:21-43,
        // DelivranceNonFaillite.cs:131-183 et TraitementNonFaillite.cs:45-89 (75b5223b3).
        private async Task ControlerNonFailliteAsync()
        {
            // Le blocage se cherche sur le répertoire, la procédure à éditer sur le dossier.
            // Ne pas éliminer une ligne incohérente avant le tri : elle pourrait masquer la dernière procédure.
            var procedures = await Lire("""
                SELECT p.PRCLL_ID_PRCLL,p.PRCLL_ID_DSRCS,p.PRCLL_NUMERO_SOURCE,p.PRCLL_NUM_PC,
                    CASE WHEN (p.PRCLL_NON_DIFFUSABLE=1 AND p.PRCLL_ID_NINSC IS NULL)
                           OR cl.R_CODECLOTUR_ARRET_DIFF_INFO=1 OR p.PRCLL_ETAT_PC='N' THEN 0
                         WHEN p.PRCLL_NON_DIFFUSABLE IS NULL OR NULLIF(TRIM(p.PRCLL_ETAT_PC),'') IS NULL THEN NULL
                         ELSE 1 END, p.PRCLL_DATE_OUVERTURE,p.PRCLL_ID_RPRTR
                FROM v2.PROCEDURE_COLLECTIVE AS p WITH (HOLDLOCK)
                LEFT JOIN v2.CODE_CLOTURE AS cl WITH (HOLDLOCK) ON cl.R_CODECLOTUR_VALEUR=p.PRCLL_CODE_CLOTURE
                WHERE p.PRCLL_ID_RPRTR=@e OR (@ni=0 AND p.PRCLL_ID_DSRCS=@id)
                ORDER BY p.PRCLL_DATE_OUVERTURE DESC,p.PRCLL_ID_PRCLL DESC
                """, r => new Procedure(r.GetInt32(0), r[1] as int?, Texte(r,2), Texte(r,3),
                    r.IsDBNull(4) ? null : r.GetInt32(4)==1, r[5] as DateTime?, r[6] as int?),
                ("@e", entreprise), ("@ni",ni), ("@id",cible));
            if (procedures.Any(p => p.Entreprise != entreprise || p.Diffusable is null))
            { refus = "Rattachement ou diffusion de la procédure collective à vérifier."; return; }
            procedure = procedures.FirstOrDefault(p => ni || p.Dossier == cible);
            if (procedure?.Source.Length == 0) procedure = null;
            bool bloque = procedures.Count >= 2 || procedures.Any(p => p.Diffusable == true);
            bool averee = bloque && MemeSiren && procedure is { Diffusable: true };
            bool manuel = await Parametre("CMDWEB_FAILLITE_CONTROLE_MANUEL") != "0";
            if (bloque && procedure is null) { refus = EscalierCommande.AucunCertificatDelivrable; return; }
            if (averee)
            {
                if (manuel) reserves.Add("Faillite avérée : le greffe exige une validation manuelle.");
            }
            else if (bloque) reserves.Add("Procédure à vérifier : confirmez le certificat choisi.");
            else
            {
                // DossierX2PlusRecent.cs:56-75, CertificatsFailliteRepository.cs:259-305.
                var secondaire = await Lire("""
                    SELECT TOP (1) d.TypeRcs FROM rec.DossierRcs AS d WITH (HOLDLOCK)
                    WHERE d.IdEntreprise=@e AND d.DateRadiation IS NULL AND LEN(d.TypeRcs)=2
                      AND (RIGHT(d.TypeRcs,1)='1' OR (RIGHT(d.TypeRcs,1)='2' AND d.Id<>@id))
                    ORDER BY d.DateImmatriculation DESC,d.Id DESC
                    """, r => Texte(r,0), ("@e",entreprise), ("@id",ni ? -1 : cible));
                if (secondaire.FirstOrDefault()?.EndsWith('2') == true) reserves.Add("Dossier secondaire plus récent.");
                if (!ni)
                {
                    var mention = await Lire("""
                        SELECT TOP (1) m.MNTOB_ID_OBSRC FROM v2.MENTION_OBSERVATION AS m WITH (HOLDLOCK)
                        JOIN v2.CODE_MENTION AS t WITH (HOLDLOCK) ON t.R_CODEMENTIO_VALEUR=m.MNTOB_CODE_MENTION
                        WHERE m.MNTOB_ID_DSRCS=@id AND m.MNTOB_DIFFUSABLE=1 AND m.MNTOB_ID_OBSRC IS NOT NULL
                          AND t.R_CODEMENTIO_TYPE_MENTION='P' ORDER BY m.MNTOB_ID_OBSRC DESC
                        """, r => Texte(r,0), ("@id",cible));
                    if (mention.Count > 0) reserves.Add("Mention de procédure collective à vérifier.");
                }
                if (typeRcs is [_, '2']) reserves.Add("Dossier secondaire.");
                if (radie) reserves.Add("Dossier radié.");
                if (!MemeSiren) reserves.Add("SIREN absent ou différent du dossier.");
                await ControlerRessortAsync();
            }
            vue = vue with { FailliteAveree = averee, FaillitePossible = procedure is not null && (averee || reserves.Count > 0),
                ControleManuel = manuel };
        }

        private async Task FailliteAsync()
        {
            if (choix.ContainsKey(Opposition) || choix.ContainsKey(SousTypes) || choix.ContainsKey(Projet)
                || choix.ContainsKey(Publication) || choix.ContainsKey(ChampTypes))
            { refus = "Famille de certificat incompatible."; return; }
            // DetailCommandeWebNode.cs:2049-2056. Le compteur de non-faillite part à un,
            // contrairement au CNO (lignes 1783,1870-1872).
            choix.TryAdd(ChampCertificats, "NonFaillite=1;NonRcs=0;NonRsac=0");
            var quantites = new Dictionary<string, int>();
            foreach (var part in choix[ChampCertificats].Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Split('=', StringSplitOptions.TrimEntries) is not [var cle, var q]
                    || cle is not ("NonFaillite" or "NonRcs" or "NonRsac") || Nombre(q) is < 0 or > short.MaxValue
                    || !quantites.TryAdd(cle, Nombre(q))) { refus = "Quantité de certificat invalide."; return; }
            }
            int nf = quantites.GetValueOrDefault("NonFaillite"), rcs = quantites.GetValueOrDefault("NonRcs"),
                rsac = quantites.GetValueOrDefault("NonRsac");
            string? bascule = choix.GetValueOrDefault(ChampCertificatDeFaillite);
            if (bascule is not (null or "0" or "1")) { refus = "Choix de faillite invalide."; return; }
            // NéoRIG 75b5223b3, ControlerDelivranceCertificatsService.cs:85-112,
            // DelivranceCertificatsRcs.cs:72-76 : activation explicite de ces deux certificats.
            vue = vue with { CertificatsRcsActifs = await Parametre("CERTIF_NON_RCS_RSAC_ACTIF") == "1" };
            // CommandesWebViewModel.cs:1051-1085,1156-1171 et DocumentsValidation.cs:396-433.
            // Une substitution explicite engage le contrôle même à quantité nulle.
            // Les deux registres ont leurs propres conditions ci-dessous.
            if (nf > 0 || bascule == "1")
            {
                await ControlerNonFailliteAsync();
                if (refus is not null) return;
                if (vue.FailliteAveree && bascule == "0") { refus = "Faillite avérée : le certificat de non-faillite est exclu."; return; }
                if (bascule == "1" && !vue.FaillitePossible) { refus = "Aucune procédure ne permet ce certificat de faillite."; return; }
            }
            bool faillite = vue.FailliteAveree || bascule == "1";
            choix[ChampCertificatDeFaillite] = faillite ? "1" : "0";
            if (faillite) await RemplacerAsync(true, Math.Max(1, nf));
            else if (nf > 0)
            {
                Ajouter(EscalierCommande.DocumentNonFaillite, nf);
                avecNonFaillite = true;
            }
            if (rcs == 0 && rsac == 0) return;
            if (!vue.CertificatsRcsActifs) { refus = "Les certificats de non-inscription RCS et RSAC sont désactivés dans ce greffe."; return; }

            // DelivranceCertificatsRcs.cs:82-119, CodeModeleDocCertificat.cs:44-78,
            // EditionCertificatsRequi.cs:175-182,422-429. Pas de premier établissement choisi au hasard.
            var sites = await Lire($"""
                SELECT ETBLS_ID_ETBLS,ETBLS_TYPE_ADRESSE FROM v2.ETABLISSEMENT WITH (HOLDLOCK)
                WHERE {(ni ? "ETBLS_ID_NINSC" : "ETBLS_ID_DSRCS")}=@id AND ETBLS_SUPPRIME=0 ORDER BY ETBLS_ID_ETBLS
                """, r => new EtablissementCertificatLu(r.GetInt32(0), Texte(r,1).ToUpperInvariant()), ("@id",cible));
            if (rcs > 0)
            {
                if (sites.Any(e => e.Type is "SPM" or "SPP" or "EPM" or "EPP" or "EC" or "ESM" or "HRM" or "HRP"))
                { refus = EscalierCommande.BlocageNonRcs(false); return; }
                int? etab = null;
                if (!ni)
                {
                    vue = vue with { Etablissements = [.. sites] };
                    etab = choix.TryGetValue(Etablissement, out var saisie) ? Nombre(saisie) : sites.Count == 1 ? sites[0].Id : null;
                    if (!sites.Any(s => s.Id == etab)) { refus = "Retenez un établissement du dossier pour la non-inscription au RCS."; return; }
                }
                Ajouter("Certificat de non RCS", rcs, etab);
            }
            if (rsac > 0)
            {
                if (sites.Any(e => e.Type is "APA" or "APE" or "APS")) { refus = "Une adresse atteste une immatriculation au RSAC."; return; }
                Ajouter("Certificat de non RSAC", rsac);
            }
            void Ajouter(string libelle, int n, int? site = null) =>
                pieces.Add(new(new(libelle, EscalierCommande.Maquette(libelle, ni)!, n, false, false), Etablissement:site));
        }

        // NéoRIG 75b5223b3, CertificatsFailliteRepository.cs:121-183,314-379,
        // TypesAdresseReferentielRepository.cs:28-51. L'adresse est celle de la cible, jamais celle du flux.
        // FichesV3.cs:89-99 : ADRESSE_BASE est reprise dans rec.Adresse. Inclure la voie dans la version
        // pour invalider aussi un accord quand le siège déménage dans la même commune.
        private async Task ControlerRessortAsync()
        {
            var adresse = (await Lire($"""
                SELECT TOP (1) e.ETBLS_ID_ETBLS,e.ETBLS_TYPE_ADRESSE,t.R_TYPEADRESS_ANCIEN_ETABLISSEMENT,
                       a.Id,a.CodePostal,a.Localite,a.Pays,a.EstInconnue,
                       a.NumeroVoie,a.ComplementNumero,a.TypeVoie,a.NomVoie,a.PreAdresse,a.SuiteAdresse,
                       a.BoitePostale,a.Cedex,a.CodeInsee,a.LieuRattache,a.DivisionTerritoriale,a.TypeSpecial,a.ValeurSpecial
                FROM v2.ETABLISSEMENT AS e WITH (HOLDLOCK)
                JOIN rec.Adresse AS a WITH (HOLDLOCK) ON a.Id=e.ETBLS_ID_ADRBS
                LEFT JOIN v2.TYPE_ADRESSE AS t WITH (HOLDLOCK) ON t.R_TYPEADRESS_VALEUR=e.ETBLS_TYPE_ADRESSE
                WHERE e.{(ni ? "ETBLS_ID_NINSC" : "ETBLS_ID_DSRCS")}=@id AND e.ETBLS_SUPPRIME=0
                ORDER BY CASE WHEN t.R_TYPEADRESS_ANCIEN_ETABLISSEMENT=1 THEN 2
                              WHEN t.R_TYPEADRESS_VALEUR IN ('HRM','SPM','NQS') THEN 0 ELSE 1 END,e.ETBLS_ID_ETBLS
                """, r => new { Site=r.GetInt32(0), Type=Texte(r,1), Ancien=r[2] as bool?, Id=r.GetInt32(3),
                    Postal=Texte(r,4), Localite=Texte(r,5), Pays=Texte(r,6), Inconnue=r.GetBoolean(7),
                    Details=Enumerable.Range(8,r.FieldCount-8).Select(i => Texte(r,i)).ToArray() }, ("@id",cible))).SingleOrDefault();
            if (adresse is null || adresse.Inconnue)
            {
                reserves.Add("Adresse de l'établissement introuvable. Confirmez le certificat choisi.");
                return;
            }
            // Profil REQUI, DelivranceNonFaillite.cs:68-71,187-194 et CertificatsFailliteRepository.cs:318-326.
            if (!adresse.Pays.Equals("FRA",StringComparison.OrdinalIgnoreCase) || adresse.Postal.Length < 3) return;

            // GreffeDeLaBase.cs:29-38 : greffe réel de la base, à défaut celui de la connexion.
            var ressort = (await Lire("""
                SELECT TOP (1) CODE_GREFFE_POURADRESSE FROM v2.INFO_GREFFE WITH (HOLDLOCK)
                """, r => Texte(r,0))).SingleOrDefault();
            if (string.IsNullOrEmpty(ressort)) ressort = greffe;

            // CFE_CodeGeographique puis RigChargerCodePostal : la V3 utilise v2.COMMUNE
            // (EcrivainInscriptionsEndettement.cs:2093-2105,2715-2733). Ne pas choisir entre deux ressorts.
            var communes = await Lire("""
                SELECT DISTINCT R_COMMUNE_CODE_INSEE,R_COMMUNE_COMMUNE,R_COMMUNE_CODE_POSTAL,R_COMMUNE_CODE_GREFFE
                FROM v2.COMMUNE WITH (HOLDLOCK)
                WHERE ISNULL(R_COMMUNE_CODE_PERIME,0)=0 AND LEFT(R_COMMUNE_CODE_POSTAL,3)=@departement
                  AND @ville<>'' AND R_COMMUNE_COMMUNE=@ville
                ORDER BY R_COMMUNE_CODE_INSEE,R_COMMUNE_COMMUNE,R_COMMUNE_CODE_POSTAL,R_COMMUNE_CODE_GREFFE
                """, r => new { Insee=Texte(r,0), Ville=Texte(r,1), Postal=Texte(r,2), Greffe=Texte(r,3) },
                ("@departement",adresse.Postal[..3]), ("@ville",adresse.Localite));
            var codes = communes.Select(c => c.Greffe).Where(c => c.Length > 0).Distinct().ToList();
            if (codes.Count == 0)
                codes = await Lire("""
                    SELECT DISTINCT R_COMMUNE_CODE_GREFFE FROM v2.COMMUNE WITH (HOLDLOCK)
                    WHERE ISNULL(R_COMMUNE_CODE_PERIME,0)=0 AND R_COMMUNE_CODE_POSTAL=@cp
                    ORDER BY R_COMMUNE_CODE_GREFFE
                    """, r => Texte(r,0), ("@cp",adresse.Postal));
            if (codes.Count > 1 && codes.Contains(ressort))
                reserves.Add("Ressort de l'établissement incertain. Confirmez le certificat choisi.");
            else if (!codes.Contains(ressort))
                reserves.Add("Adresse de l'établissement hors ressort. Confirmez le certificat choisi.");
        }

        // TraiterCommandeWebService.cs:439-464,810-841 : date locale du geste et entreprise de la cible.
        // FormalitesEntrepriseRepository.cs:56-96 : dernier passage CFE de ses dossiers, même SIREN.
        private async Task OppositionAsync()
        {
            if (choix.ContainsKey(ChampCertificats) || choix.ContainsKey(ChampCertificatDeFaillite)
                || choix.ContainsKey(Etablissement) || choix.ContainsKey(ChampTypes))
            { refus = "Famille de certificat incompatible."; return; }
            var types = choix.GetValueOrDefault(SousTypes, produit).Split(',', StringSplitOptions.TrimEntries);
            if (produit == "CNO-IP" || types.Contains("CNO-IP")) { refus = "CNO-IP relève du processus IP suivi."; return; }
            if (types.Any(t => t is not ("CNO-RC" or "CNO-FS" or "CNO-TUP")) || types.Distinct().Count() != types.Length)
            { refus = EscalierCommande.SansTypeCoche; return; }
            choix[SousTypes] = string.Join(",", types);
            if (choix.GetValueOrDefault(Opposition) is not (null or "0" or "1")) { refus = "Choix d'opposition invalide."; return; }
            bool opposition = choix.GetValueOrDefault(Opposition) == "1";
            if (!choix.ContainsKey(ChampQuantite)) choix[ChampQuantite] = Chiffres(exemplaires);
            int q = Nombre(choix[ChampQuantite]);
            if (q is < 0 or > short.MaxValue || q == 0 && !opposition) { refus = EscalierCommande.QuantiteAZero; return; }
            int seuil = int.TryParse(await Parametre("CERTIF_NON_OPPOSITION_DELAI_NB_JOURS"), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var n) && n >= 0 ? n : EscalierCommande.SeuilNonOppositionJours;
            var derniere = (await Lire("""
                SELECT TOP (1) p.PSSGC_DATE_CFE,a.Id,a.IdPassageCfe FROM rec.Entreprise AS e WITH (HOLDLOCK)
                JOIN rec.DossierRcs AS d WITH (HOLDLOCK) ON d.IdEntreprise=e.Id
                JOIN rec.ActionRegistre AS a WITH (HOLDLOCK) ON a.IdDossier=d.Id
                JOIN v2.PASSAGE_CFE AS p WITH (HOLDLOCK) ON p.PSSGC_ID_PSSCF=a.IdPassageCfe
                WHERE p.PSSGC_DATE_CFE IS NOT NULL AND ((@s<>'' AND e.Siren=@s) OR (@s='' AND e.Id=@e))
                ORDER BY p.PSSGC_DATE_CFE DESC,a.Id DESC
                """, r => new { DateCfe = r.GetDateTime(0), Action = r.GetInt32(1), Passage = r.GetInt32(2) },
                ("@s",siren), ("@e",entreprise))).SingleOrDefault();
            DateOnly? dateCfe = derniere is null ? null : DateOnly.FromDateTime(derniere.DateCfe);
            var controle = EscalierCommande.ControlerNonOpposition(jour, dateCommande, recu, null, true, dateCfe, seuil, cibleRetenue:true);
            vue = vue with { DerniereFormalite = dateCfe, Jours = controle.Jours, Seuil = seuil, SousTypes = types, OppositionPossible = !ni };
            // TraitementNonOpposition.cs:21-35,53-67 : le choix du CO reste à l'opérateur, y compris sur un refus du CNO.
            if (opposition)
            {
                if (ni) { refus = "L'opposition exige un dossier RCS."; return; }
                reserves.Add("Confirmez l'opposition constatée sur le dossier.");
                if (controle.Motif is not null) reserves.Add(controle.Motif);
                await RemplacerAsync(false, Math.Max(1, q));
                return;
            }
            if (controle.Issue == IssueDelivrance.Rejet) { refus = controle.Motif; return; }
            if (controle.Motif is not null) reserves.Add(controle.Motif);
            if (!MemeSiren) reserves.Add("SIREN absent ou différent du dossier.");
            if (!types.Contains("CNO-FS") && choix.ContainsKey(Projet)) { refus = "Projet hors fusion ou scission."; return; }
            foreach (var type in types)
            {
                await OperationAsync(type, q);
                if (refus is not null) return;
            }
        }

        // FormalitesNonOppositionRepository.cs:24-46,54-152, EvenementsFusionScission.cs:26-43.
        // Seule l'absence de l'opération appelle la maquette SANS_OPERATION (MaquettesNonOpposition.cs:29-78).
        private async Task OperationAsync(string type, int quantite)
        {
            // DetailCommandeWebNode.cs:227,1832-1833 : BODACC par défaut, JAL sur choix.
            string publication = choix.GetValueOrDefault(Publication, "BODACC");
            if (type == "CNO-TUP" && publication is not ("JAL" or "BODACC")) { refus = "Publication TUP inconnue."; return; }
            bool fusion = type == "CNO-FS", jal = type == "CNO-TUP" && publication == "JAL";
            bool absente = ni, incomplet = false, reporter = false;
            if (!ni && type == "CNO-RC")
            {
                var operations = await Lire("""
                    SELECT d.DPTRC_ID_DPTRC,d.DPTRC_NUM_DEPOT,d.DPTRC_DATE,a.Id,e.EVNRC_DATE_EFFET FROM rec.ActionRegistre AS a WITH (HOLDLOCK)
                    JOIN v2.EVENEMENT_RCS AS e WITH (HOLDLOCK) ON e.EVNRC_ID_ACTRC=a.Id
                    JOIN v2.DEPOT_RCS AS d WITH (HOLDLOCK) ON d.DPTRC_ID_DPTRC=a.IdDepot
                    WHERE a.IdDossier=@id AND UPPER(e.EVNRC_CODE_EVENEMENT_RCS)='RCAP' ORDER BY d.DPTRC_ID_DPTRC,a.Id,e.EVNRC_NUM_ORDRE
                    """, r => new { Id = r.GetInt32(0), Numero = Texte(r,1), Depot = Date(r,2), Action = r.GetInt32(3), Effet = Date(r,4) },
                    ("@id",cible));
                absente = operations.Count == 0;
            }
            else if (!ni)
            {
                if (fusion)
                {
                    var projets = await Lire("""
                        SELECT a.Id,e.EVNRC_NUM_ORDRE,e.EVNRC_CODE_EVENEMENT_RCS,e.EVNRC_DATE_EFFET,
                               i.INSRC_NUM_CHRONO,i.INSRC_DATE_FORMALITE,d.DPTRC_NUM_DEPOT,d.DPTRC_DATE
                        FROM rec.ActionRegistre AS a WITH (HOLDLOCK)
                        JOIN v2.EVENEMENT_RCS AS e WITH (HOLDLOCK) ON e.EVNRC_ID_ACTRC=a.Id
                        LEFT JOIN v2.INSCRIPTION_RCS AS i WITH (HOLDLOCK) ON i.INSRC_ID_INSRC=a.IdInscriptionRegistre
                        LEFT JOIN v2.DEPOT_RCS AS d WITH (HOLDLOCK) ON d.DPTRC_ID_DPTRC=a.IdDepot
                        WHERE a.IdDossier=@id AND (UPPER(e.EVNRC_CODE_EVENEMENT_RCS) LIKE 'PFU%' OR UPPER(e.EVNRC_CODE_EVENEMENT_RCS) IN ('PSCIS','APAF'))
                        ORDER BY e.EVNRC_DATE_EFFET DESC,e.EVNRC_CODE_EVENEMENT_RCS,a.Id,e.EVNRC_NUM_ORDRE
                        """, r => new ProjetFusionLu($"{r[0]}-{r[1]}", Texte(r,2), Date(r,3),
                            Texte(r,4).Length > 0 ? Texte(r,4) : Texte(r,6), Date(r,Texte(r,4).Length > 0 ? 5 : 7)), ("@id",cible));
                    vue = vue with { Projets = [.. projets] };
                    reporter = projets.Count > 1;
                    if ((reporter || choix.ContainsKey(Projet)) && !projets.Any(p => p.Cle == choix.GetValueOrDefault(Projet)))
                    { refus = "Sélectionnez un projet de fusion ou scission du dossier."; return; }
                    // ChoixProjetFusion.cs:36-44 et DocumentsValidation.cs:500-503 : le moteur reprend le plus récent.
                    if (reporter) reserves.Add("Plusieurs projets : reportez le projet choisi avant impression.");
                }
                var dates = await Lire(jal ? """
                    SELECT pm.INSPM_DISSO_JAL_DATE FROM v2.INSCRIT_PM AS pm WITH (HOLDLOCK)
                    JOIN v2.JOURNAL_ANNONCES AS j WITH (HOLDLOCK) ON j.R_JOURNALANN_VALEUR=pm.INSPM_JOURNAL_ANNONCES
                    WHERE pm.INSPM_ID_DSRCS=@id AND EXISTS (
                      SELECT 1 FROM rec.ActionRegistre AS a WITH (HOLDLOCK)
                      JOIN v2.EVENEMENT_RCS AS e WITH (HOLDLOCK) ON e.EVNRC_ID_ACTRC=a.Id
                      WHERE a.IdDossier=@id AND UPPER(e.EVNRC_CODE_EVENEMENT_RCS)='TUPA')
                    ORDER BY pm.INSPM_DISSO_JAL_DATE
                    """ : """
                    SELECT b.BDCCR_DATE_PUBLICITE FROM rec.ActionRegistre AS a WITH (HOLDLOCK)
                    JOIN v2.EVENEMENT_RCS AS e WITH (HOLDLOCK) ON e.EVNRC_ID_ACTRC=a.Id
                    JOIN v2.BODACC AS b WITH (HOLDLOCK) ON b.BDCCR_ID_BDCRC=a.IdAnnonceBodacc
                    JOIN v2.BODACC_RCS_XML AS x WITH (HOLDLOCK) ON x.BDCRCX_ID_BDCRC=b.BDCCR_ID_BDCRC
                    WHERE a.IdDossier=@id AND ((@fs=1 AND (UPPER(e.EVNRC_CODE_EVENEMENT_RCS) LIKE 'PFU%'
                      OR UPPER(e.EVNRC_CODE_EVENEMENT_RCS) IN ('PSCIS','APAF'))) OR (@fs=0 AND UPPER(e.EVNRC_CODE_EVENEMENT_RCS)='TUPA'))
                    ORDER BY b.BDCCR_DATE_PUBLICITE
                    """, r => Date(r,0), ("@id",cible), ("@fs",fusion));
                absente = dates.Count == 0;
                incomplet = !absente && dates.All(d => d is null);
            }
            if (absente) reserves.Add($"{type} : formalité non détectée, certificat sans opération.");
            if (incomplet) reserves.Add($"{type} : publication incomplète, document à compléter avant impression.");
            if ((incomplet || reporter) && !affichage) { refus = "La relecture indispensable avant impression est désactivée."; return; }
            string cle = "CMDWEB_MAQUETTE_CNO_" + type[4..] + (absente ? "_SANS_OPERATION" : "");
            var maquette = await Parametre(cle);
            if (string.IsNullOrWhiteSpace(maquette)) { refus = $"Le paramètre {cle} ne désigne aucune maquette."; return; }
            string operation = type switch
            {
                "CNO-RC" => "réduction de capital",
                "CNO-FS" => "fusion ou scission",
                _ => jal ? "TUP — publication au journal d'annonces légales" : "TUP — publication au BODACC",
            };
            pieces.Add(new(new($"Certificat de non-opposition ({operation})", maquette, quantite, false, incomplet || reporter)));
        }

        // SubstitutionCertificat.cs:38-55, DocumentsValidation.cs:365-372,402-474 et
        // RIG.Infrastructure/Edition/EditionCertificatsRequi.cs:324-389,475-510.
        private async Task RemplacerAsync(bool faillite, int quantite)
        {
            string suffixe = faillite ? "FAILLITE" : "OPPOSITION";
            string nom = faillite ? "de faillite" : "d'opposition";
            var certificat = await Parametre("CMDWEB_MAQUETTE_CERTIFICAT_" + suffixe);
            if (string.IsNullOrWhiteSpace(certificat)) { refus = $"Maquette du certificat {nom} absente."; return; }
            var lettre = await Parametre("CMDWEB_MAQUETTE_LETTRE_" + suffixe);
            if (!string.IsNullOrWhiteSpace(lettre)) await Ajouter(lettre, true);
            if (refus is null) await Ajouter(certificat, false);

            async Task Ajouter(string code, bool estLettre)
            {
                var modele = (await Lire("""
                    SELECT ISNULL(PRMED_CODE_MAQUETTE,PRMED_CODE),PRMED_CODE_ENTITE_SOURCE,PRMED_CODE_PROCESSUS,
                           ISNULL(PRMED_TYPE_GENERATION,'FUSION_RIG'),ISNULL(PRMED_TYPE_PAPIER,'SECURISE'),PRMED_RECTO_VERSO,PRMED_LISTE
                    FROM v2.PARAMETRE_EDITION WITH (HOLDLOCK) WHERE PRMED_CODE=@m
                    """, r => new { Code=Texte(r,0), Source=Texte(r,1), Processus=Texte(r,2), Generation=Texte(r,3),
                        Papier=Texte(r,4), Recto=r[5] is true, Options=Texte(r,6) }, ("@m",code))).SingleOrDefault();
                if (modele is null || modele.Code.Length == 0 || modele.Generation.Length == 0)
                { refus = $"Maquette {code} absente ou incomplète."; return; }
                bool pc = modele.Source == "PROC_COLL";
                if (pc ? procedure is null : modele.Source != "DOSSIER_RCS" || ni)
                { refus = $"Source de la maquette {code} indisponible sur cette cible."; return; }
                bool arret = !estLettre;
                if (estLettre && modele.Options.Length > 0)
                {
                    try { arret = XElement.Parse(modele.Options).Attribute("AFFICHER_AVANT_IMPRESSION")?.Value == "1"; }
                    catch (System.Xml.XmlException) { refus = $"Paramétrage de la lettre {code} illisible."; return; }
                }
                pieces.Add(new(new((estLettre ? "Lettre " : "Certificat ") + nom, modele.Code, quantite, estLettre, affichage && arret),
                    new Fusion(modele.Source, pc ? procedure!.Source : Chiffres(cible), pc ? procedure!.Numero : null,
                        pc && !estLettre ? procedure!.Id : null, modele.Generation, modele.Processus, modele.Papier, modele.Recto)));
            }
        }
    }
}
